using System.Collections.Generic;
using System.Linq;
using System.Text;
using Incheol.Controller.Interaction;
using Incheol.Models.Define;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.SceneManagement;

namespace Incheol.Editor
{
    /// <summary>
    /// 맵 프리팹에 보물상자 후보(TreasureChestSpawnPointMarker)를 자동으로 흩뿌리는 에디터 도구.
    ///
    /// 1) 프리팹을 격리된 프리뷰 씬에 올려 1m 격자로 바닥을 조사한다(바닥 기울기 + 몸 높이 구간에 장애물이 없는지 - MonsterNavGridExporter와 같은 기준).
    /// 2) 플레이어 시작 위치(RespawnPoint)에서 걸어서 갈 수 있는 칸만 남긴다(한 칸 높이 차 MaxStepPerCell 이하로 이어지는 칸을 BFS로 퍼뜨린다).
    /// 3) 상자와 개봉 반경이 들어갈 만큼 평평하고 트인 칸 중에서, 기존 후보/시작 위치/게이트/몬스터 구역과 거리를 두고
    ///    서로 최소 간격 이상 떨어지게 무작위로 뽑는다(Poisson-disk 방식 - 맵 전체에 고르게 퍼진다).
    /// 4) 시작 위치에서의 실제 이동 거리(+ 높은 곳 가산점)가 가까운 순서로 Basic / Hidden / Rare 등급을 매긴다.
    ///
    /// 기존 후보는 건드리지 않고 뒤에 이어 붙인다. dryRun이면 프리팹을 수정하지 않고 결과만 보고한다.
    /// </summary>
    public static class TreasureChestAutoPlacer
    {
        private const float CellSize = 1f;
        private const float ProbeTopY = 80f;
        private const float ProbeDistance = 200f;
        private const float MinGroundNormalY = 0.65f;   // 약 49도보다 가파르면 바닥으로 보지 않는다(계단 콜라이더가 40~50도 경사로다).
        private const float MaxStepPerCell = 0.9f;      // 1m 이동에 오를 수 있는 높이(계단 경사).
        private const float BodyRadius = 0.3f;          // 캐릭터 몸 반경.
        private const float BandBottom = 0.5f;          // 이보다 낮은 물체는 걸어 넘는다.
        private const float BandTop = 1.9f;             // 캐릭터 키.
        private const float ChestFlatNormalY = 0.9f;    // 상자를 세우는 자리는 거의 평평해야 한다.
        private const float MinCandidateY = -0.5f;      // 이보다 낮으면 물/바다로 본다.
        private const int ClearRadiusCells = 2;         // 상자 주변 2m가 모두 걸을 수 있고 평평해야 한다(개봉 반경 1.5m).
        private const float FlatTolerance = 0.4f;

        private const float RespawnClearance = 12f;
        private const float GateClearance = 8f;
        private const float MonsterAreaClearance = 6f;

        private const string ChestNamePrefix = "TreasureChestSpawn";

        public class PlacedCandidate
        {
            public Vector3 position;
            public float pathDistance;
            public ChestLootTableKey key;
        }

        private struct Cell
        {
            public bool walkable;
            public float y;
            public float normalY;
            public int pathDistance; // -1 = 시작 위치에서 갈 수 없음
        }

        [MenuItem("Tools/Map/Auto Place Treasure Chest Candidates (Floor001, dry run)")]
        private static void DryRunFloor001()
        {
            Debug.Log(Run("Assets/AddressableAssets/Prefabs/Object/Maps/Floor001.prefab", 40, 20261213, true, null));
        }

