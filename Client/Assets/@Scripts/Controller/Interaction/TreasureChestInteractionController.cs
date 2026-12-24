using System;
using DG.Tweening;
using Incheol.Models.Define;
using Incheol.Modules;
using Incheol.Modules.Networking;
using Incheol.Utils;
using Incheol.View.UI;
using UnityEngine;

namespace Incheol.Controller.Interaction
{
    /// <summary>
    /// 보물상자 뚜껑 개폐 전용 컨트롤러. 근접 감지/키 입력은 UI_InteractionPrompt가 담당하고, 이 컨트롤러는
    /// 그 결과(OnInteract)를 받아 서버에 개봉을 요청한다 - 실제 골드/아이템 지급과 선착순 판정은 서버 권위다
    /// (GameRoom.TryOpenChest). 뚜껑 애니메이션은 요청 즉시가 아니라 서버가 확인해준(Game_ChestOpenBroadcast)
    /// 뒤에만 재생한다 - PlayerAttackController가 원격 공격 모션을 서버 브로드캐스트로만 재생하는 것과 같은 패턴이다.
    ///
    /// 개봉 연출: 상자가 떨리며(기대감) 등급 색 빛이 차오르고 → 뚜껑이 열리는 순간 등급 색으로 물든 폭발 이펙트 + 빛 플래시 →
    /// revealDelay 뒤 내가 연 상자라면 OnLocalChestRevealed를 알린다. GameSceneManager는 서버가 미리 보내 둔 상자 보상
    /// (Game_LootBroadcast, MonsterId=0)을 이 신호까지 보류했다가 팝업으로 보여준다 - 즉 "이펙트가 먼저, 획득 내용은 그 뒤"다.
    /// </summary>
    [RequireComponent(typeof(UI_InteractionPrompt))]
    public class TreasureChestInteractionController : MonoBehaviour
    {
        /// <summary>
        /// 내가 개봉을 요청한 상자의 연출이 "획득 내용을 보여줄 시점"에 도달했다. 인자는 상자 등급.
        /// </summary>
        public static event Action<ChestLootTableKey> OnLocalChestRevealed;

        /// <summary>
        /// 상자 연출에 쓰는 이펙트 하나와 생성 위치(상자 기준 로컬 오프셋).
        /// </summary>
        [Serializable]
        public struct ChestEffectEntry
        {
            public GameObject prefab;
            public Vector3 offset;
        }

        // 내가 방금 연 상자의 보상 중 최고 아이템 등급. 서버는 보상(Game_LootBroadcast)을 열림 브로드캐스트보다 먼저 보내므로
        // GameSceneManager가 보상을 받는 즉시 여기에 적어 두면, 이어서 오는 열림 브로드캐스트의 연출이 이 값을 읽어 전설 연출로
        // 격상한다. 보상 패킷에 ChestId가 없어 "다음에 열리는, 내가 요청한 상자"가 소비하는 방식이다.
        private static ItemGrade? pendingLocalLootGrade;

        public static void SetPendingLocalLootGrade(ItemGrade grade) => pendingLocalLootGrade = grade;

        public static void ClearPendingLocalLootGrade() => pendingLocalLootGrade = null;

        [Tooltip("MapData/{mapId}.json의 chests[].id와 정확히 일치해야 하는 고유 식별자. " +
            "Tools/Map/Export Map Data From Selected Prefab이 이 값을 그대로 내보낸다.")]
        [SerializeField] private string chestId;

        [Tooltip("Drops/DropTables.json에서 이 상자가 쓸 항목의 키(몬스터 타입과 같은 딕셔너리를 공유한다). " +
            "드롭은 서버가 굴리지만, 개봉 연출 색상(등급)도 이 값으로 정한다. 런타임 생성 상자는 서버가 알려준 키로 덮어쓴다.")]
        // 에디터의 MapDataExporter가 SerializedObject로 이 값을 읽어 서버 맵 데이터에 내보내므로 이름을 바꾸지 말 것.
        [SerializeField] private string lootTableKey = "TreasureChestBasic";

        [Tooltip("회전시킬 뚜껑 Transform")]
        [SerializeField] private Transform chestLid;

        [Tooltip("뚜껑이 열릴 때 현재 로컬 회전 X값에 더해지는 각도(도). 음수/양수로 방향을 뒤집을 수 있다.")]
        [SerializeField] private float openAngle = -130f;

        [Tooltip("뚜껑이 열리는 데 걸리는 시간(초)")]
        [SerializeField, Min(0.05f)] private float openDuration = 0.6f;

        [Tooltip("회전 트윈 이징")]
        [SerializeField] private Ease openEase = Ease.OutBack;

