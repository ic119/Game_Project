using GameServer.Monsters;
using GameServer.Navigation;
using Shared.Networking;
using Shared.Networking.Packets;

namespace GameServer.Networking
{
    // 방 봉쇄 전투: 플레이어가 방에 들어오면 경고 -> 봉쇄 -> 웨이브를 차례로 소환하고, 전멸시키면 열린다.
    // 상태는 방 틱(TickEncounters)에서만 바꾼다. 봉쇄 중에는 방 안에 있는 플레이어의 "밖으로 나가는" 이동만 거부한다
    // (BlocksLeaving) - 밖에서 들어오는 것은 허용하고, 들어온 뒤에는 똑같이 나갈 수 없다.
    public partial class GameRoom
    {
        private sealed class EncounterRuntime
        {
            public EncounterDefinition Definition { get; }

            // 다른 세션 스레드(이동 검증, 입장)가 읽는다.
            public volatile EncounterPhase Phase = EncounterPhase.Idle;

            public int WaveIndex;
            public float PhaseRemaining;
            public float LockRemaining;
            public readonly List<long> MonsterIds = new();

            public EncounterRuntime(EncounterDefinition definition) => Definition = definition;

            public bool IsLocked => Phase is EncounterPhase.WaveIncoming or EncounterPhase.Fighting;
        }

        private readonly List<EncounterRuntime> _encounters = new();

        // 봉쇄 중인 방 안(fromX, fromZ)에서 방 밖(toX, toZ)으로 나가려는 이동인지.
        public bool BlocksLeaving(float fromX, float fromZ, float toX, float toZ)
        {
            foreach (EncounterRuntime encounter in _encounters)
            {
                SpawnArea area = encounter.Definition.Area;
                if (encounter.IsLocked && area.Contains(fromX, fromZ) && !area.Contains(toX, toZ))
                {
                    return true;
                }
            }

            return false;
        }

        // 방에 새로 입장/맵 이동한 세션에게 전투 상태를 알린다.
        public void SendEncounterState(ISessionSender session)
        {
            foreach (EncounterRuntime encounter in _encounters)
            {
                session.Send(OpCode.Game_EncounterStateNotify, BuildEncounterState(encounter));
            }

            SendBossRewardState(session);
        }

        private void TickEncounters(float deltaSeconds)
        {
            foreach (EncounterRuntime encounter in _encounters)
            {
                TickEncounter(encounter, deltaSeconds);
            }
        }

        private void TickEncounter(EncounterRuntime encounter, float deltaSeconds)
        {
            EncounterDefinition definition = encounter.Definition;
            encounter.PhaseRemaining -= deltaSeconds;

            if (encounter.IsLocked)
            {
                encounter.LockRemaining -= deltaSeconds;

                if (!AnyAlivePlayerInside(definition.Area, 0f))
                {
                    // 전원 사망/이탈 - 바로 다시 도전할 수 있다.
                    ResetEncounter(encounter, EncounterPhase.Idle, 0f);
                    return;
                }

                if (encounter.LockRemaining <= 0f)
                {
                    ResetEncounter(encounter, EncounterPhase.Cooldown, definition.FailedCooldownSeconds);
                    return;
                }
            }

            switch (encounter.Phase)
            {
                case EncounterPhase.Idle:
                    if (AnyAlivePlayerInside(definition.Area, definition.TriggerInset))
                    {
                        ChangePhase(encounter, EncounterPhase.Warning, definition.WarningSeconds);
                    }
                    break;

                case EncounterPhase.Warning:
                    if (!AnyAlivePlayerInside(definition.Area, 0f))
                    {
                        ChangePhase(encounter, EncounterPhase.Idle, 0f);
                    }
                    else if (encounter.PhaseRemaining <= 0f)
                    {
                        encounter.WaveIndex = 0;
                        encounter.LockRemaining = definition.TimeoutSeconds;
                        ChangePhase(encounter, EncounterPhase.WaveIncoming, definition.SpawnTelegraphSeconds);
                    }
                    break;

                case EncounterPhase.WaveIncoming:
                    if (encounter.PhaseRemaining <= 0f)
                    {
                        SpawnWave(encounter);
                        ChangePhase(encounter, EncounterPhase.Fighting, 0f);
                    }
                    break;

                case EncounterPhase.Fighting:
                    if (encounter.MonsterIds.Exists(_monsters.ContainsKey))
                    {
                        break;
                    }

                    encounter.MonsterIds.Clear();
                    HealPlayersInside(definition.Area, definition.WaveClearHealPercent);
                    if (encounter.WaveIndex + 1 < definition.Waves.Count)
                    {
                        encounter.WaveIndex++;
                        ChangePhase(encounter, EncounterPhase.WaveIncoming, definition.SpawnTelegraphSeconds);
                    }
                    else
                    {
                        GrantEncounterReward(definition);
                        ChangePhase(encounter, EncounterPhase.Cooldown, definition.CooldownSeconds);
                    }
                    break;

                case EncounterPhase.Cooldown:
                    // 방에 남아 있는 사람 위로 곧바로 다시 봉쇄되지 않도록, 방이 빈 뒤에 다시 대기한다.
                    if (encounter.PhaseRemaining <= 0f && !AnyAlivePlayerInside(definition.Area, 0f))
                    {
                        ChangePhase(encounter, EncounterPhase.Idle, 0f);
                    }
                    break;
            }
        }

