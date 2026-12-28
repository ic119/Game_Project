using GameServer.Logging;
using Microsoft.Extensions.Logging;
using System.Collections.Concurrent;
using System.Diagnostics.CodeAnalysis;
using GameServer.Combat;
using GameServer.Maps;
using GameServer.Monsters;
using Shared;
using Shared.Networking;
using Shared.Networking.Packets;

namespace GameServer.Networking
{
    // 플레이어 HP(서버 권위): 피해/PvP/회복/레벨업/사망 후 부활.
    public partial class GameRoom
    {
        #region Method - Player Health
        // 값이 있는 맵(던전)에서는 사망하면 공략 실패다: 자동/선택 부활 없이 사망한 채로 두고, 플레이어가 확인을 눌러
        // 지정한 맵으로 이동할 때 부활시킨다(ClientSession.HandleMapChangeRequest).
        public DeathReturnDefinition? DeathReturn { get; }

        // 플레이어 HP는 서버(이 GameRoom)가 유일한 권위다. 피해/레벨업/사망/부활은 모두 여기서 계산하고,
        // 클라이언트에는 결과(최종 피해량, 남은 체력)만 보낸다 - 클라이언트가 계산하던 예전 방식은
        // 피격을 무시하는 변조 클라이언트가 무적이 될 수 있었고, 서버/클라이언트 HP가 서로 어긋났다.
        // HP는 AI 루프(몬스터 공격)와 여러 세션(PvP)이 동시에 바꿀 수 있으므로 PlayerInfo 인스턴스를 lock으로 쓴다.

        // 사망 후 부활 선택(마을/제자리)을 기다리는 시간. 이 시간이 지나면 마을 부활로 자동 처리한다.
        // 클라이언트 부활 팝업의 카운트다운(GameSceneManager.ReviveTimeoutSeconds)과 같아야 한다.
        private static TimeSpan ReviveTimeout => TimeSpan.FromSeconds(CombatTuning.Current.ReviveTimeoutSeconds);

        // 마을/제자리 부활을 선택한 뒤 실제 부활까지의 대기 시간. 클라이언트 팝업 카운트다운(CombatTimings.TownReviveDelaySeconds/InPlaceReviveDelaySeconds)과 같아야 한다.
        private static TimeSpan TownReviveDelay => TimeSpan.FromSeconds(CombatTuning.Current.TownReviveDelaySeconds);
        private static TimeSpan InPlaceReviveDelay => TimeSpan.FromSeconds(CombatTuning.Current.InPlaceReviveDelaySeconds);

        // 사망한 플레이어별로 예약된 부활: 처음엔 제한 시간 뒤 마을 부활(Chosen=false)이고, 플레이어가 방식을 고르면(Chosen=true)
        // 대기 시간 뒤 그 방식의 부활로 교체된다. 고른 뒤에는 방식을 바꾸지 못한다(클라이언트도 두 버튼을 잠근다).
        // 부활하면 취소해, 이후 다시 사망했을 때 이전 예약이 새 사망을 일찍 부활시키지 못하게 한다.
        private sealed record PendingRevive(CancellationTokenSource Cts, bool InPlace, bool Chosen);
        private readonly ConcurrentDictionary<long, PendingRevive> _pendingRevives = new();

        // target에게 방어력 적용 전 피해(rawDamage)를 준다. 이미 사망한 대상이면 false(피해 없음).
        // died는 이 피해로 체력이 0이 된 경우에만 true다 - 사망 처리(부활 예약)가 한 번만 일어나게 한다.
        private static bool TryDamagePlayer(PlayerInfo target, int rawDamage, out int finalDamage, out int remainingHp, out bool died)
        {
            lock (target)
            {
                if (target.CurrentHp <= 0)
                {
                    finalDamage = 0;
                    remainingHp = 0;
                    died = false;
                    return false;
                }

                finalDamage = CombatStatCalculator.ApplyDefense(rawDamage, target.Defense);
                target.CurrentHp = Math.Max(0, target.CurrentHp - finalDamage);
                remainingHp = target.CurrentHp;
                died = remainingHp <= 0;
                return true;
            }
        }

