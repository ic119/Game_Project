using System;
using Incheol.Models.Define;

namespace Incheol.Models.SO
{
    // WeaponVfxDatabaseSO에 리스트로 등록되어 WeaponType으로 조회된다.
    // swingEffectKey/impactEffectKey/projectileEffectKey가 AddressableAssetKey.None이면 해당 이펙트를 재생하지 않는다
    // (아직 이펙트가 준비되지 않은 무기 타입을 조용히 건너뛰기 위함).
    [Serializable]
    public class WeaponVfxEntry
    {
        public WeaponType weaponType = WeaponType.None;
        public AddressableAssetKey swingEffectKey = AddressableAssetKey.None;
        public AddressableAssetKey impactEffectKey = AddressableAssetKey.None;

        // 피격 이펙트에만 곱하는 크기 배율. 여러 무기가 같은 이펙트를 써도 무게감을 다르게 줄 수 있다.
        [UnityEngine.Min(0.01f)] public float impactScale = 1f;

        // 원거리 무기(완드)가 발사하는 투사체 이펙트. 근접 무기는 None이다. 반복 재생(Loop) 이펙트여야 하고, 날아가는 동안만 유지된다(ProjectileVfxManager).
        public AddressableAssetKey projectileEffectKey = AddressableAssetKey.None;
    }
}
