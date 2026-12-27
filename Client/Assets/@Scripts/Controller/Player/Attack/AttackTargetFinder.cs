using Incheol.Models.Define;
using Incheol.Modules;
using UnityEngine;

namespace Incheol.Controller
{
    /// <summary>
    /// 공격 대상 하나. 종류(몬스터/플레이어)에 따라 서버에 보낼 OpCode가 다르므로 id와 함께 종류도 담는다.
    /// Monster는 kind가 Monster일 때만 채워진다(UI 대상 표시용).
    /// </summary>
    public readonly struct AttackTarget
    {
        public readonly AttackTargetKind Kind;
        public readonly long Id;
        public readonly Transform Transform;
        public readonly RemoteMonsterController Monster;

        public AttackTarget(AttackTargetKind kind, long id, Transform transform, RemoteMonsterController monster)
        {
            Kind = kind;
            Id = id;
            Transform = transform;
            Monster = monster;
        }

        public bool IsNone => Kind == AttackTargetKind.None;
    }

    /// <summary>
    /// PlayerAttackController가 쓰는 대상 탐색. 근접 판정 구체 안의 가장 가까운 대상, 완드의 정면 부채꼴 대상, 공격 방향 보조 대상을
    /// 찾는다. 상태는 방향 보조가 고른 대상(콤보 도중 유지용)뿐이며, 입력/콤보/네트워크 전송은 알지 못한다.
    /// 몬스터는 물리 탐색이 아니라 RemoteMonsterManager의 목록에서 직접 찾는다 - 던전처럼 벽/바닥/가구 콜라이더가 많은 곳에서는
    /// 고정 크기 탐색 버퍼가 지형으로 가득 차 몬스터가 빠지기 때문이다. 원격 플레이어만 물리 탐색을 쓴다.
    /// </summary>
    public class AttackTargetFinder
    {
        // 방향 보조가 직전 대상을 놓지 않는 거리 배율(거리 제곱 기준 1.25^2). 조금 멀어져도 한동안은 유지한다.
        private const float AimAssistKeepRangeSqrMultiplier = 1.5625f;

        private static readonly Collider[] playerBuffer = new Collider[256];

        private readonly Transform owner;
        private RemoteMonsterController aimAssistTarget;

        public AttackTargetFinder(Transform owner)
        {
            this.owner = owner;
        }

        /// <summary>
        /// 근접 판정: origin 중심 radius 구체에 닿는 원격 플레이어/몬스터 중 owner에 가장 가까운 대상 하나.
        /// </summary>
        public AttackTarget FindNearestInSphere(Vector3 origin, float radius)
        {
            return FindNearest(origin, radius, 180f);
        }

        /// <summary>
        /// 완드가 노릴 대상: range 안의 살아 있는 몬스터/원격 플레이어 중, 정면에서 halfAngle 이내인 가장 가까운 하나. 없으면 None.
        /// </summary>
        public AttackTarget FindInCone(float range, float halfAngle)
        {
            return FindNearest(owner.position, range, halfAngle);
        }

        /// <summary>
        /// 공격 방향 보조 대상(몬스터 전용 - 다른 플레이어 쪽으로 의도치 않게 돌지 않게 한다). 이어지는 타수는 직전 대상을
        /// (아직 가깝고 살아 있으면) 그대로 유지해 두 타 사이에 대상이 흔들리지 않게 한다.
        /// </summary>
        public RemoteMonsterController ResolveAimAssistTarget(float range)
        {
            if (aimAssistTarget != null && !aimAssistTarget.IsDead
                && aimAssistTarget.SqrDistanceFrom(owner.position) <= range * range * AimAssistKeepRangeSqrMultiplier)
            {
                return aimAssistTarget;
            }

            aimAssistTarget = null;

            if (RemoteMonsterManager.Instance == null)
            {
                return null;
            }

            float bestDistanceSqr = float.MaxValue;
            foreach (RemoteMonsterController monster in RemoteMonsterManager.Instance.Monsters)
            {
                if (monster == null || monster.IsDead || monster.SqrDistanceFrom(owner.position) > range * range)
                {
                    continue;
                }

                float distanceSqr = (monster.transform.position - owner.position).sqrMagnitude;
                if (distanceSqr < bestDistanceSqr)
                {
                    bestDistanceSqr = distanceSqr;
                    aimAssistTarget = monster;
                }
            }

            return aimAssistTarget;
        }

        // center에서 range 안에 있고 owner 정면에서 halfAngle 이내(180이면 전방향)인 대상 중 owner에 가장 가까운 하나.
        private AttackTarget FindNearest(Vector3 center, float range, float halfAngle)
        {
            AttackTarget best = default;
            float bestDistanceSqr = float.MaxValue;

            void Consider(AttackTarget candidate)
            {
                Vector3 toTarget = candidate.Transform.position - owner.position;
                toTarget.y = 0f;
                if (halfAngle < 180f && toTarget.sqrMagnitude > 0.0001f && Vector3.Angle(owner.forward, toTarget) > halfAngle)
                {
                    return;
                }

                if (toTarget.sqrMagnitude < bestDistanceSqr)
                {
                    bestDistanceSqr = toTarget.sqrMagnitude;
                    best = candidate;
                }
            }

            if (RemoteMonsterManager.Instance != null)
            {
                foreach (RemoteMonsterController monster in RemoteMonsterManager.Instance.Monsters)
                {
                    if (monster != null && !monster.IsDead && monster.SqrDistanceFrom(center) <= range * range)
                    {
                        Consider(new AttackTarget(AttackTargetKind.Monster, monster.MonsterId, monster.transform, monster));
                    }
                }
            }

            int hitCount = Physics.OverlapSphereNonAlloc(center, range, playerBuffer);
            for (int i = 0; i < hitCount; i++)
            {
                RemoteCharacterController remotePlayer = playerBuffer[i].GetComponentInParent<RemoteCharacterController>();
                if (remotePlayer != null)
                {
                    Consider(new AttackTarget(AttackTargetKind.Player, remotePlayer.PlayerId, remotePlayer.transform, null));
                }
            }

            return best;
        }

        /// <summary>
        /// 콤보가 끝나거나 끊기면 방향 보조 대상을 비운다.
        /// </summary>
        public void ClearAimAssistTarget()
        {
            aimAssistTarget = null;
        }
    }
}