        // PvP 공격. 사거리/쿨다운은 ClientSession이 검증한 뒤 호출한다. 공격자나 대상이 이미 사망했으면 무시한다.
        public void ApplyPlayerAttack(long attackerId, long targetId, long timestamp)
        {
            if (!_players.TryGetValue(attackerId, out var attackerEntry) || attackerEntry.Info.CurrentHp <= 0
                || !_players.TryGetValue(targetId, out var targetEntry))
            {
                return;
            }

            if (!TryDamagePlayer(targetEntry.Info, attackerEntry.Info.AttackPower, out int finalDamage, out int remainingHp, out bool died))
            {
                return;
            }

            var broadcast = new S2CDamageBroadcast
            {
                AttackerId = attackerId,
                TargetId = targetId,
                Damage = finalDamage,
                RemainingHp = remainingHp,
                Timestamp = timestamp,
                MasteryGrade = GetSlashMasteryGrade(attackerId, attackerEntry.Info)
            };
            SendToViewersOfPlayer(targetId, OpCode.Game_DamageBroadcast, broadcast.Encode(), alsoToPlayerId: attackerId);

            if (died)
            {
                ApplyDeathExpPenalty(targetEntry.Info);
                _ = AutoReviveAfterTimeoutAsync(targetEntry.Info);
            }
        }

        // 공격 모션 중계 전용 - 데미지/쿨다운 판정은 하지 않는다(ClientSession.HandleAttackAnimationRequest가
        // attackerId 위조만 막고 그대로 넘긴다). attackerId 본인은 이미 로컬에서 재생했으므로 보내지 않는다.
        // weaponType과 원거리 투사체의 목표(targetType/targetId)도 공격자가 보낸 값을 그대로 중계한다(서버는 해석하지 않음).
        // 예전에는 주석과 달리 공격자 본인에게도 보내고 있었다(클라이언트가 원격 목록에서 본인을 못 찾아 무시했을 뿐이다) -
        // 이제 본인은 제외한다.
        public void BroadcastAttackAnimation(long attackerId, int comboStage, int weaponType, byte targetType = 0, long targetId = 0)
        {
            var broadcast = new S2CAttackAnimationBroadcast
            {
                AttackerId = attackerId,
                ComboStage = comboStage,
                WeaponType = weaponType,
                TargetType = targetType,
                TargetId = targetId
            };
            SendToViewersOfPlayer(attackerId, OpCode.Game_AttackAnimationBroadcast, broadcast.Encode(), excludeSelf: true);
        }

        // 회복 아이템을 써도 효과가 있는 상태인지(살아 있고 체력이 가득 차지 않음). 아이템을 차감하기 전에 확인해
        // "효과 없는 사용"으로 아이템만 사라지는 것을 막는다.
        public bool CanBeHealed(long playerId)
        {
            if (!_players.TryGetValue(playerId, out var entry))
            {
                return false;
            }

            lock (entry.Info)
            {
                return entry.Info.CurrentHp > 0 && entry.Info.CurrentHp < entry.Info.MaxHp;
            }
        }

        // 최대 체력의 healPercent%만큼 회복하고 본인과 주변(시야 안) 플레이어에게 새 체력을 알린다. 그 사이 사망했거나 이미 가득 찼으면 false.
        public bool TryHealPlayer(long playerId, int healPercent)
        {
            if (!_players.TryGetValue(playerId, out var entry))
            {
                return false;
            }

            PlayerInfo player = entry.Info;
            int currentHp;
            int maxHp;
            lock (player)
            {
                if (player.CurrentHp <= 0 || player.CurrentHp >= player.MaxHp)
                {
                    return false;
                }

                player.CurrentHp = Math.Min(player.MaxHp, player.CurrentHp + CombatStatCalculator.CalculateHealAmount(player.MaxHp, healPercent));
                currentHp = player.CurrentHp;
                maxHp = player.MaxHp;
            }

            SendPlayerHp(playerId, currentHp, maxHp);

            // 다른 플레이어 화면에도 물약 회복 이펙트가 보이게 한다(본인은 물약 사용 결과로 이미 로컬에서 재생한다).
            SendPlayerEffect(playerId, PlayerEffectType.HpPotion);
            return true;
        }

