using UnityEngine;

namespace Incheol.Utils
{
    /// <summary>
    /// 지면 높이 탐색 공용 함수. 서버는 지형 정보가 없어 좌표의 높이(Y)가 실제 지면과 다르므로, 보이는 위치는 클라이언트가 지면에 맞춘다.
    /// </summary>
    public static class GroundUtils
    {
        // 지면 탐색용 레이캐스트 결과 버퍼(매번 할당하지 않도록 재사용, 메인 스레드 전용).
        private static readonly RaycastHit[] Hits = new RaycastHit[8];

        /// <summary>
        /// position의 높이(Y)를 발밑 지면 높이로 바꿔 반환한다. position보다 probeHeight만큼 위에서 아래로 probeDistance 길이의 레이를 쏘고,
        /// 지면이 없으면 position을 그대로 돌려준다. 지면은 Rigidbody가 없는 고정 콜라이더로 본다 - 같은 레이에 걸린
        /// 플레이어/몬스터(Rigidbody 보유)와 self(및 그 자식)는 건너뛴다.
        /// </summary>
        public static Vector3 SnapToGround(Vector3 position, float probeHeight, float probeDistance, Transform self)
        {
            Vector3 origin = position + Vector3.up * probeHeight;
            int hitCount = Physics.RaycastNonAlloc(origin, Vector3.down, Hits, probeDistance, Physics.DefaultRaycastLayers, QueryTriggerInteraction.Ignore);

            float nearestDistance = float.PositiveInfinity;
            for (int i = 0; i < hitCount; i++)
            {
                RaycastHit hit = Hits[i];
                if (hit.rigidbody != null || hit.transform.IsChildOf(self))
                {
                    continue;
                }

                if (hit.distance < nearestDistance)
                {
                    nearestDistance = hit.distance;
                    position.y = hit.point.y;
                }
            }

            return position;
        }
    }
}
