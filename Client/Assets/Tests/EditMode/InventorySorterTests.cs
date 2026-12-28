using System.Collections.Generic;
using System.Linq;
using Incheol.Presenter.Scene;
using NUnit.Framework;

namespace Incheol.Tests
{
    public class InventorySorterTests
    {
        private static readonly Dictionary<string, ItemData> Definitions = new[]
        {
            Define("stone", ItemType.General),
            Define("potion_small", ItemType.Potion, healPercent: 10),
            Define("potion_large", ItemType.Potion, healPercent: 50),
            Define("armor", ItemType.Eqiupment, EquipmentSlotType.Armor, grade: ItemGrade.Legendary),
            Define("sword_common", ItemType.Eqiupment, EquipmentSlotType.Weapon, grade: ItemGrade.Common),
            Define("sword_epic", ItemType.Eqiupment, EquipmentSlotType.Weapon, grade: ItemGrade.Epic),
            Define("sword_epic_strong", ItemType.Eqiupment, EquipmentSlotType.Weapon, grade: ItemGrade.Epic, attack: 20)
        }.ToDictionary(item => item.itemId);

        private static ItemData Define(string id, ItemType type, EquipmentSlotType slot = EquipmentSlotType.None,
            ItemGrade grade = ItemGrade.Common, int attack = 0, int healPercent = 0)
        {
            return new ItemData
            {
                itemId = id,
                itemName = id,
                itemType = type,
                equipSlotType = slot,
                itemGrade = grade,
                bonusAttackPower = attack,
                healPercent = healPercent
            };
        }

        private static ItemData Lookup(string itemId) => Definitions.TryGetValue(itemId, out ItemData item) ? item : null;

        [Test]
        public void Sort_OrdersByTypeSlotGradeThenPower_UnknownLast()
        {
            var inventory = new LocalInventory();
            foreach (string id in new[] { "unknown", "stone", "potion_small", "sword_common", "armor", "potion_large", "sword_epic", "sword_epic_strong" })
            {
                inventory.AddOrMerge(id, 1);
            }

            inventory.Sort(Lookup);

            Assert.AreEqual("sword_epic_strong,sword_epic,sword_common,armor,potion_large,potion_small,stone,unknown",
                string.Join(",", inventory.Items.Select(stack => stack.itemId)));
        }
    }
}
