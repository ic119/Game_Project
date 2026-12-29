using DG.Tweening;
using Incheol.Controller;
using Incheol.Models.Define;
using Incheol.Modules;
using Incheol.Modules.Networking;
using Incheol.Utils;
using Incheol.View.UI;
using System.Collections.Generic;
using Unity.Cinemachine;
using UnityEngine;

namespace Incheol.Presenter.Scene
{
    public partial class GameSceneManager : MonoBehaviour
    {
        #region Variable
        private const string gameSceneTag = "GameScene";

        private UI_GameSceneView gameSceneView;
        private PlayerCharacterModel spawnedPlayerModel;
        private MiniMapController miniMapController;
        private UI_ChatView chatView;
        private UI_MonsterTargetView monsterTargetView;
        private UI_BossHudView bossHudView;
        private UI_DropItemPopupView dropItemPopupView;
        private UI_PlayerRespawnPopupView respawnPopupView;

        // 씬 구성의 한 책임씩을 맡는 보조 객체(Awake에서 만든다).
        private InitialLoadingTracker loadingTracker;
        private GameSceneMapPresenter mapPresenter;
        private LocalPlayerSpawner playerSpawner;
        private NpcSpawner npcSpawner;
        private ShopPresenter shopPresenter;
        private QuestPresenter questPresenter;

        /// <summary>
        /// 사망 후 부활 방식을 고르는 시간이 지나면 서버가 마을 부활로 자동 처리한다(CombatTimings.ReviveTimeoutSeconds, 팝업에는 표시하지 않는다).
        /// 실제 부활은 서버의 Game_PlayerRevived를 받을 때 일어난다.
        /// </summary>
        private float lastMonsterTargetedTime;
        private const float MonsterTargetLostTimeoutSeconds = 8f;

        private GameObject inventoryInstance;
        private UI_InventoryView inventoryView;

        /// <summary>
        /// 로컬 플레이어가 보유한 아이템의 런타임 상태(처치 보상으로 쌓이고, 장착/사용/버리기로 바뀐다).
        /// 서버(CharacterItem)와 1:1로 대응한다.
        /// </summary>
        private readonly LocalInventory localInventory = new LocalInventory();

        /// <summary>
        /// 현재 로드되어 있는 맵 프리팹 인스턴스와 그 Addressable 키.
        /// MapPortalController(PortalTeleportType.MapSwap)가 SwapMap을 호출할 때 이전 맵을 정리하는 데 쓴다.
        /// </summary>
        private GameObject currentMapInstance;
        private string currentMapId = nameof(AddressableAssetKey.Floor001);

        /// <summary>
        /// SwapMapAsync가 진행 중인 동안 true. 앞으로 맵이 늘어나 포털을 연달아 통과하거나 같은 프레임에
        /// 중복 호출되는 상황이 잦아질 것을 대비해, 이전 전환이 끝나기 전 새 요청을 무시한다.
        /// </summary>
        private bool isSwappingMap;

        /// <summary>
        /// 물약 사용 요청의 대기 상태와 재사용 대기시간.
        /// </summary>
        private readonly PotionUseState potionState = new PotionUseState();

        /// <summary>
        /// 다음 물약을 쓸 수 있기까지 남은 시간(초). 대기 중이 아니면 0.
        /// </summary>
        public float PotionCooldownRemainingSeconds => potionState.RemainingSeconds;

        /// <summary>
        /// 로컬 플레이어 인스턴스. LocalPlayerSpawner가 이 GameSceneManager(transform) 밑에 생성하고
        /// RespawnPoint의 위치/회전값만 가져다 쓰므로, 맵 프리팹(및 그 안의 RespawnPoint)이 파괴돼도
        /// 함께 파괴되지 않는다.
        /// </summary>
        private GameObject localPlayerInstance;

        /// <summary>
        /// 로컬 플레이어의 PlayerAttackController. MonsterTargeted 구독 해지(OnDestroy)를 위해 들고 있는다.
        /// </summary>
        private PlayerAttackController localPlayerAttackController;

        /// <summary>
        /// 인벤토리 UI(inventoryInstance)의 현재 활성화 여부를 들고 있는 상태값.
        /// I키 토글 시 gameObject.activeSelf를 직접 확인하는 대신 이 값을 기준(source of truth)으로 판단한다.
        /// </summary>
        private bool isInventoryActive = false;

