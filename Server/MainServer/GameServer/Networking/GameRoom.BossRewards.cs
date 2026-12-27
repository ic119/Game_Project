using GameServer.Maps;
using GameServer.Monsters;
using Shared.Networking;
using Shared.Networking.Packets;

namespace GameServer.Networking
{
    // 보스 처치 보상: 지정한 스폰 포인트의 몬스터가 쓰러지면 보상 상자와 귀환 포탈이 잠시 열린다.
    // 상자는 일반 상자(RoomChestState, 선착순)와 달리 처치 때 방 안에 있던 플레이어가 각자 한 번씩 연다 - 그 사람들에게만 보이고,
    // 열림 알림도 연 본인에게만 간다. 포탈은 열려 있는 동안 누구나 탈 수 있다.
    // 처치/개봉은 세션 스레드, 시간 경과는 방 틱에서 오므로 상태는 _bossRewardLock 안에서만 바꾼다.
    public partial class GameRoom
    {
        private sealed class BossRewardRuntime
        {
            public BossRewardDefinition Definition { get; }
            public float Remaining;
            public readonly HashSet<long> Eligible = new();
            public readonly HashSet<long> Opened = new();

            public BossRewardRuntime(BossRewardDefinition definition) => Definition = definition;

            public bool IsActive => Remaining > 0f;
        }

        private readonly object _bossRewardLock = new();
        private readonly List<BossRewardRuntime> _bossRewards = new();

        // 맵 이동 검증용: 지금 열려 있는 보상 포탈.
        public IReadOnlyList<MapPortal> ActiveBossRewardPortals
        {
            get
            {
                lock (_bossRewardLock)
                {
                    return _bossRewards.Where(r => r.IsActive).Select(r => ToPortal(r.Definition.Portal)).ToList();
                }
            }
        }

        // 보상 상자를 연다. 보상 상자가 아니거나, 자격이 없거나, 이미 열었거나, 죽었거나, 멀면 false.
        public bool TryOpenBossRewardChest(string chestId, long playerId, out int gold, out List<(string ItemId, int Qty)> items)
        {
            gold = 0;
            items = new List<(string, int)>();

            if (!_players.TryGetValue(playerId, out var entry) || entry.Info.CurrentHp <= 0)
            {
                return false;
            }

            lock (_bossRewardLock)
            {
                BossRewardRuntime? reward = _bossRewards.Find(r => r.IsActive && r.Definition.Chest.Id == chestId);
                if (reward is null || !reward.Eligible.Contains(playerId)
                    || !ToChest(reward.Definition.Chest).IsWithinRange(entry.Info.X, entry.Info.Z)
                    || !reward.Opened.Add(playerId))
                {
                    return false;
                }

                (gold, items) = DropTableCatalog.Roll(reward.Definition.Chest.LootTableKey);
                return true;
            }
        }

        private void StartBossReward(MonsterSpawnPointDefinition point, long killerId)
        {
            lock (_bossRewardLock)
            {
                foreach (BossRewardRuntime reward in _bossRewards)
                {
                    if (reward.Definition.BossPointId != point.PointId)
                    {
                        continue;
                    }

                    reward.Remaining = reward.Definition.DurationSeconds;
                    reward.Opened.Clear();
                    reward.Eligible.Clear();
                    reward.Eligible.Add(killerId);
                    foreach (var (info, _) in _players.Values)
                    {
                        if (point.Area is { } area && area.Contains(info.X, info.Z))
                        {
                            reward.Eligible.Add(info.PlayerId);
                        }
                    }

                    byte[] spawn = BuildRewardChestSpawn(reward.Definition.Chest);
                    foreach (long playerId in reward.Eligible)
                    {
                        if (_players.TryGetValue(playerId, out var entry))
                        {
                            entry.Session.Send(OpCode.Game_ChestSpawnBroadcast, spawn);
                        }
                    }

                    BroadcastToAll(OpCode.Game_EncounterStateNotify, BuildBossRewardState(reward));
                }
            }
        }

        private void TickBossRewards(float deltaSeconds)
        {
            lock (_bossRewardLock)
            {
                foreach (BossRewardRuntime reward in _bossRewards)
                {
                    if (!reward.IsActive)
                    {
                        continue;
                    }

                    reward.Remaining -= deltaSeconds;
                    if (reward.IsActive)
                    {
                        continue;
                    }

                    var despawn = new S2CChestDespawnBroadcast { ChestId = reward.Definition.Chest.Id };
                    BroadcastToAll(OpCode.Game_ChestDespawnBroadcast, despawn.Encode());
                    BroadcastToAll(OpCode.Game_EncounterStateNotify, BuildBossRewardState(reward));
                }
            }
        }

        // 새로 입장한 세션에게 보상 상태를 알린다. 상자 목록(Game_ActiveChestsNotify)은 클라이언트의 목록을 갈아 끼우므로
        // 반드시 그 뒤에 보내야 한다.
        private void SendBossRewardState(ISessionSender session)
        {
            long? playerId = null;
            foreach (var (info, sender) in _players.Values)
            {
                if (ReferenceEquals(sender, session))
                {
                    playerId = info.PlayerId;
                }
            }

            lock (_bossRewardLock)
            {
                foreach (BossRewardRuntime reward in _bossRewards)
                {
                    session.Send(OpCode.Game_EncounterStateNotify, BuildBossRewardState(reward));
                    if (!reward.IsActive || playerId is not { } id || !reward.Eligible.Contains(id))
                    {
                        continue;
                    }

                    session.Send(OpCode.Game_ChestSpawnBroadcast, BuildRewardChestSpawn(reward.Definition.Chest));
                    if (reward.Opened.Contains(id))
                    {
                        session.Send(OpCode.Game_ChestOpenBroadcast, new S2CChestOpenBroadcast { ChestId = reward.Definition.Chest.Id }.Encode());
                    }
                }
            }
        }

        // 봉쇄 전투의 상태 알림을 그대로 쓴다: Cooldown = 보상이 열려 있음, Idle = 닫힘.
        private static byte[] BuildBossRewardState(BossRewardRuntime reward) => new S2CEncounterState
        {
            EncounterId = reward.Definition.RewardId,
            Phase = reward.IsActive ? EncounterPhase.Cooldown : EncounterPhase.Idle,
            DurationMs = (int)(MathF.Max(0f, reward.Remaining) * 1000f)
        }.Encode();

        private static byte[] BuildRewardChestSpawn(BossRewardChest chest) => new S2CChestSpawnBroadcast
        {
            Chest = new ActiveChestInfo { Id = chest.Id, X = chest.X, Y = chest.Y, Z = chest.Z, LootTableKey = chest.LootTableKey }
        }.Encode();

        private static MapChest ToChest(BossRewardChest chest) => new()
        {
            Id = chest.Id, X = chest.X, Y = chest.Y, Z = chest.Z, Radius = chest.Radius, LootTableKey = chest.LootTableKey
        };

        private static MapPortal ToPortal(BossRewardPortal portal) => new()
        {
            X = portal.X,
            Z = portal.Z,
            Radius = portal.Radius,
            Type = MapPortal.MapSwapType,
            TargetMapId = portal.TargetMapId,
            Destination = new MapPoint
            {
                X = portal.DestinationX,
                Y = portal.DestinationY,
                Z = portal.DestinationZ,
                RotationY = portal.DestinationRotationY
            }
        };
    }
}
