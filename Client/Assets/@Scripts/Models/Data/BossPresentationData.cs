using System;
using System.Collections.Generic;
using UnityEngine;

/// <summary>보스 체력 구간 하나의 연출. 체력이 hpPercent 이하로 내려가면 시작한다.</summary>
[Serializable]
public class BossPhaseStyle
{
    [Tooltip("서버 MonsterDefinitions.json의 bossPattern.phases[].belowHpPercent와 같아야 한다(100 구간은 넣지 않는다).")]
    [Range(1, 99)] public int hpPercent = 50;

    public string banner;

    [Tooltip("이 구간부터 보스 주변에 비추는 빛.")]
    public Color auraColor = Color.red;

    [Min(0f)] public float auraIntensity = 5f;

    public BossImpactEffect effect = new BossImpactEffect();
}

/// <summary>
/// 보스의 등장/페이즈 전환 연출. 화면에 보이는 것만 정하며 패턴 전환 자체는 서버가 한다.
/// </summary>
[Serializable]
public class BossPresentationData
{
    public bool enabled;

    [Tooltip("내 캐릭터가 이 거리 안으로 들어오면 보스전을 시작한다(체력바 표시, 처음이면 등장 연출).")]
    [Min(1f)] public float engageRadius = 10f;

    [Tooltip("보스전 중 이 거리 밖으로 나가면 체력바를 숨긴다.")]
    [Min(1f)] public float leaveRadius = 22f;

    [Tooltip("등장 배너에서 이름 아래에 붙는 문구.")]
    public string introSubtitle;

    public BossImpactEffect intro = new BossImpactEffect();

    [Tooltip("체력 비율이 높은 구간부터 순서대로 넣는다(예: 70, 40).")]
    public List<BossPhaseStyle> phases = new List<BossPhaseStyle>();

    [Header("처치(클리어) 연출")]
    public string clearTitle;

    [Tooltip("{0}은 보스 이름으로 바뀐다.")]
    public string clearSubtitle = "{0} 처치";

    public BossImpactEffect clear = new BossImpactEffect();

    [Tooltip("처치 순간의 게임 속도. 1이면 슬로모션 없음.")]
    [Range(0.05f, 1f)] public float slowMotionScale = 0.3f;

    [Tooltip("슬로모션이 이어지는 실제 시간(초).")]
    [Min(0f)] public float slowMotionSeconds = 1.2f;
}