        /// <param name="spawnCounts">null이 아니면 TreasureChestSpawnPlan의 등급별 동시 개수를 이 값으로 바꾼다.</param>
        public static string Run(string prefabPath, int newCount, int seed, bool dryRun, Dictionary<ChestLootTableKey, int> spawnCounts,
            float basicRatio = 0.45f, float hiddenRatio = 0.275f)
        {
            var report = new StringBuilder();
            GameObject prefab = AssetDatabase.LoadAssetAtPath<GameObject>(prefabPath);
            if (prefab == null)
            {
                return $"프리팹을 찾을 수 없습니다: {prefabPath}";
            }

            // ---- 기준 지점 수집 ----
            Transform respawn = prefab.transform.Find("RespawnPoint");
            if (respawn == null)
            {
                return "RespawnPoint가 없어 시작 위치를 알 수 없습니다.";
            }

            List<Vector3> existing = prefab.GetComponentsInChildren<TreasureChestSpawnPointMarker>(true).Select(m => m.transform.position).ToList();
            List<Vector3> gates = prefab.GetComponentsInChildren<DungeonGateSpawnPointMarker>(true).Select(m => m.transform.position).ToList();
            Transform monsterRoot = prefab.transform.Find("MonsterRespawnPoints");
            List<Vector3> monsters = monsterRoot == null
                ? new List<Vector3>()
                : monsterRoot.Cast<Transform>().Select(t => t.position).ToList();

            // ---- 1) 바닥 조사 ----
            Scene scene = EditorSceneManager.NewPreviewScene();
            Cell[,] cells;
            int width, height;
            float originX, originZ;
            try
            {
                var instance = (GameObject)PrefabUtility.InstantiatePrefab(prefab, scene);
                Physics.SyncTransforms();
                PhysicsScene physics = scene.GetPhysicsScene();

                Bounds bounds = GetPlayableBounds(instance);
                originX = Mathf.Floor(bounds.min.x);
                originZ = Mathf.Floor(bounds.min.z);
                width = Mathf.CeilToInt(bounds.size.x / CellSize);
                height = Mathf.CeilToInt(bounds.size.z / CellSize);
                cells = new Cell[width, height];

                var hits = new RaycastHit[16];
                var overlap = new Collider[8];
                for (int cx = 0; cx < width; cx++)
                {
                    for (int cz = 0; cz < height; cz++)
                    {
                        float x = originX + (cx + 0.5f) * CellSize;
                        float z = originZ + (cz + 0.5f) * CellSize;
                        cells[cx, cz] = ProbeCell(physics, hits, overlap, x, z);
                    }
                }

                report.AppendLine($"[조사] 범위 x[{originX:F0},{originX + width * CellSize:F0}] z[{originZ:F0},{originZ + height * CellSize:F0}], {width}x{height}칸");
            }
            finally
            {
                EditorSceneManager.ClosePreviewScene(scene);
            }

            // ---- 2) 시작 위치에서 걸어서 갈 수 있는 칸 ----
            if (!TryFindStartCell(cells, width, height, originX, originZ, respawn.position, out Vector2Int start))
            {
                return report.Append("시작 위치 근처에서 걸을 수 있는 바닥을 찾지 못했습니다.").ToString();
            }

            int reachable = FloodFill(cells, width, height, start);
            report.AppendLine($"[도달 가능] 시작 칸 {start} (바닥 y={cells[start.x, start.y].y:F2}), 걸어서 갈 수 있는 칸 {reachable}개(약 {reachable * CellSize * CellSize:F0}㎡)");

            // 검증용: 기존 후보 자리를 이 판정으로도 갈 수 있다고 보는지(실제로 갈 수 있는 곳이므로 대부분 도달 가능이어야 기준이 맞다).
            int existingReached = existing.Count(e =>
            {
                int ex = Mathf.FloorToInt((e.x - originX) / CellSize), ez = Mathf.FloorToInt((e.z - originZ) / CellSize);
                for (int dx = -2; dx <= 2; dx++)
                {
                    for (int dz = -2; dz <= 2; dz++)
                    {
                        int x = ex + dx, z = ez + dz;
                        if (x >= 0 && z >= 0 && x < width && z < height && cells[x, z].pathDistance >= 0)
                        {
                            return true;
                        }
                    }
                }

                return false;
            });
            report.AppendLine($"[검증] 기존 후보 {existing.Count}개 중 {existingReached}개가 도달 가능으로 판정됨");

            // ---- 3) 상자를 둘 수 있는 칸 ----
            var spots = new List<(Vector3 pos, int dist)>();
            for (int cx = ClearRadiusCells; cx < width - ClearRadiusCells; cx++)
            {
                for (int cz = ClearRadiusCells; cz < height - ClearRadiusCells; cz++)
                {
                    if (IsGoodChestSpot(cells, cx, cz))
                    {
                        Cell c = cells[cx, cz];
                        spots.Add((new Vector3(originX + (cx + 0.5f) * CellSize, c.y, originZ + (cz + 0.5f) * CellSize), c.pathDistance));
                    }
                }
            }

            report.AppendLine($"[후보 가능 칸] {spots.Count}개");

            // 고정 장애(거리를 둘 지점)와 그 반경
            var blockers = new List<(Vector3 p, float r)>();
            blockers.Add((respawn.position, RespawnClearance));
            blockers.AddRange(gates.Select(g => (g, GateClearance)));
            blockers.AddRange(monsters.Select(m => (m, MonsterAreaClearance)));
            spots = spots.Where(s => blockers.All(b => HorizontalDistance(s.pos, b.p) >= b.r)).ToList();

            // ---- Poisson-disk: 간격을 줄여 가며 newCount개가 들어가는 가장 넓은 간격을 찾는다 ----
            var random = new System.Random(seed);
            List<(Vector3 pos, int dist)> shuffled = spots.OrderBy(_ => random.Next()).ToList();
            List<(Vector3 pos, int dist)> picked = null;
            float spacing = 60f;
            for (; spacing >= 4f; spacing -= 1f)
            {
                picked = PoissonPick(shuffled, existing, spacing, newCount);
                if (picked.Count >= newCount)
                {
                    break;
                }
            }

            if (picked == null || picked.Count < newCount)
            {
                return report.Append($"요청한 {newCount}개를 놓을 자리가 부족합니다({picked?.Count ?? 0}개).").ToString();
            }

            report.AppendLine($"[배치] 최소 간격 {spacing:F0}m로 {picked.Count}개 선택 (기존 후보와도 이 간격 유지)");

            // ---- 4) 등급: 실제 이동 거리 + 높은 곳 가산점 ----
            float baseY = cells[start.x, start.y].y;
            List<PlacedCandidate> placed = picked
                .Select(p => new PlacedCandidate { position = p.pos, pathDistance = p.dist + 5f * Mathf.Max(0f, p.pos.y - 1f) })
                .OrderBy(p => p.pathDistance)
                .ToList();
            int basicCount = Mathf.RoundToInt(newCount * basicRatio);
            int hiddenCount = Mathf.RoundToInt(newCount * hiddenRatio);
            for (int i = 0; i < placed.Count; i++)
            {
                placed[i].key = i < basicCount ? ChestLootTableKey.TreasureChestBasic
                    : i < basicCount + hiddenCount ? ChestLootTableKey.TreasureChestHidden
                    : ChestLootTableKey.TreasureChestRare;
            }

            foreach (IGrouping<ChestLootTableKey, PlacedCandidate> g in placed.GroupBy(p => p.key))
            {
                report.AppendLine($"  {g.Key}: {g.Count()}개, 이동 거리 점수 {g.Min(p => p.pathDistance):F0}~{g.Max(p => p.pathDistance):F0}");
            }

            report.AppendLine(DrawAsciiMap(cells, width, height, originX, originZ, existing, placed, respawn.position));

            if (dryRun)
            {
                report.AppendLine("[dry run] 프리팹은 수정하지 않았습니다.");
                return report.ToString();
            }

            // ---- 프리팹에 마커 추가 ----
            // 주의: PrefabUtility.LoadPrefabContents + SaveAsPrefabAsset으로 저장하면 Floor001에서 중첩 프리팹 오브젝트 일부
            // (산/나무/기둥 LOD 11개)가 함께 사라지는 문제가 있었다(2026-12-13 확인). 그래서 Unity 저장을 거치지 않고
            // 프리팹 YAML에 마커 블록만 덧붙이고, 등급별 동시 개수 줄만 바꾼다.
            TreasureChestSpawnPlan plan = prefab.GetComponentInChildren<TreasureChestSpawnPlan>(true);
            if (plan == null)
            {
                return report.Append("TreasureChestSpawnPlan이 없습니다.").ToString();
            }

            if (!AssetDatabase.TryGetGUIDAndLocalFileIdentifier(plan.transform, out string _, out long planTransformId))
            {
                return report.Append("TreasureChestSpawnPlan의 Transform fileID를 찾지 못했습니다.").ToString();
            }

            string markerScriptGuid = AssetDatabase.FindAssets("TreasureChestSpawnPointMarker t:MonoScript")
                .Select(AssetDatabase.GUIDToAssetPath)
                .Where(p => AssetDatabase.LoadAssetAtPath<MonoScript>(p)?.GetClass() == typeof(TreasureChestSpawnPointMarker))
                .Select(AssetDatabase.AssetPathToGUID)
                .FirstOrDefault();
            if (string.IsNullOrEmpty(markerScriptGuid))
            {
                return report.Append("TreasureChestSpawnPointMarker 스크립트 GUID를 찾지 못했습니다.").ToString();
            }

            string fullPath = System.IO.Path.GetFullPath(prefabPath);
            string text = System.IO.File.ReadAllText(fullPath);
            string nl = text.Contains("\r\n") ? "\r\n" : "\n";

            var usedIds = new HashSet<long>(System.Text.RegularExpressions.Regex.Matches(text, @"&(-?\d+)")
                .Cast<System.Text.RegularExpressions.Match>()
                .Select(m => long.Parse(m.Groups[1].Value)));
            var idRandom = new System.Random(seed);
            long NewFileId()
            {
                while (true)
                {
                    var bytes = new byte[8];
                    idRandom.NextBytes(bytes);
                    long v = System.BitConverter.ToInt64(bytes, 0) & long.MaxValue;
                    if (v >= 1_000_000_000_000_000_000L && usedIds.Add(v))
                    {
                        return v;
                    }
                }
            }

            string F(float v) => (Mathf.Abs(v) < 0.0005f ? 0f : v).ToString("0.###", System.Globalization.CultureInfo.InvariantCulture);

            var usedNames = new HashSet<string>(prefab.GetComponentsInChildren<Transform>(true).Select(t => t.name));
            var blocks = new StringBuilder();
            var childLines = new StringBuilder();
            int nextIndex = 1;
            foreach (PlacedCandidate p in placed)
            {
                string name;
                do
                {
                    name = $"{ChestNamePrefix}{nextIndex++:D3}";
                } while (usedNames.Contains(name));

                usedNames.Add(name);
                long goId = NewFileId(), trId = NewFileId(), mbId = NewFileId();
                Vector3 local = plan.transform.InverseTransformPoint(p.position);
                childLines.Append($"  - {{fileID: {trId}}}{nl}");
                blocks.Append(string.Join(nl,
                    $"--- !u!1 &{goId}",
                    "GameObject:",
                    "  m_ObjectHideFlags: 0",
                    "  m_CorrespondingSourceObject: {fileID: 0}",
                    "  m_PrefabInstance: {fileID: 0}",
                    "  m_PrefabAsset: {fileID: 0}",
                    "  serializedVersion: 6",
                    "  m_Component:",
                    $"  - component: {{fileID: {trId}}}",
                    $"  - component: {{fileID: {mbId}}}",
                    "  m_Layer: 0",
                    $"  m_Name: {name}",
                    "  m_TagString: Untagged",
                    "  m_Icon: {fileID: 0}",
                    "  m_NavMeshLayer: 0",
                    "  m_StaticEditorFlags: 0",
                    "  m_IsActive: 1",
                    $"--- !u!4 &{trId}",
                    "Transform:",
                    "  m_ObjectHideFlags: 0",
                    "  m_CorrespondingSourceObject: {fileID: 0}",
                    "  m_PrefabInstance: {fileID: 0}",
                    "  m_PrefabAsset: {fileID: 0}",
                    $"  m_GameObject: {{fileID: {goId}}}",
                    "  serializedVersion: 2",
                    "  m_LocalRotation: {x: 0, y: 0, z: 0, w: 1}",
                    $"  m_LocalPosition: {{x: {F(local.x)}, y: {F(local.y)}, z: {F(local.z)}}}",
                    "  m_LocalScale: {x: 1, y: 1, z: 1}",
                    "  m_ConstrainProportionsScale: 0",
                    "  m_Children: []",
                    $"  m_Father: {{fileID: {planTransformId}}}",
                    "  m_LocalEulerAnglesHint: {x: 0, y: 0, z: 0}",
                    $"--- !u!114 &{mbId}",
                    "MonoBehaviour:",
                    "  m_ObjectHideFlags: 0",
                    "  m_CorrespondingSourceObject: {fileID: 0}",
                    "  m_PrefabInstance: {fileID: 0}",
                    "  m_PrefabAsset: {fileID: 0}",
                    $"  m_GameObject: {{fileID: {goId}}}",
                    "  m_Enabled: 1",
                    "  m_EditorHideFlags: 0",
                    $"  m_Script: {{fileID: 11500000, guid: {markerScriptGuid}, type: 3}}",
                    "  m_Name: ",
                    "  m_EditorClassIdentifier: Assembly-CSharp::Incheol.Controller.Interaction.TreasureChestSpawnPointMarker",
                    $"  lootTableKey: {(int)p.key}",
                    "  interactRadius: 1.5")).Append(nl);
            }

            // 부모(TreasureChestSpawnPlan) Transform의 m_Children 끝에 새 자식 추가
            string nlRe = System.Text.RegularExpressions.Regex.Escape(nl);
            var childrenMatch = System.Text.RegularExpressions.Regex.Match(text,
                $@"(?s)--- !u!4 &{planTransformId}{nlRe}Transform:{nlRe}.*?  m_Children:{nlRe}(?:  - \{{fileID: -?\d+\}}{nlRe})*");
            if (!childrenMatch.Success)
            {
                return report.Append("프리팹 YAML에서 TreasureChestSpawnPlan Transform의 m_Children을 찾지 못했습니다(변경 없음).").ToString();
            }

            int insertAt = childrenMatch.Index + childrenMatch.Length;
            text = text.Substring(0, insertAt) + childLines + text.Substring(insertAt);

            // 등급별 동시 개수 갱신(이미 있는 항목만 - 없는 등급은 인스펙터에서 추가해야 한다)
            if (spawnCounts != null)
            {
                foreach (KeyValuePair<ChestLootTableKey, int> kv in spawnCounts)
                {
                    var countRe = new System.Text.RegularExpressions.Regex($@"(  - lootTableKey: {(int)kv.Key}{nlRe}    count: )\d+");
                    if (countRe.IsMatch(text))
                    {
                        text = countRe.Replace(text, $"${{1}}{kv.Value}", 1);
                        report.AppendLine($"[동시 개수] {kv.Key}={kv.Value}");
                    }
                    else
                    {
                        report.AppendLine($"[경고] TreasureChestSpawnPlan에 {kv.Key} 항목이 없어 동시 개수를 바꾸지 못했습니다(인스펙터에서 추가 필요).");
                    }
                }
            }

            if (!text.EndsWith(nl))
            {
                text += nl;
            }

            text += blocks.ToString();
            System.IO.File.WriteAllText(fullPath, text, new UTF8Encoding(false));
            AssetDatabase.ImportAsset(prefabPath, ImportAssetOptions.ForceUpdate);
            report.AppendLine($"[저장] {prefabPath}에 후보 {placed.Count}개 추가 (YAML 직접 추가)");

            return report.ToString();
        }

