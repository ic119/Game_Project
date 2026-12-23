using UnityEngine;

namespace Incheol.Controller
{
    /// <summary>
    /// 원격 캐릭터/몬스터가 함께 쓰는 이동 반영. 보간된 위치를 적용하고, 그 이동 속도로 이동/정지 애니메이션을 정한다.
    /// </summary>
    public class RemoteLocomotion
    {
        private static readonly int IsIdleHash = Animator.StringToHash("IsIdle");
        private static readonly int IsMoveHash = Animator.StringToHash("IsMove");

        private float lastMovingTime = float.NegativeInfinity;

        /// <summary>
        /// 매 프레임 호출한다. 속도(m/s)가 moveSpeedThreshold를 넘으면 이동으로 보고, 멈춘 뒤 idleDelay초가 지나야 정지로 바꾼다 -
        /// 스냅샷 사이 짧은 정지로 애니메이션이 깜빡이지 않게 한다.
        /// </summary>
        public void Apply(Transform target, Animator animator, Vector3 position, float rotationY, float moveSpeedThreshold, float idleDelay)
        {
            float speed = Time.deltaTime > 0f ? Vector3.Distance(target.position, position) / Time.deltaTime : 0f;
            if (speed > moveSpeedThreshold)
            {
                lastMovingTime = Time.time;
            }

            target.SetPositionAndRotation(position, Quaternion.Euler(0f, rotationY, 0f));

            if (animator != null)
            {
                bool isMoving = Time.time - lastMovingTime < idleDelay;
                animator.SetBool(IsMoveHash, isMoving);
                animator.SetBool(IsIdleHash, !isMoving);
            }
        }
    }
}
