using System.Collections.Generic;
using System.Linq;
using Incheol.Utils;
using NUnit.Framework;

namespace Incheol.Tests
{
    // 서버 SkillDefinitions.json과의 일치는 서버 SkillTableParityTests가 검사한다. 여기서는 표 자체의 구조 규칙과 대표 값을 고정한다.
    public class SkillTableTests
    {
        private static readonly int[] WeaponsWithSkills = { 1, 2, 4, 5 };

        [Test]
        public void HotbarHasFourSlots()
        {
            Assert.AreEqual(4, SkillTable.SlotCount);
        }

        [Test]
        public void EveryWeaponWithSkills_HasFourteenPhysicalOrSeventyMagicNodes()
        {
            // 물리 갈래(한손검/양손검/창)는 무기마다 14개, 마법은 완드 하나가 5갈래 x 14개를 갖는다.
            Assert.AreEqual(112, SkillTable.All.Count);

            foreach (int weapon in WeaponsWithSkills)
            {
                int expected = weapon == 4 ? 70 : 14;
                Assert.AreEqual(expected, SkillTable.All.Count(e => e.WeaponIndex == weapon), $"weapon {weapon}");
            }
        }

        [Test]
        public void EveryNode_BorrowsExistingEffectOrHasItsOwn()
        {
            foreach (SkillTable.Entry entry in SkillTable.All.Where(e => !string.IsNullOrEmpty(e.VfxFallbackId)))
            {
                Assert.IsTrue(SkillTable.TryGetById(entry.VfxFallbackId, out SkillTable.Entry fallback), entry.Id);
                Assert.IsEmpty(fallback.VfxFallbackId, entry.Id);
            }
        }

        [Test]
        public void OneHandedBranch_HasFourteenSkills()
        {
            Assert.AreEqual(14, SkillTable.All.Count(e => e.WeaponIndex == 1));
        }

        [Test]
        public void MultiHitNodes_KeepHitCountAndInterval()
        {
            Assert.IsTrue(SkillTable.TryGetById("ohs_rose_tempest", out SkillTable.Entry rose));

            Assert.AreEqual(5, rose.Area.Hits);
            Assert.AreEqual(0.3f, rose.Area.HitIntervalSeconds, 0.0001f);
            Assert.AreEqual(SkillTable.AreaShape.Circle, rose.Area.Shape);
        }

        [Test]
        public void EntryIds_AreUnique()
        {
            List<string> ids = SkillTable.All.Select(e => e.Id).ToList();

            CollectionAssert.AllItemsAreUnique(ids);
        }

        [Test]
        public void EntryValues_ArePositiveAndConsistent()
        {
            foreach (SkillTable.Entry entry in SkillTable.All)
            {
                Assert.Greater(entry.ManaCost, 0, entry.Id);
                Assert.Greater(entry.CooldownSeconds, 0f, entry.Id);
                Assert.Greater(entry.CastLockSeconds, 0f, entry.Id);
                Assert.GreaterOrEqual(entry.Area.Hits, 1, entry.Id);
                Assert.Greater(entry.AnimatorSkillIndex, 0, entry.Id);
                Assert.Greater(entry.Area.EffectSize, 0f, entry.Id);
            }
        }

        [Test]
        public void TryGetById_KnownEntry_ReturnsExpectedValues()
        {
            bool ok = SkillTable.TryGetById("ohs_pierce", out SkillTable.Entry entry);

            Assert.IsTrue(ok);
            Assert.AreEqual("스위프트 피어스", entry.Name);
            Assert.AreEqual(8, entry.ManaCost);
            Assert.AreEqual(5f, entry.CooldownSeconds);
            Assert.AreEqual(SkillTable.AreaShape.Line, entry.Area.Shape);
        }

        [TestCase("")]
        [TestCase("no_such_skill")]
        [TestCase("knight_slash")]   // 루트는 액티브 표에 없다
        public void TryGetById_UnknownId_ReturnsFalse(string id)
        {
            Assert.IsFalse(SkillTable.TryGetById(id, out _));
        }

        [TestCase(1, true)]
        [TestCase(2, true)]
        [TestCase(4, true)]
        [TestCase(5, true)]
        [TestCase(0, false)]
        [TestCase(3, false)]
        public void HasSkills_MatchesWeaponsInTable(int weapon, bool expected)
        {
            Assert.AreEqual(expected, SkillTable.HasSkills(weapon));
        }

        [Test]
        public void CenterForwardDistance_UsesOffsetForCircleAndHalfLengthOtherwise()
        {
            SkillTable.TryGetById("ohs_leap_slam", out var circle); // 스카이폴 스트라이크: Circle(2.5, offset 3)
            SkillTable.TryGetById("ohs_pierce", out var line);      // 스위프트 피어스: Line(3.5)

            Assert.AreEqual(3f, circle.Area.CenterForwardDistance);
            Assert.AreEqual(1.75f, line.Area.CenterForwardDistance);
            Assert.AreEqual(5f, circle.Area.EffectSize);
            Assert.AreEqual(3.5f, line.Area.EffectSize);
        }
    }
}
