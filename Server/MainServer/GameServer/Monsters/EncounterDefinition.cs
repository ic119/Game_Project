namespace GameServer.Monsters
{
    // 방 봉쇄 전투 하나. Encounters/{mapId}.json에서 읽는다(EncounterCatalog). 진행은 GameRoom.Encounters.cs가 맡는다.
    // Area는 봉쇄되는 방의 XZ 직사각형이다 - 클라이언트 맵 프리팹의 RoomEncounterView 영역과 같은 값이어야 한다.
    public class EncounterDefinition
    {
        public string EncounterId { get; init; } = string.Empty;
        public SpawnArea Area { get; init; } = new();
        public float FloorY { get; init; }

        // 방 가장자리에서 이만큼(m) 안쪽까지 들어와야 전투가 시작된다 - 문턱에 걸친 채 봉쇄되지 않게 한다.
        public float TriggerInset { get; init; } = 1f;

        public float WarningSeconds { get; init; } = 1.5f;
        public float SpawnTelegraphSeconds { get; init; } = 1.5f;

        // 봉쇄된 뒤 이 시간 안에 끝내지 못하면 초기화한다.
        public float TimeoutSeconds { get; init; } = 180f;

        // 클리어 후 / 시간 초과 후 다시 시작할 수 있게 되기까지의 시간.
        public float CooldownSeconds { get; init; } = 120f;
        public float FailedCooldownSeconds { get; init; } = 10f;

        // 웨이브를 하나 끝낼 때마다 방 안의 살아 있는 플레이어가 회복하는 양(최대 체력의 %). 0이면 회복 없음.
        public int WaveClearHealPercent { get; init; }

        public List<EncounterWave> Waves { get; init; } = new();

        // 마지막 웨이브를 끝낸 순간 방 안에 살아 있는 플레이어에게 하나씩 주는 아이템(열쇠 등). 비어 있으면 없다.
        public string RewardItemId { get; init; } = string.Empty;
    }

    public class EncounterWave
    {
        public List<EncounterSpawn> Spawns { get; init; } = new();
    }

    public class EncounterSpawn
    {
        public string MonsterType { get; init; } = string.Empty;
        public float X { get; init; }
        public float Z { get; init; }
    }

    // 열쇠가 있어야 들어갈 수 있는 방. Doors 앞에서 ItemId를 하나 쓰면 그 플레이어에게만 열리고, 맵을 벗어나기 전까지 유지된다.
    // Area는 문 안쪽의 방이다 - 열지 않은 플레이어의 "밖에서 안으로" 이동을 거부한다.
    public class KeyGateDefinition
    {
        public string GateId { get; init; } = string.Empty;
        public string ItemId { get; init; } = string.Empty;
        public SpawnArea Area { get; init; } = new();
        public List<KeyGateDoor> Doors { get; init; } = new();

        // 문에서 이 거리(m) 안에 있어야 열쇠를 쓸 수 있다.
        public float UseRadius { get; init; } = 3f;

        // 이 스폰 포인트의 몬스터를 잡으면 ItemId를 준다(막타를 친 사람과 그 방 안에 살아 있는 사람). 비어 있으면 없다.
        public string DropPointId { get; init; } = string.Empty;
    }

    public class KeyGateDoor
    {
        public float X { get; init; }
        public float Z { get; init; }
    }

    public class EncounterFile
    {
        public List<EncounterDefinition> Encounters { get; init; } = new();
        public List<BossRewardDefinition> BossRewards { get; init; } = new();
        public List<KeyGateDefinition> KeyGates { get; init; } = new();
        public DeathReturnDefinition? DeathReturn { get; init; }
    }
}