        // 지형/길/건물 등 실제 꾸며진 영역(Asset 하위 콜라이더)으로 조사 범위를 잡는다. 바깥 바다까지 훑지 않기 위함이다.
        private static Bounds GetPlayableBounds(GameObject instance)
        {
            // LandMass(바깥 바다/섬 지형)는 꾸며진 영역보다 훨씬 넓어서 범위 계산에서 뺀다.
            Transform asset = instance.transform.Find("Asset");
            Transform landMass = asset != null ? asset.Find("LandMass") : null;
            Collider[] colliders = asset == null
                ? new Collider[0]
                : asset.GetComponentsInChildren<Collider>(true).Where(c => landMass == null || !c.transform.IsChildOf(landMass)).ToArray();
            if (colliders.Length == 0)
            {
                colliders = instance.GetComponentsInChildren<Collider>(true);
            }

            Bounds b = colliders[0].bounds;
            foreach (Collider c in colliders)
            {
                b.Encapsulate(c.bounds);
            }

            return b;
        }

        // 위에서 아래로 맞은 면들 중, 평평하고 그 위 몸 높이 구간이 비어 있는 가장 높은 면을 바닥으로 본다
        // (나무 꼭대기나 바위 윗면처럼 위가 막힌/좁은 면은 건너뛴다).
        private static Cell ProbeCell(PhysicsScene physics, RaycastHit[] hits, Collider[] overlap, float x, float z)
        {
            int count = physics.Raycast(new Vector3(x, ProbeTopY, z), Vector3.down, hits, ProbeDistance, Physics.DefaultRaycastLayers, QueryTriggerInteraction.Ignore);
            System.Array.Sort(hits, 0, count, Comparer<RaycastHit>.Create((a, b) => a.distance.CompareTo(b.distance)));

            // 가장 위에 맞은 면만 본다. 나무/바위처럼 바닥까지 닿는 콜라이더의 윗면은 주변과 높이 차가 커서 BFS에서 섬으로 떨어져 나간다.
            if (count > 0)
            {
                RaycastHit hit = hits[0];
                if (hit.normal.y >= MinGroundNormalY)
                {
                    float y = hit.point.y;
                    // 몸통(캡슐) 구간에 발밑 바닥 말고 다른 콜라이더가 있으면 막힌 칸. 경사로/계단은 발밑 콜라이더 자체가 몸통 아래쪽에
                    // 걸칠 수 있으므로 발밑 콜라이더는 제외한다.
                    int n = physics.OverlapCapsule(new Vector3(x, y + BandBottom + BodyRadius, z), new Vector3(x, y + BandTop - BodyRadius, z), BodyRadius,
                        overlap, Physics.DefaultRaycastLayers, QueryTriggerInteraction.Ignore);
                    bool blocked = false;
                    for (int i = 0; i < n && !blocked; i++)
                    {
                        blocked = overlap[i] != hit.collider;
                    }

                    if (!blocked)
                    {
                        return new Cell { walkable = true, y = y, normalY = hit.normal.y, pathDistance = -1 };
                    }
                }
            }

            return new Cell { walkable = false, y = 0f, pathDistance = -1 };
        }