        // playerId의 현재/최대 체력을 본인과 보고 있는 사람에게 알린다(Game_PlayerHpBroadcast).
        private void SendPlayerHp(long playerId, int currentHp, int maxHp)
        {
            var broadcast = new S2CPlayerHpBroadcast { PlayerId = playerId, CurrentHp = currentHp, MaxHp = maxHp };
            SendToViewersOfPlayer(playerId, OpCode.Game_PlayerHpBroadcast, broadcast.Encode());
        }

        // 캐릭터 연출(레벨업/물약 이펙트 등) 알림을 playerId를 보고 있는 사람에게만 보낸다. 본인은 이미 로컬에서 재생하므로 제외한다.
        private void SendPlayerEffect(long playerId, PlayerEffectType effect)
        {
            var packet = new S2CPlayerEffectBroadcast { PlayerId = playerId, Effect = effect };
            SendToViewersOfPlayer(playerId, OpCode.Game_PlayerEffectBroadcast, packet.Encode(), excludeSelf: true);
        }

        // 레벨업 시 공격력/방어력/최대 체력/최대 마나를 새 레벨 기준으로 다시 계산하고 체력과 마나를 가득 채운다(PlayerCombatStats.ApplyLevelUp).
        // player.Level은 호출 전에 이미 새 레벨로 바뀌어 있다. 공격력/방어력은 서버 메모리의 PlayerInfo 값이라 이 호출이 끝나는 순간부터
        // 다음 몬스터 판정/피해 계산이 바로 새 값을 쓴다. 클라이언트에는 체력(Game_PlayerHpBroadcast, 주변 전체)과 마나(Game_PlayerMpUpdate, 본인만)를
        // 보낸다 - 공격력은 클라이언트가 레벨(Game_ExpGainBroadcast)로 같은 공식(StatGrowth)을 계산해 표시하고, 방어력은 패시브 보정 때문에 본인에게 따로 알린다(Game_PlayerDefenseUpdate).
        private void ApplyLevelUp(PlayerInfo player, int previousLevel)
        {
            (int currentHp, int maxHp) = PlayerCombatStats.ApplyLevelUp(player);
            (_, int maxMp) = PlayerCombatStats.ReadMana(player);

            Log.LogInformation("레벨업 (PlayerId={PlayerId}) : Lv{PreviousLevel} -> Lv{Level}, 공격력 {AttackPower}, 방어력 {Defense}, 최대 체력 {MaxHp}, 최대 마나 {MaxMp}", player.PlayerId, previousLevel, player.Level, player.AttackPower, player.Defense, maxHp, maxMp);

            SendPlayerHp(player.PlayerId, currentHp, maxHp);

            // 다른 플레이어 화면에도 레벨업 이펙트가 보이게 한다(본인은 경험치 패킷의 DidLevelUp으로 이미 로컬에서 재생한다).
            SendPlayerEffect(player.PlayerId, PlayerEffectType.LevelUp);

            SendManaUpdate(player, force: true);
            SendDefenseUpdate(player);
        }

