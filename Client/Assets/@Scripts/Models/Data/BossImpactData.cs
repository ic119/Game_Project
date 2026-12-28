using System;
using Incheol.Models.Define;
using UnityEngine;

/// <summary>
/// 보스 스킬 발동 순간의 연출 하나(이펙트 + 효과음 + 화면 흔들림). 비워 둔 항목은 재생하지 않는다.
/// </summary>
[Serializable]
public class BossImpactEffect
{
    [Tooltip("재생할 이펙트(PooledEffect 프리팹). None이면 이펙트를 만들지 않는다.")]
    public AddressableAssetKey key = AddressableAssetKey.None;

    [Tooltip("프리팹 원래 크기에 곱하는 배율.")]
    [Min(0.01f)] public float scale = 1f;

    [Tooltip("프리팹 원래 크기(m). 0보다 크면 스킬 범위 크기에 맞춰 키우거나 줄인다(배율 = scale * 범위 크기 / 이 값).")]
    [Min(0f)] public float referenceSize = 0f;

    public AudioClip sound;

    [Range(0f, 1f)] public float soundVolume = 1f;

    [Tooltip("화면 흔들림 크기(m). 0이면 흔들지 않는다. 멀리 있을수록 약해진다.")]
    [Min(0f)] public float shakeAmplitude = 0f;

    [Min(0f)] public float shakeDuration = 0f;
}

/// <summary>
/// 보스 몬스터의 스킬 발동 연출 모음. 판정(범위/피해)은 서버가 정하며 여기 값은 보이고 들리는 것만 바꾼다.
/// </summary>
[Serializable]
public class BossImpactData
{
    [Tooltip("범위 공격이 터지는 순간, 범위 중심에서 재생한다. 범위 크기 = 지름.")]
    public BossImpactEffect slam = new BossImpactEffect();

    [Tooltip("돌진을 시작하는 순간, 보스 위치에서 재생한다.")]
    public BossImpactEffect chargeStart = new BossImpactEffect();

    [Tooltip("돌진하는 동안 지나간 자리에 일정 간격으로 재생한다.")]
    public BossImpactEffect chargeTrail = new BossImpactEffect();

    [Tooltip("돌진이 멈추는 순간(끝까지 갔거나 벽에 막혔을 때) 재생한다. 범위 크기 = 돌진 폭의 2배.")]
    public BossImpactEffect chargeEnd = new BossImpactEffect();

    [Min(0.02f)] public float trailIntervalSeconds = 0.08f;

    [Tooltip("돌진 연출의 최대 시간(초). 서버의 돌진 거리 / 속도보다 넉넉하게 둔다.")]
    [Min(0.1f)] public float maxChargeSeconds = 1.5f;
}
