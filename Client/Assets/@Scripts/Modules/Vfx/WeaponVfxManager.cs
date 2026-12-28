using System;
using Incheol.Models.Define;
using Incheol.Models.SO;
using Incheol.Utils;
using UnityEngine;

namespace Incheol.Modules
{
    /// <summary>
    /// WeaponType별 공격(스윙)/피격(임팩트) 이펙트를 재생하는 진입점.
    /// WeaponVfxDatabaseSO(Addressable, 고정 이름으로 로드)를 내부에서 관리하며, 호출측(PlayerAttackController 등)은
    /// 무기 타입과 월드 위치/회전만 넘기면 된다. 실제 스폰/재사용은 ObjectPoolManager + PooledEffect가 담당한다.
    /// 데이터베이스는 AddressableDatabaseLoader로 직접 로드한다 -
    /// AddressableAssetModelSO.preloadAddressableKeys 목록에 넣는 대상은 개별 이펙트 프리팹이지, 이 SO 자체는 아니다.
    /// </summary>
    public class WeaponVfxManager : SingletonObject<WeaponVfxManager>
    {
        private const string DatabaseAddressableName = "WeaponVfxDatabaseSO";

        protected override bool PersistAcrossScenes => true;

        private WeaponVfxDatabaseSO database;

        protected override void Awake()
        {
            base.Awake();
            LoadDatabase();
        }

        /// <summary>
        /// 무기를 휘두르는 순간 재생하는 이펙트. 명중 여부와 무관하게 콤보 타수마다 호출해야 한다.
        /// </summary>
        /// <param name="scale">프리팹에 이미 적용된 크기(예: 0.7) 위에 추가로 곱해지는 배율. 기본 1이면 프리팹 크기 그대로.</param>
        /// <param name="masteryGrade">나이트 슬래시 타격의 마스터리 등급. 1 파랑, 2 노랑, 3 빨강, 그 밖은 이펙트 원래 색.</param>
        public void PlaySwingEffect(WeaponType weaponType, Vector3 position, Quaternion rotation, float scale = 1f)
        {
            PlayEffect(weaponType, position, rotation, scale, useImpactEffect: false);
        }

        /// <summary>
        /// 공격이 실제로 명중했을 때(Game_DamageBroadcast 확인 시점) 대상 위치에 재생하는 이펙트.
        /// </summary>
        /// <param name="scale">프리팹에 이미 적용된 크기(예: 0.7) 위에 추가로 곱해지는 배율. 기본 1이면 프리팹 크기 그대로.</param>
        /// <param name="masteryGrade">나이트 슬래시 타격의 마스터리 등급. 1 파랑, 2 노랑, 3 빨강, 그 밖은 이펙트 원래 색.</param>
        public void PlayImpactEffect(WeaponType weaponType, Vector3 position, Quaternion rotation, float scale = 1f, int masteryGrade = 0)
        {
            PlayEffect(weaponType, position, rotation, scale, useImpactEffect: true, MasteryColor(masteryGrade));
        }

        /// <summary>
        /// 무기 타입에 등록된 투사체 이펙트 키를 조회한다(원거리 무기용). 등록되지 않았거나 아직 데이터베이스가 로드되기 전이면 false.
        /// </summary>
        public bool TryGetProjectileKey(WeaponType weaponType, out AddressableAssetKey key)
        {
            key = AddressableAssetKey.None;

            if (database == null || !database.TryGetEntry(weaponType, out WeaponVfxEntry entry))
            {
                return false;
            }

            key = entry.projectileEffectKey;
            return key != AddressableAssetKey.None;
        }

        private void LoadDatabase()
        {
            AddressableDatabaseLoader.Load(this, DatabaseAddressableName, (WeaponVfxDatabaseSO loaded) => database = loaded);
        }

        private void PlayEffect(WeaponType weaponType, Vector3 position, Quaternion rotation, float scale, bool useImpactEffect, Color? tint = null)
        {
            // database가 아직 로드되지 않았거나(부트스트랩 직후 극초반) 해당 무기 타입에 등록된 이펙트가 없으면
            // 조용히 건너뛴다 - 이펙트는 연출일 뿐이므로 없다고 공격 자체를 막을 이유가 없다.
            if (database == null || ObjectPoolManager.Instance == null)
            {
                return;
            }

            if (!database.TryGetEntry(weaponType, out WeaponVfxEntry entry))
            {
                return;
            }

            AddressableAssetKey key = useImpactEffect ? entry.impactEffectKey : entry.swingEffectKey;
            if (key == AddressableAssetKey.None)
            {
                return;
            }

            if (useImpactEffect)
            {
                scale *= entry.impactScale;
            }

            GameObject instance = ObjectPoolManager.Instance.Get(key.ToString(), position, rotation);

            // 풀에서 돌려받은 인스턴스는 프리팹 원본 크기(예: 0.7)로 초기화되어 있으므로, scale은 그 위에
            // 곱해지는 배율이다. scale이 1이면(기본값) 굳이 건드리지 않는다.
            if (instance != null && !Mathf.Approximately(scale, 1f))
            {
                instance.transform.localScale *= scale;
            }

            ApplyTint(instance, tint);
        }

        private static Color? MasteryColor(int grade) => grade switch
        {
            1 => new Color(0.2f, 0.55f, 1f),
            2 => new Color(1f, 0.5f, 0f),   // 셰이더가 색을 밝게 올려, 화면에서는 진한 금빛 노랑으로 보인다.
            3 => new Color(1f, 0.18f, 0.12f),
            _ => null
        };

        // 색을 입힌 적 없는 인스턴스에 원래 색을 요청하면 할 일이 없다.
        private static void ApplyTint(GameObject instance, Color? tint)
        {
            if (instance == null)
            {
                return;
            }

            if (!instance.TryGetComponent(out EffectTint effectTint))
            {
                if (!tint.HasValue)
                {
                    return;
                }

                effectTint = instance.AddComponent<EffectTint>();
            }

            effectTint.Apply(tint);
        }
    }
}
