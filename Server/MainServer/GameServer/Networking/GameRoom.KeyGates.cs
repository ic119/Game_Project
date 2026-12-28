using System.Collections.Concurrent;
using GameServer.Monsters;
using Shared.Networking;
using Shared.Networking.Packets;

namespace GameServer.Networking
{
    // 열쇠 문: 열쇠는 봉쇄 전투를 끝내거나(GrantEncounterReward) 정해진 몬스터를 잡으면(GrantKeyDrops) 받고, 문 앞에서 써야 그 플레이어에게 열린다.
    // 열었는지는 서버가 기억하며, 맵을 벗어나면 잊는다(접속이 끊겼다 돌아오면 유지). 클라이언트에는 방 전투 상태 패킷을
    // 그대로 써서 알린다(EncounterId = GateId, Cooldown = 열림, Idle = 잠김).
    public partial class GameRoom
    {
        // 열쇠 지급 패킷은 몬스터 처치도 상자 개봉(0)도 아니다 - 클라이언트가 획득 팝업을 바로 띄우는 값이면 된다.
        private const long EncounterRewardLootSource = -1;

        private readonly List<KeyGateDefinition> _keyGates;

        // 세션 스레드(이동 검증, 열쇠 사용, 입장)와 방 틱(열쇠 지급)이 함께 읽고 쓴다.
        private readonly ConcurrentDictionary<(long PlayerId, string GateId), byte> _openedGates = new();

        public bool IsKeyItem(string itemId) => _keyGates.Exists(gate => gate.ItemId == itemId);

        // 열쇠를 쓰는 맵인지. 이 맵을 벗어나면 열쇠를 회수한다.
        public bool HasKeyGates => _keyGates.Count > 0;

        private bool HasOpened(long playerId, KeyGateDefinition gate) => _openedGates.ContainsKey((playerId, gate.GateId));

        // 열지 않은 문 안쪽으로 들어가려는 이동인지.
        public bool BlocksEntering(long playerId, float fromX, float fromZ, float toX, float toZ) =>
            _keyGates.Exists(gate => !gate.Area.Contains(fromX, fromZ) && gate.Area.Contains(toX, toZ) && !HasOpened(playerId, gate));

        // 지금 이 열쇠를 쓸 수 있는 문. 살아 있고, 아직 열지 않은 문 앞에 서 있어야 한다.
        public KeyGateDefinition? FindUsableKeyGate(long playerId, string itemId)
        {
            if (!_players.TryGetValue(playerId, out var entry) || entry.Info.CurrentHp <= 0)
            {
                return null;
            }

            float x = entry.Info.X;
            float z = entry.Info.Z;
            return _keyGates.Find(gate => gate.ItemId == itemId && !HasOpened(playerId, gate)
                && gate.Doors.Exists(door => (door.X - x) * (door.X - x) + (door.Z - z) * (door.Z - z) <= gate.UseRadius * gate.UseRadius));
        }

        // 열쇠를 소모한 뒤에 부른다.
        public void OpenKeyGate(long playerId, KeyGateDefinition gate)
        {
            _openedGates[(playerId, gate.GateId)] = 0;

            if (_players.TryGetValue(playerId, out var entry))
            {
                entry.Session.Send(OpCode.Game_EncounterStateNotify, BuildKeyGateState(gate, opened: true));
            }
        }

        public void ForgetKeyGates(long playerId)
        {
            foreach (KeyGateDefinition gate in _keyGates)
            {
                _openedGates.TryRemove((playerId, gate.GateId), out _);
            }
        }

        public void SendKeyGateState(long playerId, ISessionSender session)
        {
            foreach (KeyGateDefinition gate in _keyGates)
            {
                session.Send(OpCode.Game_EncounterStateNotify, BuildKeyGateState(gate, HasOpened(playerId, gate)));
            }
        }

        private static byte[] BuildKeyGateState(KeyGateDefinition gate, bool opened) => new S2CEncounterState
        {
            EncounterId = gate.GateId,
            Phase = opened ? EncounterPhase.Cooldown : EncounterPhase.Idle
        }.Encode();

        // 봉쇄 전투를 끝낸 순간 방 안에 살아 있는 플레이어마다 하나씩.
        private void GrantEncounterReward(EncounterDefinition definition)
        {
            if (string.IsNullOrEmpty(definition.RewardItemId))
            {
                return;
            }

            foreach (var (info, session) in _players.Values)
            {
                if (definition.Area.Contains(info.X, info.Z))
                {
                    GiveKey(info, session, definition.RewardItemId);
                }
            }
        }

        // 열쇠를 가진 몬스터가 죽었다. 막타를 친 사람과 그 몬스터의 방 안에 있는 사람이 받는다(보스 보상 상자와 같은 기준).
        private void GrantKeyDrops(MonsterSpawnPointDefinition point, long killerId)
        {
            foreach (KeyGateDefinition gate in _keyGates)
            {
                if (gate.DropPointId != point.PointId)
                {
                    continue;
                }

                foreach (var (info, session) in _players.Values)
                {
                    if (info.PlayerId == killerId || (point.Area is { } area && area.Contains(info.X, info.Z)))
                    {
                        GiveKey(info, session, gate.ItemId);
                    }
                }
            }
        }

        // 죽은 사람과, 그 열쇠로 여는 문을 이미 연 사람에게는 주지 않는다.
        private void GiveKey(PlayerInfo info, ISessionSender session, string itemId)
        {
            if (info.CurrentHp <= 0 || _keyGates.Exists(gate => gate.ItemId == itemId && HasOpened(info.PlayerId, gate)))
            {
                return;
            }

            var items = new List<(string, int)> { (itemId, 1) };
            var loot = new S2CLootBroadcast { MonsterId = EncounterRewardLootSource, GoldGained = 0, Items = items };
            session.Send(OpCode.Game_LootBroadcast, loot.Encode());
            _rewardSaver?.Enqueue(info.PlayerId, info.Level, info.Exp, 0, items);
        }
    }
}