        /// <summary>
        /// logoutButton 연타로 로그아웃 요청이 중복 전송되는 것을 막는 가드.
        /// </summary>
        private bool isLoggingOut = false;
        #endregion

        #region LifeCycle
        private void Awake()
        {
            loadingTracker = new InitialLoadingTracker(this, AbortInitialLoad);
            mapPresenter = new GameSceneMapPresenter(transform);
            playerSpawner = new LocalPlayerSpawner(this);

            if (transform.position != Vector3.zero)
            {
                DebugLogManager.GenerateErrorMessage<GameSceneManager>(
                    $"GameSceneManager가 원점이 아닙니다({transform.position}). 맵/몬스터 좌표계가 어긋날 수 있으니 Transform을 (0,0,0)으로 되돌리세요.");
            }
        }

        private void Start()
        {
            loadingTracker.Begin();
            shopPresenter = new ShopPresenter(localInventory, () => spawnedPlayerModel, RefreshInventoryDisplay);
            questPresenter = new QuestPresenter(this, localInventory, () => spawnedPlayerModel, RefreshInventoryDisplay,
                message => chatView?.AddChatMessage("시스템", message));
            npcSpawner = new NpcSpawner(this, shopPresenter, questPresenter);
            _ = LoadAndInstantiateGameSceneAssetsRoutineAsync();
        }

        private void OnEnable()
        {
            if (GameServerConnectManager.Instance != null)
            {
                GameServerConnectManager.Instance.OnChatReceived += HandleChatReceived;
                GameServerConnectManager.Instance.OnDamageReceived += HandleDamageReceived;
                GameServerConnectManager.Instance.OnMonsterAttacked += HandleMonsterAttackReceived;
                GameServerConnectManager.Instance.OnMonsterAttackDodged += HandleMonsterAttackDodged;
                GameServerConnectManager.Instance.OnMapChangeAcked += HandleMapChangeAcked;
                GameServerConnectManager.Instance.OnMapChangeRejected += HandleMapChangeRejected;
                GameServerConnectManager.Instance.OnExpGained += HandleExpGained;
                GameServerConnectManager.Instance.OnLootReceived += HandleLootReceived;
                GameServerConnectManager.Instance.OnPlayerHpChanged += HandlePlayerHpChanged;
                GameServerConnectManager.Instance.OnPlayerRevived += HandlePlayerRevived;
                GameServerConnectManager.Instance.OnPlayerMpChanged += HandlePlayerMpChanged;
                GameServerConnectManager.Instance.OnPlayerDefenseChanged += HandlePlayerDefenseChanged;
                GameServerConnectManager.Instance.OnUseItemResult += HandleUseItemResult;
                GameServerConnectManager.Instance.OnPositionCorrected += HandlePositionCorrected;
                GameServerConnectManager.Instance.OnServerError += HandleGameServerError;
                GameServerConnectManager.Instance.OnKicked += HandleSessionKicked;
                GameServerConnectManager.Instance.OnDisconnected += HandleGameServerDisconnected;
                GameServerConnectManager.Instance.OnEntered += HandleGameServerEntered;
                GameServerConnectManager.Instance.OnReconnecting += HandleGameServerReconnecting;
                GameServerConnectManager.Instance.OnReconnected += HandleGameServerReconnected;
                GameServerConnectManager.Instance.OnSkillLearnResultReceived += HandleSkillLearnResult;
                GameServerConnectManager.Instance.OnSkillGradeUpReceived += HandleSkillGradeUp;
            }

            // ItemDatabaseSO는 Addressables로 비동기 로드되므로, 씬 진입 직후 인벤토리를 처음 열면 로드가
            // 아직 안 끝나 아이템 아이콘/이름이 비어 보일 수 있다. 로드가 끝나는 즉시 한 번 더 갱신해
            // 이미 열려 있었던(또는 그 사이 열렸다 닫힌) 인벤토리도 뒤늦게 정상 표시되게 한다.
            if (ItemDatabaseManager.Instance != null)
            {
                ItemDatabaseManager.Instance.OnDatabaseLoaded += HandleItemDatabaseLoaded;
            }

            // 상자 보상 팝업은 개봉 연출이 "공개 시점"에 도달할 때까지 보류한다(GameSceneManager.Inventory.HandleLootReceived).
            Incheol.Controller.Interaction.TreasureChestInteractionController.OnLocalChestRevealed += HandleLocalChestRevealed;
        }

