using System;
using Incheol.Models.Define;
using UnityEngine;

namespace Incheol.Utils
{
    /// <summary>
    /// 보물상자 등급(ChestLootTableKey)을 연출용 대표 아이템 등급/색상으로 바꾼다. 서버 Drops/DropTables.json에서 각 상자가
    /// "확정으로" 주는 아이템 등급을 대표 등급으로 삼는다(Basic=일반, Hidden=희귀, Rare=영웅) - 색상은 ItemGradeUtils와 공유해
    /// 상자 연출 색과 인벤토리 등급 테두리 색이 항상 일치하게 한다.
    /// </summary>
    public static class ChestGradeUtils
    {
        public static ItemGrade ToRepresentativeGrade(this ChestLootTableKey _key)
        {
            switch (_key)
            {
                case ChestLootTableKey.TreasureChestHidden:
                    return ItemGrade.Rare;
                case ChestLootTableKey.TreasureChestRare:
                    return ItemGrade.Epic;
                case ChestLootTableKey.TreasureChestBasic:
                default:
                    return ItemGrade.Common;
            }
        }

        public static Color GetChestColor(this ChestLootTableKey _key) => _key.ToRepresentativeGrade().GetGradeColor();

        /// <summary>
        /// 서버/직렬화 데이터의 문자열 키(Define.ChestLootTableKey 멤버 이름)를 enum으로 바꾼다. 모르는 값이면 Basic으로 본다.
        /// </summary>
        public static ChestLootTableKey ParseKey(string _key)
        {
            return !string.IsNullOrEmpty(_key) && Enum.TryParse(_key, out ChestLootTableKey parsed) && parsed != ChestLootTableKey.None
                ? parsed
                : ChestLootTableKey.TreasureChestBasic;
        }
    }
}
