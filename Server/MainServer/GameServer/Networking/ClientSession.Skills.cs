using System.Diagnostics;
using GameServer.Skills;
using Microsoft.Extensions.Logging;
using Shared.Networking;
using Shared.Networking.Packets;

namespace GameServer.Networking
{
    // 액티브 스킬 요청: 시전 승인은 GameRoom.TryBeginSkillCast가 하고, 여기서는 결과 전달과 타격 시점 예약, 핫바 배정을 맡는다.
    public partial class ClientSession
    {
        // 슬롯 4개를 번갈아 눌러도 정상 입력으로는 넘지 않는 한도. 시전 잠금/쿨다운이 따로 있어 이 제한은 요청 도배(패킷 폭주)만 막는다.
        private readonly RequestRateLimiter _skillRateLimiter = new(capacity: 4, refillPerSecond: 3);

        // 핫바 배정은 무기 교체/레벨업/핫바 화면 조작 때만 온다.
        private readonly RequestRateLimiter _hotbarRateLimiter = new(capacity: 4, refillPerSecond: 2);

        // 이 캐릭터의 스킬 상태(습득/핫바/쿨다운). 입장 때 정해지고 맵을 옮겨도 같은 객체를 새 방에 넘긴다.
        // 끊길 때는 CaptureState로 보관돼 다시 입장하면 이어받는다(재접속으로 쿨다운을 지울 수 없게).
        private PlayerSkillBook? _skillBook;

        // 이 세션이 마지막으로 저장을 예약한(또는 DB에서 읽은) 스킬 상태 버전. 다른 세션에서 넘겨받은 상태는 저장 여부를 모르므로 -1로 둬 한 번 저장한다.
        private long _savedSkillRevision = -1;

        private void HandleSkillRequest(byte[] body)
        {
            if (!_skillRateLimiter.TryAcquire())
            {
                return;
            }

            var request = C2SSkillRequest.Decode(body);

            if (_playerId is not { } playerId || request.PlayerId != playerId || _room is not { } room)
            {
                return;
            }

            GameRoom.SkillCastResult cast = room.TryBeginSkillCast(playerId, request.SkillId, request.RotationY);

            var result = new S2CSkillResult
            {
                SkillId = request.SkillId,
                Status = cast.Status,
                CooldownSeconds = cast.CooldownSeconds
            };
            Send(OpCode.Game_SkillResult, result.Encode());

            if (!cast.Accepted || cast.Skill is null)
            {
                return;
            }

            room.BroadcastSkillCast(playerId, cast);

            // 타격은 시전 모션이 맞는 시점(HitDelaySeconds)에 일어난다. 기다리지 않고 흘려보낸다(fire-and-forget).
            _ = RunSkillHitsAsync(room, playerId, cast);
        }

        // 스킬의 타격들을 시간에 맞춰 적용한다. 타격마다 그 시점의 몬스터 위치로 범위 안 대상을 다시 찾는다(시전자 위치/방향은 시전 시점 값).
        // 시전자가 죽거나 방을 떠나거나 대쉬로 시전을 취소하면 남은 타격은 하지 않는다(새 시전은 남은 타격을 취소하지 않는다).
        // 타격 시각은 시전 시작부터 잰 절대 시각(HitDelay + n x HitInterval)이다 - 타격마다 Task.Delay를 이어 붙이면 타이머 해상도(Windows 약 15ms)만큼
        // 오차가 타수마다 쌓여 마지막 타격이 데이터보다 늦어진다.
        // 끝나면(마지막 타격까지 갔거나 중간에 멈췄거나) 이 시전의 결과로 숙련/승급을 적립한다(RecordSkillCast). 멈춘 시전도 이미 맞힌 몬스터가 있으면 인정한다.
        private async Task RunSkillHitsAsync(GameRoom room, long playerId, GameRoom.SkillCastResult cast)
        {
            SkillDefinition skill = cast.Skill!;
            Stopwatch clock = Stopwatch.StartNew();
            SkillCastOutcome? outcome = null;
            float pokeHpRatio = SkillProgression.Current.PokeKillHpRatio;

            try
            {
                for (int hit = 0; hit < skill.Hits; hit++)
                {
                    TimeSpan hitAt = TimeSpan.FromSeconds(skill.HitDelaySeconds + hit * skill.HitIntervalSeconds);
                    TimeSpan wait = hitAt - clock.Elapsed;
                    if (wait > TimeSpan.Zero)
                    {
                        await Task.Delay(wait);
                    }

                    if (!ReferenceEquals(_room, room) || _playerId != playerId || !room.IsCastActive(playerId, cast.CancelSerial)
                        || !room.TryGetInfo(playerId, out var attacker) || attacker.CurrentHp <= 0)
                    {
                        break;
                    }

                    // 비교 기준 레벨은 첫 타격 시점 값이다(시전 중 처치 경험치로 레벨이 올라도 같은 시전 안에서는 바뀌지 않는다).
                    outcome ??= new SkillCastOutcome(attacker.Level);

                    int attackPower = GameRoom.CalculateSkillAttackPower(attacker.AttackPower, skill, cast.Modifiers.DamageScale);
                    long timestamp = DateTimeOffset.UtcNow.ToUnixTimeMilliseconds();
                    bool isLastHit = hit == skill.Hits - 1;

                    foreach (long monsterId in room.FindSkillTargets(skill, cast.X, cast.Z, cast.RotationY, cast.Modifiers.LengthScale))
                    {
                        MonsterAttackResult result = room.ApplyMonsterAttack(monsterId, playerId, attackPower, timestamp, skill.Hits);
                        ProcessMonsterAttackResult(monsterId, playerId, attacker, result);
                        if (result.Hit)
                        {
                            outcome.RecordHit(monsterId, result.CountsForSkillProgress, result.MonsterLevel, result.HpRatioBeforeHit,
                                result.MonsterDied, isLastHit, pokeHpRatio);
                        }
                    }

                    if (isLastHit)
                    {
                        outcome.Completed = true;
                    }
                }

                if (outcome != null)
                {
                    RecordSkillCast(room, playerId, skill, outcome, cast.ManaCost, cast.CastUtcTicks);
                }
            }
            catch (Exception ex)
            {
                Log.LogError(ex, "스킬 타격 처리 오류: PlayerId={PlayerId}, Skill={SkillId}", playerId, skill.Id);
            }
        }