        private void OnDisable()
        {
            if (GameServerConnectManager.Instance != null)
            {
                GameServerConnectManager.Instance.OnChatReceived -= HandleChatReceived;
                GameServerConnectManager.Instance.OnDamageReceived -= HandleDamageReceived;
                GameServerConnectManager.Instance.OnMonsterAttacked -= HandleMonsterAttackReceived;
                GameServerConnectManager.Instance.OnMonsterAttackDodged -= HandleMonsterAttackDodged;
                GameServerConnectManager.Instance.OnMapChangeAcked -= HandleMapChangeAcked;
                GameServerConnectManager.Instance.OnMapChangeRejected -= HandleMapChangeRejected;
                GameServerConnectManager.Instance.OnExpGained -= HandleExpGained;
                GameServerConnectManager.Instance.OnLootReceived -= HandleLootReceived;
                GameServerConnectManager.Instance.OnPlayerHpChanged -= HandlePlayerHpChanged;
                GameServerConnectManager.Instance.OnPlayerRevived -= HandlePlayerRevived;
                GameServerConnectManager.Instance.OnPlayerMpChanged -= HandlePlayerMpChanged;
                GameServerConnectManager.Instance.OnPlayerDefenseChanged -= HandlePlayerDefenseChanged;
                GameServerConnectManager.Instance.OnUseItemResult -= HandleUseItemResult;
                GameServerConnectManager.Instance.OnPositionCorrected -= HandlePositionCorrected;
                GameServerConnectManager.Instance.OnServerError -= HandleGameServerError;
                GameServerConnectManager.Instance.OnKicked -= HandleSessionKicked;
                GameServerConnectManager.Instance.OnDisconnected -= HandleGameServerDisconnected;
                GameServerConnectManager.Instance.OnEntered -= HandleGameServerEntered;
                GameServerConnectManager.Instance.OnReconnecting -= HandleGameServerReconnecting;
                GameServerConnectManager.Instance.OnReconnected -= HandleGameServerReconnected;
                GameServerConnectManager.Instance.OnSkillLearnResultReceived -= HandleSkillLearnResult;
                GameServerConnectManager.Instance.OnSkillGradeUpReceived -= HandleSkillGradeUp;
            }

            if (ItemDatabaseManager.Instance != null)
            {
                ItemDatabaseManager.Instance.OnDatabaseLoaded -= HandleItemDatabaseLoaded;
            }

            Incheol.Controller.Interaction.TreasureChestInteractionController.OnLocalChestRevealed -= HandleLocalChestRevealed;
            pendingChestLootFallback?.Kill();
        }

        private void Update()
        {
            // 채팅 입력 중에 "i"를 치면 인벤토리가 열리고 닫히지 않도록 단축키를 읽지 않는다(InputBlocker).
            if (!InputBlocker.IsBlocked && Input.GetKeyDown(KeyCode.I))
            {
                ToggleInventory();
            }

            if (!InputBlocker.IsBlocked && Input.GetKeyDown(KeyCode.K))
            {
                ToggleSkillTree();
            }

            if (!InputBlocker.IsBlocked && Input.GetKeyDown(KeyCode.Q))
            {
                questPresenter?.ToggleJournal();
            }

            questPresenter?.Tick();

            if (monsterTargetView != null && monsterTargetView.HasTarget &&
                Time.time - lastMonsterTargetedTime > MonsterTargetLostTimeoutSeconds)
            {
                monsterTargetView.ClearTarget();
            }
        }