        [Header("개봉 연출 (등급 색상)")]
        [Tooltip("뚜껑이 열리는 순간 터지는 이펙트. 모든 ParticleSystem의 Start Color가 상자 등급 색으로 바뀐다.")]
        [SerializeField] private GameObject openBurstEffectPrefab;

        [Tooltip("이펙트/빛이 생기는 위치(상자 기준 로컬 오프셋)")]
        [SerializeField] private Vector3 effectOffset = new Vector3(0f, 0.6f, 0f);

        [Tooltip("이펙트 오브젝트가 남아 있는 시간(초)")]
        [SerializeField, Min(0.1f)] private float effectLifetime = 3f;

        [Tooltip("뚜껑이 열리기 전 상자가 떨리는 시간(초). 이 동안 등급 색 빛이 서서히 차오른다.")]
        [SerializeField, Min(0f)] private float anticipationDuration = 0.4f;

        [Tooltip("떨림 세기(도)")]
        [SerializeField, Min(0f)] private float shakeStrength = 6f;

        [Tooltip("등급 빛(Point Light)의 최대 밝기. 등급이 높을수록 배율이 붙는다.")]
        [SerializeField, Min(0f)] private float lightPeakIntensity = 6f;

        [Tooltip("등급 빛의 범위(m)")]
        [SerializeField, Min(0.1f)] private float lightRange = 4f;

        [Tooltip("뚜껑이 열리기 시작한 뒤 획득 내용(팝업)을 보여주기까지의 시간(초)")]
        [SerializeField, Min(0f)] private float revealDelay = 0.9f;

        [Header("전설 연출 (내가 연 상자에서 전설 아이템이 나왔을 때만)")]
        [Tooltip("떨리는 동안(기대감 구간) 깔리는 이펙트. 뚜껑이 열리는 순간 방출을 멈춘다.")]
        [SerializeField] private ChestEffectEntry[] legendaryChargeEffects;

        [Tooltip("뚜껑이 열리는 순간 기본 폭발 이펙트와 함께 터지는 이펙트. 반복 이펙트는 legendaryLingerDuration 뒤 방출을 멈춘다.")]
        [SerializeField] private ChestEffectEntry[] legendaryBurstEffects;

        [Tooltip("전설 이펙트의 Start Color를 전설 등급 색(금색)으로 바꿀지 여부. 끄면 이펙트 원본 색을 쓴다.")]
        [SerializeField] private bool tintLegendaryEffects = true;

        [Tooltip("전설일 때 떨림(기대감) 시간(초). 일반 연출보다 길게 뜸을 들인다.")]
        [SerializeField, Min(0f)] private float legendaryAnticipationDuration = 1.2f;

        [Tooltip("전설일 때 떨림/빛/기본 폭발 이펙트 크기 배율")]
        [SerializeField, Min(1f)] private float legendaryIntensityScale = 2.2f;

        [Tooltip("전설일 때 revealDelay에 더해지는 시간(초) - 이펙트를 더 오래 보여준 뒤 획득 내용을 공개한다.")]
        [SerializeField, Min(0f)] private float legendaryExtraRevealDelay = 0.6f;

        [Tooltip("전설 폭발 이펙트 중 반복 재생되는 것(반짝임 등)이 남아 있는 시간(초)")]
        [SerializeField, Min(0f)] private float legendaryLingerDuration = 2.5f;

        [Header("사라지는 연출 (리스폰으로 제거될 때)")]
        [Tooltip("상자가 땅으로 가라앉으며 작아지는 데 걸리는 시간(초)")]
        [SerializeField, Min(0.05f)] private float despawnDuration = 0.6f;

        [Tooltip("사라지는 동안 아래로 가라앉는 거리(m)")]
        [SerializeField, Min(0f)] private float despawnSinkDistance = 0.4f;

        [Tooltip("크기가 줄어드는 트윈 이징(InBack은 살짝 부풀었다가 줄어든다)")]
        [SerializeField] private Ease despawnEase = Ease.InBack;

        private UI_InteractionPrompt interactionPrompt;
        private bool isOpen;
        private bool requestedByLocalPlayer;
        private Sequence openSequence;
        private Light gradeLight;

        public string ChestId => chestId;
        public ChestLootTableKey Grade => ChestGradeUtils.ParseKey(lootTableKey);

        private void Awake()
        {
            interactionPrompt = GetComponent<UI_InteractionPrompt>();
        }

