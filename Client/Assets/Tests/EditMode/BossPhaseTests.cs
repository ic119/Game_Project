using System.IO;
using System.Linq;
using System.Text.RegularExpressions;
using Incheol.Models.Define;
using Incheol.Models.SO;
using Incheol.Utils;
using NUnit.Framework;
using UnityEditor;
using UnityEngine;

namespace Incheol.Tests
{
    public class BossPhaseTests
    {
        private static readonly int[] Thresholds = { 70, 40 };

        [TestCase(4200, 0)]
        [TestCase(2941, 0)] // 70.02% -> 올림 71%
        [TestCase(2940, 1)]
        [TestCase(1681, 1)]
        [TestCase(1680, 2)]
        [TestCase(1, 2)]
        public void 체력_구간은_서버와_같이_올림_비율로_정한다(int currentHp, int expected)
        {
            Assert.AreEqual(expected, BossPhase.IndexFor(currentHp, 4200, Thresholds));
        }

        [Test]
        public void 연출_페이즈_기준은_서버_보스_패턴과_같다()
        {
            string json = File.ReadAllText(Path.Combine(Application.dataPath, "../../Server/MainServer/GameServer/Monsters/MonsterDefinitions.json"));
            int[] server = Regex.Matches(json, "\"belowHpPercent\"\\s*:\\s*(\\d+)")
                .Cast<Match>()
                .Select(match => int.Parse(match.Groups[1].Value))
                .Where(percent => percent < 100)
                .ToArray();

            var database = AssetDatabase.LoadAssetAtPath<MonsterDatabaseSO>("Assets/@Scripts/Models/ScriptableObject/MonsterDatabaseSO.asset");
            Assert.IsTrue(database.TryGetByType(MonsterType.BlackKnight.ToString(), out MonsterData boss));

            CollectionAssert.AreEqual(server, boss.bossPresentation.phases.Select(style => style.hpPercent).ToArray());
        }
    }
}
