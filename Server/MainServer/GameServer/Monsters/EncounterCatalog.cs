using System.Text.Json;
using GameServer.Logging;
using GameServer.Navigation;
using Microsoft.Extensions.Logging;

namespace GameServer.Monsters
{
    // mapId별 방 봉쇄 전투 목록(Encounters/{mapId}.json). 스폰 포인트처럼 서버 시작 시 읽고, 잘못된 데이터는 부팅을 막는다.
    public static class EncounterCatalog
    {
        private static readonly ILogger Log = GameLog.For("GameServer.Monsters.EncounterCatalog");
        private const string DirectoryName = "Encounters";
        private static readonly JsonSerializerOptions JsonOptions = new() { PropertyNameCaseInsensitive = true };
        private static Dictionary<string, List<EncounterDefinition>>? _byMap;

        public static void EnsureLoaded()
        {
            if (_byMap != null)
            {
                return;
            }

            var result = new Dictionary<string, List<EncounterDefinition>>();
            string directory = Path.Combine(AppContext.BaseDirectory, DirectoryName);
            if (Directory.Exists(directory))
            {
                foreach (string path in Directory.EnumerateFiles(directory, "*.json"))
                {
                    string mapId = Path.GetFileNameWithoutExtension(path);
                    try
                    {
                        List<EncounterDefinition> encounters = Parse(File.ReadAllText(path));
                        foreach (EncounterDefinition encounter in encounters)
                        {
                            Validate(encounter, NavGridCatalog.GetRaw(mapId));
                        }

                        result[mapId] = encounters;
                        Log.LogInformation("방 봉쇄 전투 로드 완료 : {MapId} ({Count}개)", mapId, encounters.Count);
                    }
                    catch (Exception exception)
                    {
                        throw new InvalidOperationException($"방 봉쇄 전투 파일 파싱 실패 : {path}", exception);
                    }
                }
            }

            _byMap = result;
        }

        public static List<EncounterDefinition> Parse(string json) =>
            JsonSerializer.Deserialize<EncounterFile>(json, JsonOptions)?.Encounters ?? new List<EncounterDefinition>();

        private static void Validate(EncounterDefinition encounter, NavGrid? grid)
        {
            string id = encounter.EncounterId;
            if (string.IsNullOrEmpty(id) || !encounter.Area.IsDefined || encounter.Waves.Count == 0)
            {
                throw new InvalidOperationException($"전투 '{id}'에는 encounterId, area, waves가 모두 필요합니다.");
            }

            foreach (EncounterWave wave in encounter.Waves)
            {
                if (wave.Spawns.Count == 0)
                {
                    throw new InvalidOperationException($"전투 '{id}'에 비어 있는 웨이브가 있습니다.");
                }

                foreach (EncounterSpawn spawn in wave.Spawns)
                {
                    if (!MonsterDefinitionCatalog.Exists(spawn.MonsterType))
                    {
                        throw new InvalidOperationException($"전투 '{id}'의 몬스터 타입 '{spawn.MonsterType}'이 MonsterDefinitions.json에 없습니다.");
                    }

                    if (!encounter.Area.Contains(spawn.X, spawn.Z) || (grid != null && !grid.IsWalkableAt(spawn.X, spawn.Z)))
                    {
                        throw new InvalidOperationException($"전투 '{id}'의 소환 위치({spawn.X}, {spawn.Z})가 방 밖이거나 이동 불가 칸입니다.");
                    }
                }
            }
        }

        public static List<EncounterDefinition> GetForMap(string mapId)
        {
            EnsureLoaded();
            return _byMap!.TryGetValue(mapId, out var encounters) ? encounters : new List<EncounterDefinition>();
        }
    }
}
