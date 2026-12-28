using System.Text.Json;
using GameServer.Items;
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
        private static readonly Dictionary<string, List<BossRewardDefinition>> _rewardsByMap = new();
        private static readonly Dictionary<string, List<KeyGateDefinition>> _gatesByMap = new();
        private static readonly Dictionary<string, DeathReturnDefinition> _deathReturnByMap = new();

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

                        List<BossRewardDefinition> rewards = ParseBossRewards(File.ReadAllText(path));
                        rewards.ForEach(Validate);
                        _rewardsByMap[mapId] = rewards;

                        List<KeyGateDefinition> gates = ParseKeyGates(File.ReadAllText(path));
                        gates.ForEach(Validate);
                        _gatesByMap[mapId] = gates;

                        if (ParseDeathReturn(File.ReadAllText(path)) is { } deathReturn)
                        {
                            Validate(deathReturn);
                            _deathReturnByMap[mapId] = deathReturn;
                        }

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

        public static List<BossRewardDefinition> ParseBossRewards(string json) =>
            JsonSerializer.Deserialize<EncounterFile>(json, JsonOptions)?.BossRewards ?? new List<BossRewardDefinition>();

        public static List<KeyGateDefinition> ParseKeyGates(string json) =>
            JsonSerializer.Deserialize<EncounterFile>(json, JsonOptions)?.KeyGates ?? new List<KeyGateDefinition>();

        public static DeathReturnDefinition? ParseDeathReturn(string json) =>
            JsonSerializer.Deserialize<EncounterFile>(json, JsonOptions)?.DeathReturn;

        private static void Validate(DeathReturnDefinition deathReturn)
        {
            if (string.IsNullOrEmpty(deathReturn.TargetMapId) || deathReturn.Destination is null)
            {
                throw new InvalidOperationException("deathReturn에는 targetMapId와 destination이 모두 필요합니다.");
            }
        }

        private static void Validate(KeyGateDefinition gate)
        {
            if (string.IsNullOrEmpty(gate.GateId) || !ItemCatalog.Exists(gate.ItemId) || !gate.Area.IsDefined || gate.Doors.Count == 0)
            {
                throw new InvalidOperationException($"열쇠 문 '{gate.GateId}'의 설정이 올바르지 않습니다(gateId, itemId, area, doors).");
            }
        }

        private static void Validate(BossRewardDefinition reward)
        {
            if (string.IsNullOrEmpty(reward.RewardId) || string.IsNullOrEmpty(reward.BossPointId) || reward.DurationSeconds <= 0f
                || !reward.Chest.Id.StartsWith(BossRewardChest.IdPrefix, StringComparison.Ordinal)
                || !DropTableCatalog.HasTable(reward.Chest.LootTableKey) || string.IsNullOrEmpty(reward.Portal.TargetMapId))
            {
                throw new InvalidOperationException(
                    $"보스 보상 '{reward.RewardId}'의 설정이 올바르지 않습니다(bossPointId, durationSeconds, chest.id/lootTableKey, portal.targetMapId).");
            }
        }

        private static void Validate(EncounterDefinition encounter, NavGrid? grid)
        {
            string id = encounter.EncounterId;
            if (!string.IsNullOrEmpty(encounter.RewardItemId) && !ItemCatalog.Exists(encounter.RewardItemId))
            {
                throw new InvalidOperationException($"전투 '{id}'의 보상 아이템 '{encounter.RewardItemId}'이 ItemDefinitions.json에 없습니다.");
            }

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

        public static List<BossRewardDefinition> GetBossRewardsForMap(string mapId)
        {
            EnsureLoaded();
            return _rewardsByMap.TryGetValue(mapId, out var rewards) ? rewards : new List<BossRewardDefinition>();
        }

        public static List<KeyGateDefinition> GetKeyGatesForMap(string mapId)
        {
            EnsureLoaded();
            return _gatesByMap.TryGetValue(mapId, out var gates) ? gates : new List<KeyGateDefinition>();
        }

        // 이 맵에서 죽으면 공략 실패로 내보내는 맵인지. 아니면 null(그 맵에서 부활한다).
        public static DeathReturnDefinition? GetDeathReturnForMap(string mapId)
        {
            EnsureLoaded();
            return _deathReturnByMap.GetValueOrDefault(mapId);
        }

        public static List<EncounterDefinition> GetForMap(string mapId)
        {
            EnsureLoaded();
            return _byMap!.TryGetValue(mapId, out var encounters) ? encounters : new List<EncounterDefinition>();
        }
    }
}