        private static bool TryFindStartCell(Cell[,] cells, int width, int height, float originX, float originZ, Vector3 position, out Vector2Int start)
        {
            int sx = Mathf.FloorToInt((position.x - originX) / CellSize);
            int sz = Mathf.FloorToInt((position.z - originZ) / CellSize);
            for (int r = 0; r <= 5; r++)
            {
                for (int dx = -r; dx <= r; dx++)
                {
                    for (int dz = -r; dz <= r; dz++)
                    {
                        int x = sx + dx, z = sz + dz;
                        if (x >= 0 && z >= 0 && x < width && z < height && cells[x, z].walkable)
                        {
                            start = new Vector2Int(x, z);
                            return true;
                        }
                    }
                }
            }

            start = default;
            return false;
        }

        private static int FloodFill(Cell[,] cells, int width, int height, Vector2Int start)
        {
            var queue = new Queue<Vector2Int>();
            cells[start.x, start.y].pathDistance = 0;
            queue.Enqueue(start);
            int reached = 1;
            var dirs = new[] { Vector2Int.right, Vector2Int.left, Vector2Int.up, Vector2Int.down };

            while (queue.Count > 0)
            {
                Vector2Int p = queue.Dequeue();
                Cell from = cells[p.x, p.y];
                foreach (Vector2Int d in dirs)
                {
                    Vector2Int n = p + d;
                    if (n.x < 0 || n.y < 0 || n.x >= width || n.y >= height)
                    {
                        continue;
                    }

                    ref Cell to = ref cells[n.x, n.y];
                    // 바다(MinCandidateY 아래)로는 퍼지지 않는다 - 섬 맵이라 바다 밑바닥을 통해 엉뚱한 곳이 이어지는 것을 막는다.
                    if (!to.walkable || to.pathDistance >= 0 || to.y < MinCandidateY || Mathf.Abs(to.y - from.y) > MaxStepPerCell)
                    {
                        continue;
                    }

                    to.pathDistance = from.pathDistance + 1;
                    reached++;
                    queue.Enqueue(n);
                }
            }

            return reached;
        }