        private void OnDestroy()
        {
            InputBlocker.SetBlocked(this, false);

            shopPresenter?.Dispose();
            questPresenter?.Dispose();
            UnbindBossHud();
            loadingTracker.Hide();

            if (gameSceneView != null)
            {

                gameSceneView.LogoutButtonClicked -= HandleLogoutButtonClicked;
            }

            if (chatView != null)
            {
                chatView.MessageSubmitted -= HandleChatMessageSubmitted;
            }

            if (respawnPopupView != null)
            {
                respawnPopupView.ReviveSelected -= HandleReviveSelected;
                respawnPopupView.DungeonFailureConfirmed -= HandleDungeonFailureConfirmed;
            }

            if (localPlayerAttackController != null)
            {
                localPlayerAttackController.MonsterTargeted -= HandleMonsterTargeted;
            }

            if (inventoryView != null)
            {
                inventoryView.OnUseItemRequested -= HandleInventoryUseRequested;
                inventoryView.OnDropItemRequested -= HandleInventoryDropRequested;
                inventoryView.OnSortRequested -= HandleInventorySortRequested;

            }

            GameServerConnectManager.Instance?.Disconnect();
        }

        #endregion

        #region Method
        /// <summary>
        /// AddressableAssetModelSO에서 tags가 "GameScene"인 항목의 preloadAddressableKeys(예: UI_GameScene)를 로드하여
        /// 이 GameSceneManager(this.transform)의 자식으로 직접 생성한다.
        /// GameScene 전용 에셋은 씬이 언로드될 때 함께 파괴되어야 하므로, ObjectPoolManager(PersistAcrossScenes) 기반인
        /// GameManager.LoadAndInstantiateByTag와는 별도로 여기서 직접 로드/인스턴스화한다.
        /// </summary>
        private async Awaitable LoadAndInstantiateGameSceneAssetsRoutineAsync()
        {
            // async void는 예외가 호출자에게 전달되지 않아 로딩바가 남은 채 멈출 수 있다 - Awaitable로 받아 실패 시 로비로 복귀시킨다.
            try
            {
                await LoadAndInstantiateGameSceneAssetsAsync();
            }
            catch (System.Exception exception)
            {
                if (this == null)
                {
                    return;
                }

                AbortInitialLoad($"GameScene 리소스 로드 중 예외가 발생했습니다 : {exception}");
            }
        }

        private async Awaitable LoadAndInstantiateGameSceneAssetsAsync()
        {
            if (GameManager.Instance == null)
            {
                DebugLogManager.GenerateErrorMessage<GameSceneManager>("GameManager.Instance가 null입니다.");
                return;
            }

            List<AddressableAssetKey> keys = await GameManager.Instance.LoadAddressableKeysByTagAsync(gameSceneTag);

            if (this == null)
            {
                return;
            }

            if (keys == null)
            {
                AbortInitialLoad($"GameScene 리소스 목록({gameSceneTag})을 불러오지 못했습니다.");
                return;
            }

            if (AddressableAssetManager.Instance == null)
            {
                AbortInitialLoad("AddressableAssetManager.Instance가 null입니다.");
                return;
            }

            // 진행률 구간: SceneLoadManager가 HandoffProgress(70%)까지 채운 뒤 아래 단계들이 100%까지 이어 채운다.
            loadingTracker.Report("맵과 UI를 구성하는 중...", 0.72f, 0.80f);

            foreach (AddressableAssetKey key in keys)
            {
                if (key == AddressableAssetKey.None)
                {
                    continue;
                }

                string keyString = key.ToString();

                AddressableAssetManager.Instance.LoadPrefabAddress<GameObject>(keyString, prefab =>
                {
                    if (this == null)
                    {
                        return;
                    }

                    if (prefab == null)
                    {
                        DebugLogManager.GenerateErrorMessage<GameSceneManager>($"GameScene Addressable 로드 실패 Key : {keyString}");
                        return;
                    }

                    GameObject instance = AddressableAssetManager.Instance.InstantiatePrefab(prefab, transform);

                    // Floor001은 단순 프리로드 대상이 아니라 플레이어가 실제로 배치될 맵이므로,
                    // 생성 직후 맵 안의 RespawnPoint를 찾아 그 자리에 선택된 캐릭터를 스폰한다.
                    if (key == AddressableAssetKey.Floor001)
                    {
                        currentMapInstance = instance;
                        MapLayer.Assign(instance);
                        currentMapId = keyString;
                        SpawnPlayerAtRespawnPoint(instance);
                        npcSpawner.SpawnFor(instance);
                    }

                    if (key == AddressableAssetKey.UI_GameScene)
                    {
                        instance.TryGetComponent(out gameSceneView);
                        instance.TryGetComponent(out chatView);
                        instance.TryGetComponent(out monsterTargetView);
                        instance.TryGetComponent(out bossHudView);
                        BindBossHud();
                        instance.TryGetComponent(out dropItemPopupView);
                        instance.TryGetComponent(out respawnPopupView);
                        if (respawnPopupView != null)
                        {
                            respawnPopupView.ReviveSelected += HandleReviveSelected;
                            respawnPopupView.DungeonFailureConfirmed += HandleDungeonFailureConfirmed;
                        }

                        mapPresenter.AttachView(gameSceneView);

                        if (gameSceneView != null)
                        {
                            gameSceneView.LogoutButtonClicked += HandleLogoutButtonClicked;
                        }

                        if (chatView != null)
                        {
                            chatView.MessageSubmitted += HandleChatMessageSubmitted;
                        }

                        TryBindPlayerInfo();
                    }
                });
            }
        }

