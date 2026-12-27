namespace GameServer.Monsters
{
    // 보스 처치 보상 하나. Encounters/{mapId}.json의 bossRewards에서 읽는다(EncounterCatalog). 진행은 GameRoom.BossRewards.cs가 맡는다.
    public class BossRewardDefinition
    {
        // 상태 알림(Game_EncounterStateNotify)의 encounterId. 클라이언트 BossRewardView.rewardId와 같아야 한다.
        public string RewardId { get; init; } = string.Empty;

        // 이 스폰 포인트의 몬스터가 쓰러지면 보상이 열린다. 방 범위는 그 포인트의 area를 쓴다.
        public string BossPointId { get; init; } = string.Empty;

        // 상자와 포탈이 남아 있는 시간. 보스 리스폰 시간보다 짧아야 한다.
        public float DurationSeconds { get; init; } = 100f;

        // id는 "Reward_"로 시작한다 - 클라이언트가 씬에 마커가 없는 상자로 알아보고 서버 좌표에 만든다.
        public BossRewardChest Chest { get; init; } = new();

        public BossRewardPortal Portal { get; init; } = new();
    }

    public class BossRewardChest
    {
        public const string IdPrefix = "Reward_";

        public string Id { get; init; } = string.Empty;
        public float X { get; init; }
        public float Y { get; init; }
        public float Z { get; init; }
        public float Radius { get; init; }
        public string LootTableKey { get; init; } = string.Empty;
    }

    // 도착 맵의 진입 지점까지 포함한 MapSwap 포탈. 위치는 맵 프리팹의 BossRewardView가 여는 포탈과 같아야 한다.
    public class BossRewardPortal
    {
        public float X { get; init; }
        public float Z { get; init; }
        public float Radius { get; init; }
        public string TargetMapId { get; init; } = string.Empty;
        public float DestinationX { get; init; }
        public float DestinationY { get; init; }
        public float DestinationZ { get; init; }
        public float DestinationRotationY { get; init; }
    }
}