        /// <summary>
        /// 런타임에 생성한 상자(RemoteChestManager - 서버가 후보에서 뽑아 알려준 상자)에 서버가 정한 id(와 등급)를 주입한다.
        /// 씬에 미리 배치한 상자는 인스펙터의 chestId/lootTableKey를 그대로 쓰므로 호출하지 않는다.
        /// </summary>
        public void Initialize(string id, string serverLootTableKey = null)
        {
            chestId = id;
            if (!string.IsNullOrEmpty(serverLootTableKey))
            {
                lootTableKey = serverLootTableKey;
            }
        }

        /// <summary>
        /// 이 상자가 이미 열려 있다는 사실을 뒤늦게 반영한다. 서버의 열림 알림(OnChestOpened)이 상자 생성보다 먼저 도착해
        /// 이 컨트롤러가 구독하기 전에 지나간 경우 RemoteChestManager가 생성 직후 호출한다. 따라잡기이므로 연출은 없다.
        /// </summary>
        public void ApplyOpenedState()
        {
            OpenLid(false);
        }

        /// <summary>
        /// 리스폰으로 이 상자가 제거될 때의 연출: 상호작용을 즉시 끄고, 땅으로 가라앉으며 작아진 뒤 onComplete를 부른다
        /// (호출측이 그때 오브젝트를 파괴한다). 트윈은 이 GameObject에 링크되어 있어서, 연출 도중 맵 전환 등으로
        /// 오브젝트가 먼저 파괴되어도 안전하게 정리된다(그 경우 onComplete는 불리지 않는다).
        /// </summary>
        public void PlayDespawn(System.Action onComplete)
        {
            interactionPrompt.Hide();
            interactionPrompt.enabled = false; // 사라지는 도중 근접/키 입력으로 다시 개봉을 요청하지 않게 한다.

            // 상호작용 트리거와 몸체 콜라이더(BodyCollider)를 모두 끈다. 가라앉는 상자에 캐릭터가 걸리지 않게 한다.
            foreach (Collider chestCollider in GetComponentsInChildren<Collider>())
            {
                chestCollider.enabled = false;
            }

            // 개봉 연출이 아직 진행 중이었다면 멈춘다(내가 연 상자라면 보류된 보상 팝업은 GameSceneManager의 안전 타이머가 띄운다).
            openSequence?.Kill();
            if (chestLid != null)
            {
                chestLid.DOKill(); // 뚜껑이 아직 열리는 중이었다면 멈춘다.
            }

            if (gradeLight != null)
            {
                gradeLight.DOKill();
                gradeLight.enabled = false;
            }

            transform.DOKill();
            Sequence sequence = DOTween.Sequence().SetLink(gameObject);
            sequence.Join(transform.DOScale(Vector3.zero, despawnDuration).SetEase(despawnEase));
            sequence.Join(transform.DOMoveY(transform.position.y - despawnSinkDistance, despawnDuration).SetEase(Ease.InQuad));
            sequence.OnComplete(() => onComplete?.Invoke());
        }

        private void OnEnable()
        {
            interactionPrompt.OnInteract += HandleInteract;

            if (GameServerConnectManager.Instance != null)
            {
                GameServerConnectManager.Instance.OnChestOpened += HandleChestOpenedBroadcast;
            }
        }

        private void OnDisable()
        {
            interactionPrompt.OnInteract -= HandleInteract;

            if (GameServerConnectManager.Instance != null)
            {
                GameServerConnectManager.Instance.OnChestOpened -= HandleChestOpenedBroadcast;
            }
        }

        // 근접 + 키 입력(UI_InteractionPrompt.OnInteract)이 확인되면 서버에 개봉을 요청만 한다. 여기서 뚜껑을
        // 바로 열지 않는다 - 서버가 사거리/선착순을 검증한 뒤 Game_ChestOpenBroadcast로 확인해줘야 실제로 연다.
        private void HandleInteract()
        {
            if (isOpen || string.IsNullOrEmpty(chestId))
            {
                return;
            }

            // 열림 브로드캐스트가 왔을 때 "내가 요청한 상자"인지 알아야 보상 공개 신호를 보낼 수 있다.
            // 다른 사람이 먼저 열어 버린 경우에도 신호는 가지만, 그때는 보류된 보상이 없으므로 GameSceneManager가 무시한다.
            requestedByLocalPlayer = true;
            GameServerConnectManager.Instance?.SendChestOpenRequest(chestId);
        }

        // 본인이 방금 요청한 경우, 다른 플레이어가 먼저 연 경우, 방에 새로 입장해 이미 열린 상자를 따라잡는
        // 경우를 전부 이 한 경로로 처리한다 - 어느 쪽이든 결과는 "이 상자는 이제 열려 있다"로 동일하다.
        // 등급 연출은 누가 열었든 주변 모두에게 보이고, 획득 내용 공개 신호만 내가 요청한 상자일 때 보낸다.
        private void HandleChestOpenedBroadcast(GameChestOpenBroadcastPacket packet)
        {
            if (packet.ChestId != chestId)
            {
                return;
            }

            OpenLid(true);
        }