        /// <summary>
        /// 맵 인스턴스 하위에서 "RespawnPoint" 이름의 Transform을 탐색 후 그 위치에 플레이어 캐릭터 스폰
        /// </summary>
        private void SpawnPlayerAtRespawnPoint(GameObject _mapInstance)
        {
            if (_mapInstance == null)
            {
                return;
            }

            Transform respawnPoint = FindChildRecursive(_mapInstance.transform, "RespawnPoint");

            if (respawnPoint == null)
            {
                AbortInitialLoad("맵에서 RespawnPoint를 찾을 수 없습니다.");
                return;
            }

            playerSpawner.Spawn(respawnPoint, HandlePlayerSpawned);
        }

        /// <summary>
        /// 캐릭터 스폰 핸들러
        /// </summary>
        /// <param name="_playerInstance"></param>
        /// <param name="_attackController"></param>
        private void HandlePlayerSpawned(GameObject _playerInstance, PlayerAttackController _attackController)
        {
            localPlayerInstance = _playerInstance;
            localPlayerAttackController = _attackController;
            localPlayerAttackController.MonsterTargeted += HandleMonsterTargeted;

            ApplySelectedCharacterCustomization(_playerInstance);

            loadingTracker.Report("캐릭터 정보를 불러오는 중...", 0.82f, 0.88f);
        }

        private static Transform FindChildRecursive(Transform _root, string _name)
        {
            if (_root.name == _name)
            {
                return _root;
            }

            foreach (Transform child in _root)
            {
                Transform found = FindChildRecursive(child, _name);
                if (found != null)
                {
                    return found;
                }
            }

            return null;
        }


        /// <summary>
        /// SaveDataManager.SelectedCharacterId를 서버에서 다시 조회하여(헤어/눈/입 포함),
        /// 방금 생성한 플레이어 인스턴스의 CharacterCustomModel에 적용한다.
        /// </summary>
        private void ApplySelectedCharacterCustomization(GameObject _playerInstance)
        {
            if (SaveDataManager.Instance == null || !SaveDataManager.Instance.SelectedCharacterId.HasValue)
            {
                AbortInitialLoad("선택된 캐릭터가 없어 외형을 적용할 수 없습니다.");
                return;
            }

            if (!_playerInstance.TryGetComponent(out CharacterCustomModel customModel))
            {
                AbortInitialLoad("플레이어 프리팹에 CharacterCustomModel이 없습니다.");
                return;
            }

            SaveDataManager.Instance.FetchCharacterDetailAsync(SaveDataManager.Instance.SelectedCharacterId.Value, userSaveData =>
            {
                if (this == null || _playerInstance == null)
                {
                    return;
                }

                if (userSaveData == null)
                {
                    AbortInitialLoad("캐릭터 정보를 서버에서 불러오지 못했습니다.");
                    return;
                }

                // 이 콜백은 await 없이 던져진 Awaitable(SaveDataManager.FetchCharacterDetailAsync) 안에서 실행돼, 여기서 예외가 나면
                // 아무도 관찰하지 못해 로그도 없이 사라지고 GameServer 접속까지 이어지지 않는다(로딩바는 타임아웃까지 남는다).
                // 그래서 직접 잡아 예외 위치를 로그에 남기고 최초 로딩을 중단한다.
                try
                {
                    ApplyFetchedCharacter(_playerInstance, customModel, userSaveData);
                }
                catch (System.Exception exception)
                {
                    AbortInitialLoad($"캐릭터 정보를 적용하는 중 예외가 발생했습니다 : {exception.GetType().Name} - {exception.Message}\n{exception.StackTrace}");
                }
            });
        }