        // 사망 패널티: 현재 레벨에서 쌓인 경험치의 DeathExpPenaltyPercent%를 잃는다(소수점은 버림, 레벨은 내려가지 않음).
        // 사망이 확정되는 순간(TryDamagePlayer의 died) 한 번만 호출된다 - 부활 시점에 적용하면 부활 전에 접속을 끊어 패널티를
        // 피할 수 있다. 저장은 처치 보상과 같은 KillRewardSaver 경로(level/exp 최종값, 골드 0, 아이템 없음)를 써서 캐릭터별 저장 순서와
        // 중복 방지/재시도를 그대로 따른다. 클라이언트에는 Game_ExpGainBroadcast를 재사용한다(GainedExp가 음수, 총량은 덮어쓰기).
        private void ApplyDeathExpPenalty(PlayerInfo player)
        {
            double percent = CombatTuning.Current.DeathExpPenaltyPercent;
            if (percent <= 0)
            {
                return;
            }

            int lostExp;
            int totalExp;
            int level;
            lock (player)
            {
                lostExp = (int)(player.Exp * percent / 100.0);
                if (lostExp <= 0)
                {
                    return;
                }

                player.Exp -= lostExp;
                totalExp = player.Exp;
                level = player.Level;
            }

            Log.LogInformation("사망 경험치 패널티 (PlayerId={PlayerId}) : Lv{Level}, 경험치 -{LostExp} -> {TotalExp}", player.PlayerId, level, lostExp, totalExp);

            _rewardSaver?.Enqueue(player.PlayerId, level, totalExp, 0, Array.Empty<(string ItemId, int Qty)>());

            if (_players.TryGetValue(player.PlayerId, out var entry) && ReferenceEquals(entry.Info, player))
            {
                var expUpdate = new S2CExpGainBroadcast
                {
                    MonsterId = 0,
                    GainedExp = -lostExp,
                    TotalExp = totalExp,
                    Level = level,
                    DidLevelUp = false,
                    ExpToNextLevel = ExpTable.GetRequiredExp(level)
                };
                entry.Session.Send(OpCode.Game_ExpGainBroadcast, expUpdate.Encode());
            }
        }

        // 사망한 플레이어가 ReviveTimeout 안에 부활을 선택하지 않으면 마을 부활시킨다. 선택으로 먼저 부활했으면
        // TryRevive가 이 타이머를 취소한다. 그 사이 접속이 끊겼으면(방에서 빠짐) 아무 것도 하지 않는다 -
        // 재접속하면 입장 처리에서 어차피 가득 찬 체력으로 시작한다.
        // 사망 중에는 맵 이동이 막혀 있으므로(ClientSession.HandleMapChangeRequest) 다른 방으로 옮겨 갔을 일은 없다.
        private Task AutoReviveAfterTimeoutAsync(PlayerInfo player)
        {
            return DeathReturn is not null
                ? Task.CompletedTask
                : RunScheduledReviveAsync(player, ReviveTimeout, inPlace: false, chosen: false);
        }

        // delay 뒤 player를 부활시키도록 예약한다. 이미 예약이 있으면 취소하고 이것으로 교체한다.
        private async Task RunScheduledReviveAsync(PlayerInfo player, TimeSpan delay, bool inPlace, bool chosen)
        {
            CancelPendingRevive(player.PlayerId);

            var cts = CancellationTokenSource.CreateLinkedTokenSource(_serverLifetimeCt);
            var pending = new PendingRevive(cts, inPlace, chosen);
            _pendingRevives[player.PlayerId] = pending;

            try
            {
                await Task.Delay(delay, cts.Token);
            }
            catch (OperationCanceledException)
            {
                return;
            }
            finally
            {
                _pendingRevives.TryRemove(new KeyValuePair<long, PendingRevive>(player.PlayerId, pending));
                cts.Dispose();
            }

            TryRevive(player, inPlace);
        }

