using Hovl;
using UnityEngine;

namespace Incheol.Modules
{
    /// <summary>
    /// 기본 공격 중 장착 무기의 칼날 궤적(HS_SwordMeshTrail)을 정해진 구간 동안만 켠다. 로컬/원격 플레이어가 함께 쓴다.
    /// 공격 클립에 애니메이션 이벤트가 없어서 공격 시작 후 경과 시간으로 구간을 정한다. 경과 시간에 animator.speed를 곱하므로
    /// 히트스톱으로 동작이 멈추면 구간도 함께 멈춘다.
    /// 궤적 컴포넌트는 무기 메시 오브젝트에 붙어 있다(BasicCharacter 프리팹의 한손검/양손검).
    /// </summary>
    [DisallowMultipleComponent]
    public class WeaponTrailPlayer : MonoBehaviour
    {
        [Header("궤적 구간 (공격 시작 기준 초: x 시작, y 끝)")]
        [SerializeField] private Vector2 oneHandedWindow = new Vector2(0f, 6f / 30f);
        [SerializeField] private Vector2 twoHandedWindow = new Vector2(4f / 30f, 7f / 30f);

        private static readonly int ComboIndexHash = Animator.StringToHash("ComboIndex");

        private Animator animator;
        private EquipmentController equipmentController;
        private PlayerCharacterModel playerCharacterModel;

        // 이번 타수에서 궤적을 그릴 무기. 재생 중이 아니면 null.
        private HS_SwordMeshTrail trail;
        private Vector2 window;
        private float elapsed;

        private void Awake()
        {
            animator = GetComponent<Animator>();
            equipmentController = GetComponent<EquipmentController>();
            playerCharacterModel = GetComponent<PlayerCharacterModel>();
        }

        private void OnDisable()
        {
            Stop();
        }

        /// <summary>
        /// 기본 공격 한 타수의 궤적을 예약한다. 이 무기로 궤적을 그릴 수 있으면 true - false면 호출측이 기존 스윙 이펙트를 재생한다.
        /// </summary>
        public bool TryPlay(WeaponType weaponType)
        {
            // 콤보 2타가 1타 구간 중에 들어오면 1타 궤적을 먼저 끝낸다. StartTrail은 이미 그리는 중이면 아무것도 하지 않는다.
            Stop();

            if (animator == null || equipmentController == null || !TryGetWindow(weaponType, out window))
            {
                return false;
            }

            GameObject weapon = equipmentController.GetActiveVisual(EquipmentSlotType.Weapon);
            if (weapon == null || !weapon.TryGetComponent(out trail))
            {
                return false;
            }

            elapsed = 0f;
            return true;
        }

        // 애니메이터가 이번 프레임의 자세를 만든 뒤에 시작해야 궤적의 첫 지점이 이전 자세에 찍히지 않는다.
        private void LateUpdate()
        {
            if (trail == null)
            {
                return;
            }

            // 콤보 종료/스킬 끼어들기(ComboIndex 0), 사망, 무기 교체면 구간이 남아 있어도 끝낸다.
            bool interrupted = !trail.isActiveAndEnabled
                || animator.GetInteger(ComboIndexHash) == 0
                || (playerCharacterModel != null && playerCharacterModel.IsDead);

            if (interrupted || elapsed >= window.y)
            {
                Stop();
                return;
            }

            if (elapsed >= window.x)
            {
                trail.StartTrail();
            }

            elapsed += Time.deltaTime * animator.speed;
        }

        private void Stop()
        {
            if (trail != null)
            {
                trail.StopTrail();
                trail = null;
            }
        }

        private bool TryGetWindow(WeaponType weaponType, out Vector2 result)
        {
            switch (weaponType)
            {
                case WeaponType.OneHanded:
                    result = oneHandedWindow;
                    return true;

                case WeaponType.TwoHanded:
                    result = twoHandedWindow;
                    return true;

                default:
                    result = default;
                    return false;
            }
        }
    }
}