        private static bool IsGoodChestSpot(Cell[,] cells, int cx, int cz)
        {
            Cell center = cells[cx, cz];
            if (center.pathDistance < 0 || center.y < MinCandidateY || center.normalY < ChestFlatNormalY)
            {
                return false;
            }

            for (int dx = -ClearRadiusCells; dx <= ClearRadiusCells; dx++)
            {
                for (int dz = -ClearRadiusCells; dz <= ClearRadiusCells; dz++)
                {
                    if (dx * dx + dz * dz > ClearRadiusCells * ClearRadiusCells)
                    {
                        continue;
                    }

                    Cell c = cells[cx + dx, cz + dz];
                    if (c.pathDistance < 0 || Mathf.Abs(c.y - center.y) > FlatTolerance)
                    {
                        return false;
                    }
                }
            }

            return true;
        }

        private static List<(Vector3 pos, int dist)> PoissonPick(List<(Vector3 pos, int dist)> shuffled, List<Vector3> existing, float spacing, int max)
        {
            var picked = new List<(Vector3 pos, int dist)>();
            foreach ((Vector3 pos, int dist) s in shuffled)
            {
                if (existing.Any(e => HorizontalDistance(e, s.pos) < spacing) || picked.Any(p => HorizontalDistance(p.pos, s.pos) < spacing))
                {
                    continue;
                }

                picked.Add(s);
                if (picked.Count >= max)
                {
                    break;
                }
            }

            return picked;
        }