        // 클라이언트의 부활 선택(Game_ReviveRequest)을 처리한다. 사망 상태가 아니거나 방에 없으면 false(무시).
        // 고른 방식(마을 TownReviveDelay / 제자리 InPlaceReviveDelay)의 대기 시간 뒤로 부활을 예약한다.
        public bool TryReviveByRequest(long playerId, bool inPlace)
        {
            if (DeathReturn is not null || !_players.TryGetValue(playerId, out var entry))
            {
                return false;
            }

            lock (entry.Info)
            {
                if (entry.Info.CurrentHp > 0)
                {
                    return false;
                }
            }

            // 이미 방식을 골라 대기 중이면 무시한다(요청 반복으로 카운트다운이 리셋되거나 방식이 바뀌면 안 된다).
            if (_pendingRevives.TryGetValue(playerId, out var existing) && existing.Chosen)
            {
                return false;
            }

            _ = RunScheduledReviveAsync(entry.Info, inPlace ? InPlaceReviveDelay : TownReviveDelay, inPlace, chosen: true);
            return true;
        }

        private void CancelPendingRevive(long playerId)
        {
            if (!_pendingRevives.TryRemove(playerId, out var pending))
            {
                return;
            }

            try
            {
                pending.Cts.Cancel();
            }
            catch (ObjectDisposedException)
            {
                // 예약이 방금 끝나 이미 정리됐다 - 그 경로가 부활을 처리한다.
            }
        }

        // 공략에 실패한 플레이어를 방에서 뺀 뒤, 다른 맵에 들이기 전에 체력/마나를 채운다. 새 맵 승인(Game_MapChangeAck)에
        // 담겨 가므로 따로 알리지 않는다.
        public static void RestoreForDeathReturn(PlayerInfo player)
        {
            lock (player)
            {
                player.CurrentHp = player.MaxHp;
                player.CurrentMp = player.MaxMp;
                player.ManaRegenRemainder = 0f;
            }
        }

        // 사망한 플레이어를 가득 찬 체력/마나로 부활시킨다. inPlace면 쓰러진 자리에서, 아니면 맵의 RespawnPoint(마을)에서 일어난다.
        // 선택 요청과 제한 시간 타이머가 겹쳐도 lock 안의 사망 검사로 한 번만 성공한다.
        private bool TryRevive(PlayerInfo player, bool inPlace)
        {
            if (!_players.TryGetValue(player.PlayerId, out var entry) || !ReferenceEquals(entry.Info, player))
            {
                return false;
            }

            int currentHp;
            int maxHp;
            float x, y, z, rotationY;
            lock (player)
            {
                if (player.CurrentHp > 0)
                {
                    return false;
                }

                player.CurrentHp = player.MaxHp;
                currentHp = player.CurrentHp;
                maxHp = player.MaxHp;

                // 마나도 체력처럼 가득 채워 부활한다.
                player.CurrentMp = player.MaxMp;
                player.ManaRegenRemainder = 0f;

                // 마을 부활 위치는 서버가 맵 데이터로 정한다(클라이언트가 옮긴 좌표를 받아주면 속도 검증을 우회하는 순간이동이 된다).
                // 제자리 부활이거나 맵 데이터가 없으면 쓰러진 자리(player.X/Y/Z)를 그대로 쓴다 - 사망 중에는 이동 요청이 거부되므로
                // 그 값이 곧 사망 위치이고, 여기서 위치를 바꿔도 경합이 없다.
                if (!inPlace && MapDataCatalog.TryGet(_mapId, out MapData mapData) && mapData.RespawnPoint is { } respawnPoint)
                {
                    player.X = respawnPoint.X;
                    player.Y = respawnPoint.Y;
                    player.Z = respawnPoint.Z;
                    player.RotationY = respawnPoint.RotationY;
                }

                x = player.X;
                y = player.Y;
                z = player.Z;
                rotationY = player.RotationY;
            }

            CancelPendingRevive(player.PlayerId);

            var revived = new S2CPlayerRevived
            {
                PlayerId = player.PlayerId,
                CurrentHp = currentHp,
                MaxHp = maxHp,
                X = x,
                Y = y,
                Z = z,
                RotationY = rotationY
            };
            SendToViewersOfPlayer(player.PlayerId, OpCode.Game_PlayerRevived, revived.Encode());
            SendManaUpdate(player, force: true);
            return true;
        }
        #endregion
    }
}
