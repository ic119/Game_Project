using UnityEngine;

namespace Incheol.Utils
{
    /// <summary>
    /// 화면에 보이는 보스 위치를 지켜보고 돌진이 언제 끝났는지 알아낸다. 서버는 돌진이 끝난 시점을 따로 알리지 않고
    /// 벽에 막히면 일찍 멈추므로, 움직임이 멈추는 순간을 끝으로 본다.
    /// </summary>
    public class ChargeMotionTracker
    {
        // 이 속도(m/s)를 넘어야 돌진 중으로 본다. 돌진 직전 보간 때문에 생기는 느린 미끄러짐은 걸러진다.
        private const float MovingSpeed = 5f;
        private const float StopSeconds = 0.1f;

        // 벽 바로 앞에서 돌진해 한 번도 움직이지 못한 경우, 이 시간 뒤에 끝낸다.
        private const float NeverMovedSeconds = 0.4f;

        private readonly float maxSeconds;
        private Vector3 lastPosition;
        private float elapsed;
        private float stillSeconds;

        public ChargeMotionTracker(Vector3 startPosition, float maxSeconds)
        {
            lastPosition = startPosition;
            this.maxSeconds = maxSeconds;
        }

        public bool IsMoving { get; private set; }
        private bool hasMoved;

        /// <summary>이번 프레임의 위치를 넣는다. 돌진이 끝났으면 true.</summary>
        public bool Tick(Vector3 position, float deltaTime)
        {
            if (deltaTime <= 0f)
            {
                return false;
            }

            elapsed += deltaTime;

            // 지면 맞춤으로 바뀌는 높이는 이동으로 치지 않는다.
            Vector3 step = position - lastPosition;
            step.y = 0f;
            lastPosition = position;

            IsMoving = step.magnitude / deltaTime >= MovingSpeed;
            if (IsMoving)
            {
                hasMoved = true;
                stillSeconds = 0f;
            }
            else
            {
                stillSeconds += deltaTime;
            }

            return elapsed >= maxSeconds
                || (hasMoved && stillSeconds >= StopSeconds)
                || (!hasMoved && elapsed >= NeverMovedSeconds);
        }
    }
}