        /// <summary>
        /// 유저 캐릭터 정보 SaveData에 따라 능력치, 아이템, 골드 등 최신화 업데이트 처리 담당
        /// </summary>
        /// <param name="_playerInstance"></param>
        /// <param name="customModel"></param>
        /// <param name="userSaveData"></param>
        private void ApplyFetchedCharacter(GameObject _playerInstance, CharacterCustomModel customModel, UserSaveData userSaveData)
        {
            customModel.ApplyCustomization(userSaveData.hairIndex, userSaveData.eyeIndex, userSaveData.mouthIndex);

            if (_playerInstance.TryGetComponent(out PlayerCharacterModel playerModel))
            {
                // 닉네임/레벨/체력/공격력·방어력을 세이브 데이터로 초기화한다(경험치는 서버 미지원으로 0에서 시작).
                playerModel.ApplyUserSaveData(userSaveData);

                spawnedPlayerModel = playerModel;
                TryBindPlayerInfo();
            }

            // 이전 세션에서 처치 보상으로 쌓인 아이템(서버 CharacterItems) 복원
            localInventory.Replace(userSaveData.items);

            // 복원한 아이템 중 equipSlot이 설정된(이전 세션에 장착해뒀던) 것들을 캐릭터 시각에 반영하고,
            // 장비 스탯 보너스를 계산해둔다 - 이 직후 ConnectToGameServer가 만드는 GamePlayerInfo가
            // spawnedPlayerModel.AttackPower/Defense를 그대로 읽으므로, Enter 시점부터 이미 보너스가 실려 간다.
            ApplyEquippedVisuals();
            RecalculateEquipmentStats();

            // 캐릭터 생성(외형/스탯 적용)이 성공적으로 끝난 시점에 인벤토리 UI를 비활성 상태로 미리 만들어둔다.
            SpawnInventoryUI();

            ConnectToGameServer(_playerInstance, userSaveData);
        }

        /// <summary>
        /// 외형/닉네임이 확정된 시점(ApplySelectedCharacterCustomization 콜백)에 GameServer(TCP)에 접속해 자신의
        /// 캐릭터를 입장시키고(Game_EnterRequest), 다른 접속자의 입장/퇴장/이동을 처리할 RemotePlayerManager를 활성화한다.
        /// </summary>
        private void ConnectToGameServer(GameObject _playerInstance, UserSaveData _userSaveData)
        {
            if (GameServerConnectManager.Instance == null)
            {
                DebugLogManager.GenerateErrorMessage<GameSceneManager>("GameServerConnectManager.Instance가 null입니다.");
                return;
            }

            Vector3 position = _playerInstance.transform.position;
            var localInfo = new GamePlayerInfo
            {
                PlayerId = _userSaveData.characterId,
                Nickname = _userSaveData.nickname,
                MapId = currentMapId,
                HairIndex = _userSaveData.hairIndex,
                EyeIndex = _userSaveData.eyeIndex,
                MouthIndex = _userSaveData.mouthIndex,
                X = position.x,
                Y = position.y,
                Z = position.z,
                RotationY = _playerInstance.transform.eulerAngles.y,
                // ApplySelectedCharacterCustomization이 이미 ApplyUserSaveData를 호출해 spawnedPlayerModel의
                // 체력/공격력/방어력이 채워진 뒤라 여기서 바로 읽어 보낼 수 있다.
                MaxHp = spawnedPlayerModel != null ? spawnedPlayerModel.MaxHp : 0,
                CurrentHp = spawnedPlayerModel != null ? spawnedPlayerModel.CurrentHp : 0,
                MaxMp = spawnedPlayerModel != null ? spawnedPlayerModel.MaxMp : 0,
                CurrentMp = spawnedPlayerModel != null ? spawnedPlayerModel.CurrentMp : 0,
                AttackPower = spawnedPlayerModel != null ? spawnedPlayerModel.AttackPower : 0,
                Defense = spawnedPlayerModel != null ? spawnedPlayerModel.Defense : 0,
                Level = spawnedPlayerModel != null ? spawnedPlayerModel.Level : 1,
                Exp = spawnedPlayerModel != null ? spawnedPlayerModel.CurrentExp : 0
            };

            loadingTracker.Report("게임 서버에 접속하는 중...", 0.90f, 0.97f);

            GameServerConnectManager.Instance.ConnectAndEnter(localInfo);

            // 다른 접속자의 입장/퇴장/이동, 몬스터 스폰/피격/사망 이벤트 구독을 시작한다
            _ = RemotePlayerManager.Instance;
            _ = RemoteMonsterManager.Instance;
            _ = DamageTextManager.Instance;
            _ = RemoteChestManager.Instance;
            _ = RemoteGateManager.Instance;
        }

