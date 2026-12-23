using Incheol.Utils;
using UnityEngine;

// 공격력/방어력을 들고 있는 컴포넌트. 공격 주체(PlayerAttackController 등)는 AttackPower를,
// HealthComponent는 Defense를 같은 GameObject에서 GetComponent로 참조해 공용으로 사용한다.
// PlayerCharacterModel뿐 아니라 향후 Enemy 쪽에도 그대로 붙여 재사용할 수 있도록
// 특정 캐릭터 종류에 의존하지 않는다.
public class CombatStatComponent : MonoBehaviour
{
    [Tooltip("ApplyFromUserStats가 호출되기 전까지 사용되는 기본 공격력/방어력.")]
    [SerializeField] private int baseAttackPower = 5;
    [SerializeField] private int baseDefense = 0;

    // 장착 중인 장비(ItemData.bonusAttackPower/bonusDefense 합계)로 더해지는 공격력/방어력. 기본 수치(base*)와 별도의
    // 덧셈 레이어라 장비를 바꿔도 기본 수치를 덮어쓰지 않는다.
    private int equipmentAttackBonus;
    private int equipmentDefenseBonus;

    public int AttackPower => baseAttackPower + equipmentAttackBonus;
    // 서버가 계산해 알려 준 내 방어력(패시브 보정 포함). 있으면 자체 계산보다 우선한다 - 클라이언트는 패시브 방어력 보정을 모른다.
    // 원격 플레이어/몬스터 쪽 컴포넌트에는 쓰이지 않는다.
    private int? serverDefense;

    public int Defense => serverDefense ?? (baseDefense + equipmentDefenseBonus);

    // UserStats(str/agi/intel)와 레벨로부터 공격력/방어력을 계산해 반영한다.
    // str 1당 공격력 1, agi 2당 방어력 1로 잡은 임시 공식이며, 실제 밸런스 기획이 정해지면
    // 이 메서드 하나만 바꾸면 된다.
    // str/agi에는 레벨 성장 보너스(StatGrowth)가 더해진다 - 서버(CombatStatCalculator)와 같은 공식이다.
    // 레벨이 바뀔 때마다(PlayerCharacterModel.ApplyLevel) 다시 호출해야 한다. 장비 보너스는 따로 더해지는 레이어라 영향받지 않는다.
    public void ApplyFromUserStats(UserStats userStats, int level)
    {
        if (userStats == null)
        {
            return;
        }

        int growth = StatGrowth.BonusAtLevel(level);
        baseAttackPower = userStats.str + growth;
        baseDefense = (userStats.agi + growth) / 2;
    }

    // 원격 플레이어 동기화용. 서버가 중계한 GamePlayerInfo(AttackPower/Defense, Game_EnterRequest 시점
    // 스냅샷)를 그대로 반영한다 - ApplyFromUserStats와 달리 UserStats 원본 없이 이미 계산된 값을 직접 받는다.
    public void ApplyRaw(int attackPower, int defense)
    {
        baseAttackPower = attackPower;
        baseDefense = defense;
    }

    // 장비 장착/해제로 바뀐 공격력/방어력 보너스를 설정한다. 델타가 아니라 항상 현재 장착 중인 장비 전체의
    // 합계를 받는다 - 호출측(GameSceneManager.RecalculateEquipmentStats)이 매번 처음부터 다시 합산해서 넘긴다.
    public void SetEquipmentBonus(int attackPower, int defense)
    {
        equipmentAttackBonus = attackPower;
        equipmentDefenseBonus = defense;
    }

    // 서버가 계산한 방어력(Game_PlayerDefenseUpdate, 입장 응답의 Self.Defense)을 표시값으로 쓴다. 전투 판정은 서버가 하므로 표시 전용이다.
    public void ApplyServerDefense(int defense)
    {
        serverDefense = defense;
    }
}