        // 끝난 시전(스킬 또는 기본 공격) 하나의 숙련을 적립하고 바뀐 진행도/승급을 알린다. 저장은 타격마다 하지 않는다 -
        // 이 시전으로 처치한 몬스터가 있으면(처치 보상 저장과 같은 시점) 저장을 예약하고, 나머지는 다음 처치나 퇴장 때 한꺼번에 저장된다.
        private void RecordSkillCast(GameRoom room, long playerId, SkillDefinition skill, SkillCastOutcome outcome, int manaSpent, long castUtcTicks)
        {
            if (_skillBook is not { } book)
            {
                return;
            }

            SkillProgressReport report = book.RecordCast(skill, outcome, manaSpent, castUtcTicks, SkillProgression.Current);
            room.NotifySkillProgress(playerId, book, report);

            if (outcome.Kills > 0)
            {
                SaveSkillBookIfChanged();
            }
        }

        // 핫바 배정 요청. 검증(습득한 액티브인지, 중복이 없는지)은 PlayerSkillBook이 하고, 결과와 관계없이 서버가 가진 현재 핫바를 돌려준다.
        private void HandleHotbarSetRequest(byte[] body)
        {
            if (!_hotbarRateLimiter.TryAcquire())
            {
                return;
            }

            var request = C2SHotbarSetRequest.Decode(body);

            if (_playerId is not { } playerId || request.PlayerId != playerId || _skillBook is not { } book)
            {
                return;
            }

            if (!book.TrySetHotbar(request.SkillIds))
            {
                Log.LogDebug("핫바 배정 거부 (PlayerId={PlayerId}) : [{SkillIds}]", playerId, string.Join(", ", request.SkillIds));
            }

            SendHotbar();
            SaveSkillBookIfChanged();
        }

        private void SendHotbar()
        {
            if (_skillBook is { } book)
            {
                Send(OpCode.Game_HotbarNotify, new S2CHotbarNotify { SkillIds = book.GetHotbar() }.Encode());
            }
        }

        // 스킬 습득 요청(비용 없음). 판정은 PlayerSkillBook.TryLearn이 하고, 습득했으면 바뀐 진행도를 알리고 저장한다.
        private void HandleSkillLearnRequest(byte[] body)
        {
            if (!_hotbarRateLimiter.TryAcquire())
            {
                return;
            }

            var request = C2SSkillLearnRequest.Decode(body);

            if (_playerId is not { } playerId || request.PlayerId != playerId || _skillBook is not { } book)
            {
                return;
            }

            SkillLearnStatus status = book.TryLearn(request.SkillId);
            Send(OpCode.Game_SkillLearnResult, new S2CSkillLearnResult { SkillId = request.SkillId, Status = status }.Encode());

            if (status == SkillLearnStatus.Learned)
            {
                _room?.RefreshPassiveStats(playerId, book);
                SendSkillBook();
                SaveSkillBookIfChanged();
            }
        }

        private void SendSkillBook()
        {
            if (_skillBook is not { } book)
            {
                return;
            }

            var notify = new S2CSkillBookNotify
            {
                Skills = book.GetLearned().Select(pair => GameRoom.ToProgressInfo(pair.SkillId, pair.Progress)).ToList()
            };
            Send(OpCode.Game_SkillBookNotify, notify.Encode());
        }

        private readonly object _skillSaveLock = new();

        // 마지막으로 저장을 예약한 뒤 스킬 상태가 바뀌었으면(Revision이 다르면) 전체 상태 저장을 예약한다. 타격마다 부르지 않는다 -
        // 습득/핫바 변경, 입장(이전 규칙으로 만든 상태), 처치가 있었던 시전/기본 공격(처치 보상 저장과 같은 시점), 퇴장 때만 부른다.
        // 세션 스레드와 스킬 타격(비동기)에서 함께 불려 lock한다. 순서가 엇갈려 옛 버전이 늦게 도착해도 MainServer가 Revision으로 걸러 낸다.
        private void SaveSkillBookIfChanged()
        {
            if (_playerId is not { } playerId || _skillBook is not { } book)
            {
                return;
            }

            lock (_skillSaveLock)
            {
                SkillSaveData data = book.CreateSaveData();
                if (data.Revision == _savedSkillRevision)
                {
                    return;
                }

                _savedSkillRevision = data.Revision;
                _killRewardSaver.EnqueueSkillSave(playerId, data);
            }
        }
    }
}