        private void OpenLid(bool playEffect)
        {
            if (isOpen || chestLid == null)
            {
                return;
            }

            isOpen = true;
            interactionPrompt.Hide();
            interactionPrompt.enabled = false; // 다시 근접해도 프롬프트가 뜨거나 재요청이 나가지 않게 트리거 자체를 끈다.

            if (!playEffect)
            {
                // RotateMode.LocalAxisAdd: 현재 로컬 회전에 openAngle만큼 X축으로 더한다(절대값을 새로 지정하지 않는다).
                chestLid.DOLocalRotate(new Vector3(openAngle, 0f, 0f), openDuration, RotateMode.LocalAxisAdd)
                    .SetEase(openEase);
                return;
            }

            PlayOpenSequence();
        }

        private void PlayOpenSequence()
        {
            ChestLootTableKey grade = Grade;
            bool notifyReveal = requestedByLocalPlayer;

            // 전설 아이템은 개봉한 본인만 안다(보상은 본인에게만 온다) - 그래서 전설 연출도 본인 화면에서만 나온다.
            bool isLegendary = notifyReveal && pendingLocalLootGrade == ItemGrade.Legendary;
            if (notifyReveal)
            {
                pendingLocalLootGrade = null;
            }

            Color color = isLegendary ? ItemGrade.Legendary.GetGradeColor() : grade.GetChestColor();
            float gradeScale = isLegendary ? legendaryIntensityScale : GetGradeIntensityScale(grade);
            float anticipation = isLegendary ? legendaryAnticipationDuration : anticipationDuration;
            float reveal = revealDelay + (isLegendary ? legendaryExtraRevealDelay : 0f);
            float peak = lightPeakIntensity * gradeScale;
            Color? legendaryTint = tintLegendaryEffects ? color : (Color?)null;

            Light light = EnsureGradeLight(color);

            openSequence = DOTween.Sequence().SetLink(gameObject);

            // 1) 기대감: 상자가 좌우로 떨리고 등급 색 빛이 서서히 차오른다. 등급이 높을수록 더 세게 떨린다.
            //    전설이면 마법진/충전 이펙트가 깔리고 더 길게 뜸을 들인다.
            GameObject[] chargeEffects = isLegendary ? SpawnEffects(legendaryChargeEffects, legendaryTint) : null;
            if (anticipation > 0f)
            {
                openSequence.Append(transform.DOShakeRotation(anticipation, new Vector3(0f, 0f, shakeStrength * gradeScale),
                    Mathf.Max(10, Mathf.RoundToInt(anticipation * 50f)), 0f, false));
                openSequence.Join(light.DOIntensity(peak * 0.35f, anticipation).SetEase(Ease.InQuad));
            }

            // 2) 개봉: 뚜껑이 열리는 순간 등급 색 폭발 이펙트 + 빛 플래시 + 상자가 통통 튄다.
            openSequence.AppendCallback(() =>
            {
                SpawnBurstEffect(color, gradeScale);
                if (isLegendary)
                {
                    StopEmittingAll(chargeEffects);
                    GameObject[] burstEffects = SpawnEffects(legendaryBurstEffects, legendaryTint);
                    DOVirtual.DelayedCall(legendaryLingerDuration, () => StopEmittingAll(burstEffects));
                }
            });
            float openTime = openSequence.Duration();
            openSequence.Append(chestLid.DOLocalRotate(new Vector3(openAngle, 0f, 0f), openDuration, RotateMode.LocalAxisAdd)
                .SetEase(openEase));
            openSequence.Insert(openTime, transform.DOPunchScale(Vector3.one * 0.15f * gradeScale, 0.45f, 6, 0.6f));
            openSequence.Insert(openTime, light.DOIntensity(peak, 0.08f));
            openSequence.Insert(openTime + 0.08f, light.DOIntensity(peak * 0.25f, 0.6f).SetEase(Ease.OutQuad));

            // 3) 공개: 이펙트를 충분히 본 뒤 획득 내용을 보여준다(내가 연 상자일 때만).
            if (notifyReveal)
            {
                openSequence.InsertCallback(openTime + reveal, () => OnLocalChestRevealed?.Invoke(grade));
            }

            // 4) 잔광: 열린 상자에 은은하게 남았다가 꺼진다(전설은 반짝임이 끝날 때까지 더 오래 남는다).
            if (isLegendary)
            {
                openSequence.AppendInterval(Mathf.Max(0f, legendaryLingerDuration - openSequence.Duration() + openTime));
            }

            openSequence.Append(light.DOIntensity(0f, 1.2f).SetEase(Ease.InQuad));
            openSequence.OnComplete(() => light.enabled = false);

            requestedByLocalPlayer = false;
        }

