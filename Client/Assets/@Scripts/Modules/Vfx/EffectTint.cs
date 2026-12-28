using UnityEngine;

namespace Incheol.Modules
{
    /// <summary>
    /// 풀에서 돌려 쓰는 파티클 이펙트의 색을 대여할 때마다 바꾼다. 원래 색을 기억해 두었다가 색 지정이 없으면 되돌리므로,
    /// 앞서 색을 입힌 인스턴스가 다음 대여에 그 색으로 나오지 않는다. 처음 색을 바꿀 때 WeaponVfxManager가 붙인다.
    /// </summary>
    public class EffectTint : MonoBehaviour
    {
        private ParticleSystem[] particleSystems;
        private ParticleSystem.MinMaxGradient[] originalColors;
        private ParticleSystem.MinMaxGradient[] originalSecondColors;

        private void Awake()
        {
            particleSystems = GetComponentsInChildren<ParticleSystem>(true);
            originalColors = new ParticleSystem.MinMaxGradient[particleSystems.Length];
            originalSecondColors = new ParticleSystem.MinMaxGradient[particleSystems.Length];
            for (int i = 0; i < particleSystems.Length; i++)
            {
                originalColors[i] = particleSystems[i].main.startColor;
                originalSecondColors[i] = particleSystems[i].customData.GetColor(ParticleSystemCustomData.Custom2);
            }
        }

        public void Apply(Color? color)
        {
            for (int i = 0; i < particleSystems.Length; i++)
            {
                ParticleSystem.MainModule main = particleSystems[i].main;
                main.startColor = color.HasValue ? new ParticleSystem.MinMaxGradient(color.Value) : originalColors[i];

                // 별처럼 두 가지 색을 섞는 셰이더(HCFX_Particle2ndColor)는 둘째 색이 Custom2에 있다. 같은 계열의 진한 색을 넣어 음영을 살린다.
                ParticleSystem.CustomDataModule customData = particleSystems[i].customData;
                if (customData.GetMode(ParticleSystemCustomData.Custom2) == ParticleSystemCustomDataMode.Color)
                {
                    Color second = color.HasValue ? Color.Lerp(color.Value, Color.black, 0.35f) : Color.clear;
                    second.a = 1f;
                    customData.SetColor(ParticleSystemCustomData.Custom2, color.HasValue ? new ParticleSystem.MinMaxGradient(second) : originalSecondColors[i]);
                }
            }

            // 대여 시점에 이미 재생이 시작됐으므로, 바꾼 색으로 처음부터 다시 낸다.
            foreach (ParticleSystem particleSystem in particleSystems)
            {
                particleSystem.Clear(false);
                particleSystem.Play(false);
            }
        }
    }
}