        /// <summary>
        /// UI_GameScene 인스턴스화 & 플레이어 스폰(둘 다 비동기)이 모두 끝난 시점에만
        /// UI_GameSceneView.BindPlayer를 호출하여 캐릭터 정보를 화면에 반영 처리
        /// </summary>
        private void TryBindPlayerInfo()
        {
            if (gameSceneView != null && spawnedPlayerModel != null)
            {
                gameSceneView.BindPlayer(spawnedPlayerModel);

                if (gameSceneView.SkillBarView != null && localPlayerInstance != null)
                {
                    gameSceneView.SkillBarView.Bind(spawnedPlayerModel, localPlayerInstance.GetComponent<PlayerSkillController>());
                }

                mapPresenter.SetupForPlayer(localPlayerInstance != null ? localPlayerInstance.transform : null);
            }
        }

        /// <summary>
        /// UI_Inventory를 Addressable로 로드 후 GameSceneManager(this.transform)의 자식 위치로 생성 처리
        /// </summary>
        private void SpawnInventoryUI()
        {
            if (AddressableAssetManager.Instance == null)
            {
                DebugLogManager.GenerateErrorMessage<GameSceneManager>("AddressableAssetManager.Instance가 null입니다.");
                return;
            }

            AddressableAssetManager.Instance.LoadPrefabAddress<GameObject>(AddressableAssetKey.UI_Inventory.ToString(), prefab =>
            {
                if (this == null)
                {
                    return;
                }

                if (prefab == null)
                {
                    DebugLogManager.GenerateErrorMessage<GameSceneManager>($"인벤토리 UI 로드 실패 Key : {AddressableAssetKey.UI_Inventory}");
                    return;
                }

                inventoryInstance = AddressableAssetManager.Instance.InstantiatePrefab(prefab, transform);

                // UI_Inventory 프리팹 루트가 비활성으로 저장돼 있으면 Instantiate만으로는 Awake가 실행되지 않아, UI_InventoryView의
                // 내부 구성(장비 패널/탭/슬롯)이 만들어지기 전에 아래 RefreshInventoryDisplay가 불려 NullReferenceException이 난다.
                // 그 예외가 GameServer 접속까지 막으므로, 프리팹의 활성 상태와 무관하게 한 번 켜서 Awake를 보장한 뒤 끈다.
                inventoryInstance.SetActive(true);
                inventoryInstance.SetActive(false);
                isInventoryActive = false;

                if (inventoryInstance.TryGetComponent(out inventoryView))
                {
                    inventoryView.OnUseItemRequested += HandleInventoryUseRequested;
                    inventoryView.OnDropItemRequested += HandleInventoryDropRequested;
                    inventoryView.OnSortRequested += HandleInventorySortRequested;

                }

                // UI_InventoryView.Awake()가 임시 플레이스홀더 골드값으로 초기화해두므로, 생성 직후 실제
                // 세이브 데이터 값으로 즉시 덮어쓴다(그 사이 처치 보상을 먼저 받는 레이스는 없다 - 인벤토리는
                // 캐릭터 커스터마이징이 끝난 뒤에야 생성되고, GameServer 접속/전투는 그다음에 시작된다).
                RefreshInventoryDisplay();
            });
        }
        #endregion
    }
}
