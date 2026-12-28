using System.Collections;
using System.Collections.Generic;
using Incheol.Controller;
using Incheol.Models.Define;
using Incheol.Modules.Networking;
using Incheol.Utils;
using UnityEngine;

namespace Incheol.Modules
{
    // 보스 스킬 발동 순간의 타격 연출(이펙트/효과음/화면 흔들림). 수치는 MonsterDatabaseSO의 bossImpact가 정한다.
    public partial class RemoteMonsterManager
    {
        // 몬스터 id -> 마지막 예고. 발동 알림에는 범위 정보가 없어 예고 때 받은 값을 쓴다.
        private readonly Dictionary<long, GameBossSkillTelegraphBroadcastPacket> bossTelegraphs = new();

        #region Method
        // 예고 동안 이펙트를 미리 불러 둔다 - 발동 순간에 동기적으로 만들 수 있게 한다.
        private void PrepareBossImpact(GameBossSkillTelegraphBroadcastPacket packet, RemoteMonsterController controller)
        {
            bossTelegraphs[packet.MonsterId] = packet;

            if (ObjectPoolManager.Instance == null || !TryGetBossImpact(controller, out BossImpactData impact))
            {
                return;
            }

            Preload(impact.slam);
            Preload(impact.chargeStart);
            Preload(impact.chargeTrail);
            Preload(impact.chargeEnd);
        }

        private void PlayBossImpact(long monsterId, BossSkillType skillType, RemoteMonsterController controller)
        {
            if (!bossTelegraphs.Remove(monsterId, out GameBossSkillTelegraphBroadcastPacket telegraph)
                || telegraph.SkillType != (byte)skillType
                || !TryGetBossImpact(controller, out BossImpactData impact))
            {
                return;
            }

            switch (skillType)
            {
                case BossSkillType.AreaSlam:
                    var center = new Vector3(telegraph.CenterX, controller.transform.position.y, telegraph.CenterZ);
                    PlayEffect(impact.slam, center, controller.transform.rotation, telegraph.Radius * 2f);
                    break;

                case BossSkillType.Charge:
                    int version = bossSkillVersions.GetValueOrDefault(monsterId);
                    StartCoroutine(PlayCharge(monsterId, version, controller, impact, telegraph));
                    break;
            }
        }

        private IEnumerator PlayCharge(long monsterId, int version, RemoteMonsterController controller, BossImpactData impact, GameBossSkillTelegraphBroadcastPacket telegraph)
        {
            Quaternion yaw = Quaternion.Euler(0f, telegraph.RotationY, 0f);
            float size = telegraph.Width * 2f;

            PlayEffect(impact.chargeStart, controller.transform.position, yaw, size);

            var tracker = new ChargeMotionTracker(controller.transform.position, impact.maxChargeSeconds);
            float nextTrailTime = 0f;

            while (true)
            {
                yield return null;

                // 돌진 중에 죽었거나 시야에서 사라졌거나 다음 스킬이 시작됐으면 남은 연출을 버린다.
                if (controller == null || controller.IsDead || bossSkillVersions.GetValueOrDefault(monsterId) != version)
                {
                    yield break;
                }

                Vector3 position = controller.transform.position;
                bool finished = tracker.Tick(position, Time.deltaTime);

                if (tracker.IsMoving && Time.time >= nextTrailTime)
                {
                    nextTrailTime = Time.time + impact.trailIntervalSeconds;
                    PlayEffect(impact.chargeTrail, position, yaw, size);
                }

                if (finished)
                {
                    PlayEffect(impact.chargeEnd, position, yaw, size);
                    yield break;
                }
            }
        }

        private bool TryGetBossImpact(RemoteMonsterController controller, out BossImpactData impact)
        {
            impact = null;
            if (controller == null || database == null || !database.TryGetByType(controller.MonsterType, out MonsterData data))
            {
                return false;
            }

            impact = data.bossImpact;
            return impact != null;
        }

        private static void Preload(BossImpactEffect effect)
        {
            if (effect != null && effect.key != AddressableAssetKey.None)
            {
                ObjectPoolManager.Instance.Preload(effect.key.ToString());
            }
        }

        private static void PlayEffect(BossImpactEffect effect, Vector3 position, Quaternion rotation, float areaSize)
        {
            if (effect == null)
            {
                return;
            }

            if (effect.sound != null && SoundManager.Instance != null)
            {
                SoundManager.Instance.PlayAt(effect.sound, position, effect.soundVolume);
            }

            CameraOrbitController.Instance?.ShakeAt(position, effect.shakeAmplitude, effect.shakeDuration);

            if (effect.key == AddressableAssetKey.None || ObjectPoolManager.Instance == null)
            {
                return;
            }

            string key = effect.key.ToString();
            if (AddressableAssetManager.Instance == null || !AddressableAssetManager.Instance.GetHandler(key, out _))
            {
                ObjectPoolManager.Instance.Preload(key);
                return;
            }

            GameObject instance = ObjectPoolManager.Instance.Get(key, position, rotation);
            if (instance == null)
            {
                return;
            }

            // 풀에서 빌린 인스턴스는 프리팹 원본 크기로 돌아와 있으므로 배율을 곱한다.
            float scale = effect.scale;
            if (effect.referenceSize > 0f && areaSize > 0f)
            {
                scale *= areaSize / effect.referenceSize;
            }

            instance.transform.localScale *= scale;
        }
        #endregion
    }
}
