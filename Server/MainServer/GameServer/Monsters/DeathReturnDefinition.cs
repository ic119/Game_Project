using GameServer.Maps;

namespace GameServer.Monsters
{
    // Encounters/{mapId}.json의 deathReturn: 이 맵에서 죽으면 공략 실패로 targetMapId의 destination에서 부활한다.
    // 맵 데이터(MapData)는 에디터에서 다시 내보내면 덮어쓰이므로 손으로 관리하는 이 파일에 둔다.
    public class DeathReturnDefinition
    {
        public string TargetMapId { get; init; } = string.Empty;
        public MapPoint? Destination { get; init; }
    }
}
