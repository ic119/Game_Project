using System;
using System.Collections.Generic;
using System.Linq;
using Incheol.Models.Data;
using Incheol.Models.Define;
using Incheol.Utils;
using NUnit.Framework;

namespace Incheol.Tests
{
    public class QuestDialogueRulesTests
    {
        private static readonly QuestData Hunt = new()
        {
            questId = "hunt", giverNpc = NpcType.VillageChief, turnInNpc = NpcType.VillageChief,
            objectives = new List<QuestObjective>
            {
                new() { type = QuestObjectiveType.Kill, monster = MonsterType.RedMushroom, count = 2 },
                new() { type = QuestObjectiveType.Collect, itemId = "spore", count = 3 }
            }
        };

        private static readonly QuestData Visit = new()
        {
            questId = "visit", giverNpc = NpcType.VillageChief, turnInNpc = NpcType.BlackSmith, requiredLevel = 2,
            prerequisiteQuestIds = new List<string> { "hunt" },
            objectives = new List<QuestObjective> { new() { type = QuestObjectiveType.Talk, npc = NpcType.BlackSmith } }
        };

        private static List<(string, QuestNpcState)> Entries(NpcType npc, int level = 5, int[] huntProgress = null,
            int spores = 0, string[] completed = null, int[] visitProgress = null)
        {
            var active = new Dictionary<string, IReadOnlyList<int>>();
            if (huntProgress != null) active["hunt"] = huntProgress;
            if (visitProgress != null) active["visit"] = visitProgress;

            return QuestDialogueRules
                .ForNpc(new[] { Hunt, Visit }, npc, level, active, completed ?? Array.Empty<string>(), _ => spores)
                .Select(entry => (entry.Quest.questId, entry.State))
                .ToList();
        }

        [Test]
        public void Offer_needs_giver_prerequisite_and_level()
        {
            CollectionAssert.AreEqual(new[] { ("hunt", QuestNpcState.Offer) }, Entries(NpcType.VillageChief));
            CollectionAssert.IsEmpty(Entries(NpcType.BlackSmith));
            CollectionAssert.IsEmpty(Entries(NpcType.VillageChief, level: 1, completed: new[] { "hunt" }));
            CollectionAssert.AreEqual(new[] { ("visit", QuestNpcState.Offer) }, Entries(NpcType.VillageChief, completed: new[] { "hunt" }));
        }

        [Test]
        public void TurnIn_needs_every_objective()
        {
            Assert.AreEqual(QuestNpcState.InProgress, Entries(NpcType.VillageChief, huntProgress: new[] { 2, 0 }, spores: 2)[0].Item2);
            Assert.AreEqual(QuestNpcState.InProgress, Entries(NpcType.VillageChief, huntProgress: new[] { 1, 0 }, spores: 3)[0].Item2);
            Assert.AreEqual(QuestNpcState.TurnIn, Entries(NpcType.VillageChief, huntProgress: new[] { 2, 0 }, spores: 3)[0].Item2);
        }

        [Test]
        public void Marker_picks_the_most_urgent_thing()
        {
            var quests = new[] { Hunt, Visit };
            QuestMarker Marker(NpcType npc, Dictionary<string, IReadOnlyList<int>> active, string[] completed, int spores = 0) =>
                QuestDialogueRules.MarkerFor(quests, npc, 5, active, completed, _ => spores);

            var none = new Dictionary<string, IReadOnlyList<int>>();
            var hunting = new Dictionary<string, IReadOnlyList<int>> { ["hunt"] = new[] { 2, 0 } };
            var visiting = new Dictionary<string, IReadOnlyList<int>> { ["visit"] = new[] { 0 } };
            var done = new[] { "hunt" };

            Assert.AreEqual(QuestMarker.Offer, Marker(NpcType.VillageChief, none, Array.Empty<string>()));
            Assert.AreEqual(QuestMarker.InProgress, Marker(NpcType.VillageChief, hunting, Array.Empty<string>()));
            Assert.AreEqual(QuestMarker.Ready, Marker(NpcType.VillageChief, hunting, Array.Empty<string>(), spores: 3));
            Assert.AreEqual(QuestMarker.None, Marker(NpcType.VillageChief, visiting, done));
            Assert.AreEqual(QuestMarker.Ready, Marker(NpcType.BlackSmith, visiting, done));
        }

        [Test]
        public void CanOffer_excludes_taken_completed_and_locked()
        {
            var none = new Dictionary<string, IReadOnlyList<int>>();
            var hunting = new Dictionary<string, IReadOnlyList<int>> { ["hunt"] = new[] { 0, 0 } };

            Assert.IsTrue(QuestDialogueRules.CanOffer(Hunt, 1, none, Array.Empty<string>()));
            Assert.IsFalse(QuestDialogueRules.CanOffer(Hunt, 1, hunting, Array.Empty<string>()));
            Assert.IsFalse(QuestDialogueRules.CanOffer(Hunt, 1, none, new[] { "hunt" }));
            Assert.IsFalse(QuestDialogueRules.CanOffer(Visit, 2, none, Array.Empty<string>()));
            Assert.IsFalse(QuestDialogueRules.CanOffer(Visit, 1, none, new[] { "hunt" }));
            Assert.IsTrue(QuestDialogueRules.CanOffer(Visit, 2, none, new[] { "hunt" }));
        }

        [Test]
        public void Talking_to_the_target_counts_for_its_own_turn_in()
        {
            CollectionAssert.AreEqual(new[] { ("visit", QuestNpcState.TurnIn) },
                Entries(NpcType.BlackSmith, completed: new[] { "hunt" }, visitProgress: new[] { 0 }));
        }
    }
}