        private Light EnsureGradeLight(Color color)
        {
            if (gradeLight == null)
            {
                var lightObject = new GameObject("ChestGradeLight");
                lightObject.transform.SetParent(transform, false);
                lightObject.transform.localPosition = effectOffset;
                gradeLight = lightObject.AddComponent<Light>();
                gradeLight.type = LightType.Point;
                gradeLight.shadows = LightShadows.None;
            }

            gradeLight.color = color;
            gradeLight.range = lightRange;
            gradeLight.intensity = 0f;
            gradeLight.enabled = true;
            return gradeLight;
        }

        private void SpawnBurstEffect(Color color, float gradeScale)
        {
            if (openBurstEffectPrefab == null)
            {
                return;
            }

            GameObject effect = Instantiate(openBurstEffectPrefab, transform.TransformPoint(effectOffset), openBurstEffectPrefab.transform.rotation);
            effect.transform.localScale *= gradeScale;
            TintParticles(effect, color);
            Destroy(effect, effectLifetime);
        }

        // 상자 기준 오프셋에 이펙트들을 만든다. 반복 이펙트도 있으므로 StopEmittingAll로 멈추고, 수명이 지나면 지운다.
        private GameObject[] SpawnEffects(ChestEffectEntry[] entries, Color? tint)
        {
            if (entries == null || entries.Length == 0)
            {
                return Array.Empty<GameObject>();
            }

            var spawned = new GameObject[entries.Length];
            for (int i = 0; i < entries.Length; i++)
            {
                if (entries[i].prefab == null)
                {
                    continue;
                }

                // 프리팹 루트의 회전(예: 바닥에 눕힌 마법진)을 그대로 쓴다 - 월드 기준이라 상자가 떨리며 기울어도 영향받지 않는다.
                GameObject effect = Instantiate(entries[i].prefab, transform.TransformPoint(entries[i].offset), entries[i].prefab.transform.rotation);
                if (tint.HasValue)
                {
                    TintParticles(effect, tint.Value);
                }

                // 전설 연출 전체(기대감 + 잔광)보다 넉넉히 남겨 두되, 방출이 멈춘 뒤 남은 파티클이 자연스럽게 사라질 시간을 준다.
                Destroy(effect, legendaryAnticipationDuration + legendaryLingerDuration + effectLifetime);
                spawned[i] = effect;
            }

            return spawned;
        }

        private static void StopEmittingAll(GameObject[] effects)
        {
            if (effects == null)
            {
                return;
            }

            foreach (GameObject effect in effects)
            {
                if (effect == null)
                {
                    continue;
                }

                foreach (ParticleSystem particle in effect.GetComponentsInChildren<ParticleSystem>())
                {
                    particle.Stop(false, ParticleSystemStopBehavior.StopEmitting);
                }
            }
        }

        // 이펙트 원본 색 대신 등급 색을 쓰되, 원본의 알파(투명도 연출)는 유지한다.
        private static void TintParticles(GameObject effect, Color color)
        {
            foreach (ParticleSystem particle in effect.GetComponentsInChildren<ParticleSystem>(true))
            {
                ParticleSystem.MainModule main = particle.main;
                ParticleSystem.MinMaxGradient start = main.startColor;
                switch (start.mode)
                {
                    case ParticleSystemGradientMode.TwoColors:
                        main.startColor = new ParticleSystem.MinMaxGradient(WithAlpha(color, start.colorMin.a), WithAlpha(color, start.colorMax.a));
                        break;
                    case ParticleSystemGradientMode.Color:
                        main.startColor = WithAlpha(color, start.color.a);
                        break;
                    default:
                        main.startColor = color;
                        break;
                }
            }
        }

        private static Color WithAlpha(Color color, float alpha) => new Color(color.r, color.g, color.b, alpha);

        // 등급이 높을수록 떨림/빛/이펙트 크기가 커진다.
        private static float GetGradeIntensityScale(ChestLootTableKey grade)
        {
            switch (grade)
            {
                case ChestLootTableKey.TreasureChestHidden:
                    return 1.3f;
                case ChestLootTableKey.TreasureChestRare:
                    return 1.7f;
                default:
                    return 1f;
            }
        }
    }
}
