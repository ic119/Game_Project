using GameServer.Items;
using GameServer.Logging;
using GameServer.Maps;
using GameServer.Monsters;
using Microsoft.Extensions.Logging;

namespace GameServer.Quests
{
    // Quests/Quests.json을 부팅 시 한 번 읽는다. 아이템/몬스터 정의와 맵 데이터를 먼저 읽어야 한다.
    public static class QuestCatalog
    {
        private static readonly ILogger Log = GameLog.For("GameServer.Quests.QuestCatalog");

        private static QuestTable? _current;

        public static QuestTable Current
            => _current ?? throw new InvalidOperationException("QuestCatalog.EnsureLoaded가 호출되지 않았습니다.");

        public static void EnsureLoaded()
        {
            if (_current is not null)
                return;

            string path = Path.Combine(AppContext.BaseDirectory, "Quests", "Quests.json");
            if (!File.Exists(path))
                throw new InvalidOperationException($"퀘스트 정의 파일이 없습니다: {path}");

            try
            {
                _current = QuestTable.Parse(File.ReadAllText(path), ItemCatalog.All,
                    MonsterDefinitionCatalog.Exists, MapDataCatalog.NpcTypes);
            }
            catch (Exception exception)
            {
                throw new InvalidOperationException($"퀘스트 정의 파일 로드 실패 : {path}", exception);
            }

            Log.LogInformation("퀘스트 정의 로드 완료 : {Count}개", _current.All.Count);
        }
    }
}