        private static float HorizontalDistance(Vector3 a, Vector3 b)
        {
            float dx = a.x - b.x, dz = a.z - b.z;
            return Mathf.Sqrt(dx * dx + dz * dz);
        }

        // 5m당 한 글자. '.' 걸어서 갈 수 있음, ' ' 갈 수 없음, E 기존 후보, B/H/R 새 후보, S 시작 위치.
        private static string DrawAsciiMap(Cell[,] cells, int width, int height, float originX, float originZ,
            List<Vector3> existing, List<PlacedCandidate> placed, Vector3 respawn)
        {
            const int step = 5;
            int w = width / step + 1, h = height / step + 1;
            var grid = new char[w, h];
            for (int x = 0; x < w; x++)
            {
                for (int z = 0; z < h; z++)
                {
                    bool any = false;
                    for (int dx = 0; dx < step && !any; dx++)
                    {
                        for (int dz = 0; dz < step && !any; dz++)
                        {
                            int cx = x * step + dx, cz = z * step + dz;
                            any = cx < width && cz < height && cells[cx, cz].pathDistance >= 0;
                        }
                    }

                    grid[x, z] = any ? '.' : ' ';
                }
            }

            void Mark(Vector3 p, char c)
            {
                int x = Mathf.FloorToInt((p.x - originX) / CellSize) / step;
                int z = Mathf.FloorToInt((p.z - originZ) / CellSize) / step;
                if (x >= 0 && z >= 0 && x < w && z < h)
                {
                    grid[x, z] = c;
                }
            }

            existing.ForEach(e => Mark(e, 'E'));
            placed.ForEach(p => Mark(p.position, p.key == ChestLootTableKey.TreasureChestBasic ? 'B' : p.key == ChestLootTableKey.TreasureChestHidden ? 'H' : 'R'));
            Mark(respawn, 'S');

            var sb = new StringBuilder();
            sb.AppendLine($"[지도] 위=북(+z), 한 글자=5m, x {originX:F0}부터. '.' 이동 가능, S 시작, E 기존, B/H/R 새 후보");
            for (int z = h - 1; z >= 0; z--)
            {
                for (int x = 0; x < w; x++)
                {
                    sb.Append(grid[x, z]);
                }

                sb.AppendLine();
            }

            return sb.ToString();
        }
    }
}
