using Incheol.Controller.Interaction;
using Incheol.Models.Data;
using Incheol.Models.SO;
using Incheol.Modules;
using Incheol.Utils;
using Incheol.View.UI;
using UnityEngine;

namespace Incheol.Presenter.Scene
{
    /// <summary>
    /// 맵 안의 NpcSpawnPointMarker마다 NpcDatabaseSO에 등록된 프리팹을 생성한다. NPC는 서버와 무관한 클라이언트 전용 오브젝트다.
    /// 첫 입장과 맵 이동에서 SpawnFor를 부른다. 데이터베이스가 아직 안 읽혔으면 읽힌 뒤에 생성한다.
    /// </summary>
    public class NpcSpawner
    {
        private const string DatabaseAddress = "NpcDatabaseSO";

        // 마커 위로 이 높이(m) 안에 지면이 있으면 마커가 지면 아래에 묻힌 것으로 본다.
        private const float GroundProbeHeight = 1f;

        private readonly GameSceneManager owner;
        private readonly ShopPresenter shop;
        private readonly QuestPresenter quests;
        private NpcDatabaseSO database;
        private UI_NpcDialogueView dialogueView;
        private GameObject pendingMap;

        public NpcSpawner(GameSceneManager owner, ShopPresenter shop, QuestPresenter quests)
        {
            this.owner = owner;
            this.shop = shop;
            this.quests = quests;
            AddressableDatabaseLoader.Load<GameSceneManager, NpcDatabaseSO>(owner, DatabaseAddress, HandleDatabaseLoaded);
        }

        public void SpawnFor(GameObject map)
        {
            if (map == null)
            {
                return;
            }

            if (database == null)
            {
                pendingMap = map;
                return;
            }

            foreach (NpcSpawnPointMarker marker in map.GetComponentsInChildren<NpcSpawnPointMarker>(true))
            {
                Spawn(marker);
            }
        }

        private void HandleDatabaseLoaded(NpcDatabaseSO loaded)
        {
            database = loaded;
            quests.AttachNpcs(loaded);

            if (database.dialogueViewPrefab != null)
            {
                dialogueView = Object.Instantiate(database.dialogueViewPrefab, owner.transform);
            }
            else
            {
                DebugLogManager.GenerateErrorMessage<GameSceneManager>("NpcDatabaseSO에 대화창 프리팹이 없습니다.");
            }

            if (database.shopViewPrefab != null)
            {
                shop.AttachView(Object.Instantiate(database.shopViewPrefab, owner.transform));
            }
            else
            {
                DebugLogManager.GenerateErrorMessage<GameSceneManager>("NpcDatabaseSO에 상점 창 프리팹이 없습니다.");
            }

            SpawnFor(pendingMap);
            pendingMap = null;
        }

        private void Spawn(NpcSpawnPointMarker marker)
        {
            if (!database.TryGetByType(marker.npcType, out NpcData data) || data.prefab == null || !data.prefab.RuntimeKeyIsValid())
            {
                DebugLogManager.GenerateErrorMessage<GameSceneManager>($"NpcDatabaseSO에 '{marker.npcType}'의 데이터나 프리팹이 없습니다({marker.name}).");
                return;
            }

            AddressableAssetManager.Instance.LoadPrefabAddress<GameObject>(data.prefab.AssetGUID, prefab =>
            {
                // 로드하는 사이에 맵이 바뀌었으면 마커가 이미 파괴됐다.
                if (marker == null || prefab == null)
                {
                    return;
                }

                GameObject npc = AddressableAssetManager.Instance.InstantiatePrefab(prefab, marker.transform);
                npc.transform.localPosition = Vector3.zero;
                npc.transform.localRotation = Quaternion.identity;
                // 대기 모션의 루트 이동으로 자리에서 밀리지 않게 한다.
                if (npc.TryGetComponent(out Animator animator))
                {
                    animator.applyRootMotion = false;
                }
                AddGravity(npc);
                npc.AddComponent<NpcInteractionController>().Initialize(data, dialogueView, shop, quests);
            });
        }

        // 플레이어처럼 중력을 받아 지면에 내려앉게 한다. 플레이어에게 밀려 자리를 벗어나지 않도록 수평 이동과 회전은 고정한다.
        private static void AddGravity(GameObject npc)
        {
            // 마커가 지면보다 아래에 있으면 바닥을 뚫고 떨어지므로, 그때는 지면 위로 올려 놓고 시작한다.
            Vector3 position = npc.transform.position;
            Vector3 ground = GroundUtils.SnapToGround(position, GroundProbeHeight, GroundProbeHeight, npc.transform);
            if (ground.y > position.y)
            {
                npc.transform.position = ground;
            }

            var body = npc.AddComponent<Rigidbody>();
            body.useGravity = true;
            body.constraints = RigidbodyConstraints.FreezePositionX | RigidbodyConstraints.FreezePositionZ | RigidbodyConstraints.FreezeRotation;
        }
    }
}