        // 사망했거나 이미 가득 찬 플레이어는 TryHealPlayer가 걸러낸다.
        private void HealPlayersInside(SpawnArea area, int healPercent)
        {
            if (healPercent <= 0)
            {
                return;
            }

            foreach (var (info, _) in _players.Values)
            {
                if (area.Contains(info.X, info.Z))
                {
                    TryHealPlayer(info.PlayerId, healPercent);
                }
            }
        }

        private bool AnyAlivePlayerInside(SpawnArea area, float inset)
        {
            foreach (var (info, _) in _players.Values)
            {
                if (info.CurrentHp > 0
                    && MathF.Abs(info.X - area.CenterX) <= area.SizeX / 2f - inset
                    && MathF.Abs(info.Z - area.CenterZ) <= area.SizeZ / 2f - inset)
                {
                    return true;
                }
            }

            return false;
        }

        private void ChangePhase(EncounterRuntime encounter, EncounterPhase phase, float seconds)
        {
            encounter.Phase = phase;
            encounter.PhaseRemaining = seconds;
            BroadcastToAll(OpCode.Game_EncounterStateNotify, BuildEncounterState(encounter));
        }

        private static byte[] BuildEncounterState(EncounterRuntime encounter)
        {
            var state = new S2CEncounterState
            {
                EncounterId = encounter.Definition.EncounterId,
                Phase = encounter.Phase,
                Wave = (byte)(encounter.WaveIndex + 1),
                TotalWaves = (byte)encounter.Definition.Waves.Count,
                DurationMs = (int)(MathF.Max(0f, encounter.PhaseRemaining) * 1000f)
            };

            if (encounter.Phase == EncounterPhase.WaveIncoming)
            {
                foreach (EncounterSpawn spawn in encounter.Definition.Waves[encounter.WaveIndex].Spawns)
                {
                    state.SpawnPoints.Add((spawn.X, spawn.Z));
                }
            }

            return state.Encode();
        }

        // 웨이브 몬스터는 리스폰/리쉬가 없고 방 전체를 감지한다. 소환되자마자 가장 가까운 플레이어를 쫓는다.
        // PointId는 비워 둔다 - 클라이언트 맵에 대응하는 스폰 마커가 없다.
        private void SpawnWave(EncounterRuntime encounter)
        {
            EncounterDefinition encounterDefinition = encounter.Definition;
            foreach (EncounterSpawn spawn in encounterDefinition.Waves[encounter.WaveIndex].Spawns)
            {
                MonsterDefinition definition = MonsterDefinitionCatalog.Get(spawn.MonsterType);
                (float x, float z) = (spawn.X, spawn.Z);
                NavGrid? grid = NavGridCatalog.Get(_mapId, definition.AgentRadius);
                if (grid != null && grid.TrySnapToWalkable(x, z, SpawnSnapRing, out float snappedX, out float snappedZ))
                {
                    (x, z) = (snappedX, snappedZ);
                }

                var point = new MonsterSpawnPointDefinition
                {
                    X = x,
                    Y = encounterDefinition.FloorY,
                    Z = z,
                    Area = encounterDefinition.Area
                };

                var info = new MonsterInfo
                {
                    MonsterId = MonsterIdGenerator.Next(),
                    MonsterType = spawn.MonsterType,
                    MaxHp = definition.MaxHp,
                    CurrentHp = definition.MaxHp,
                    AttackPower = definition.AttackPower,
                    Defense = definition.Defense,
                    X = x,
                    Y = encounterDefinition.FloorY,
                    Z = z,
                    RotationY = 180f,
                    ExpReward = definition.ExpReward,
                    PointId = string.Empty
                };

                var runtime = new MonsterRuntime(info, point, definition, x, z) { IsEncounter = true };
                if (FindNearestPlayerInRange(info, float.MaxValue, point) is { } targetId)
                {
                    runtime.AiState = MonsterAiState.Chasing;
                    runtime.TargetPlayerId = targetId;
                }

                _monsters[info.MonsterId] = runtime;
                encounter.MonsterIds.Add(info.MonsterId);
            }
        }

        // 남은 웨이브 몬스터를 보상 없이 치우고 지정한 상태로 되돌린다.
        private void ResetEncounter(EncounterRuntime encounter, EncounterPhase phase, float seconds)
        {
            foreach (long monsterId in encounter.MonsterIds)
            {
                if (!_monsters.TryRemove(monsterId, out _))
                {
                    continue;
                }

                var die = new S2CMonsterDieBroadcast { MonsterId = monsterId, Timestamp = DateTimeOffset.UtcNow.ToUnixTimeMilliseconds() };
                SendToViewersOfMonster(monsterId, OpCode.Game_MonsterDieBroadcast, die.Encode());
                ForgetMonsterInAllViews(monsterId);
            }

            encounter.MonsterIds.Clear();
            encounter.WaveIndex = 0;
            ChangePhase(encounter, phase, seconds);
        }
    }
}
