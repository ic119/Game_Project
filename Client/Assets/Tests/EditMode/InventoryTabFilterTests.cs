using System.Collections.Generic;
using System.Linq;
using Incheol.View.UI;
using NUnit.Framework;

namespace Incheol.Tests
{
    public class InventoryTabFilterTests
    {
        private static readonly InventoryItemStack[] Items =
        {
            new InventoryItemStack("sword", 1),
            new InventoryItemStack("potion", 3),
            new InventoryItemStack("stone", 5),
            new InventoryItemStack("unknown", 1)
        };

        private static ItemData Lookup(string itemId)
        {
            var definitions = new Dictionary<string, ItemType>
            {
                ["sword"] = ItemType.Eqiupment,
                ["potion"] = ItemType.Potion,
                ["stone"] = ItemType.General
            };

            return definitions.TryGetValue(itemId, out ItemType type) ? new ItemData { itemId = itemId, itemType = type } : null;
        }

        [TestCase(InventoryTabType.All, "sword,potion,stone,unknown")]
        [TestCase(InventoryTabType.Equipment, "sword")]
        [TestCase(InventoryTabType.Consumable, "potion")]
        [TestCase(InventoryTabType.Etc, "stone,unknown")]
        public void Filter_KeepsOnlyItemsOfTheTab_InOrder(InventoryTabType tab, string expected)
        {
            var filtered = InventoryTabFilter.Filter(Items, tab, Lookup);

            Assert.AreEqual(expected, string.Join(",", filtered.Select(stack => stack.itemId)));
        }

        [Test]
        public void NullItems_ReturnsEmptyResult()
        {
            Assert.AreEqual(0, InventoryTabFilter.Filter(null, InventoryTabType.All, Lookup).Count);
        }
    }
}
