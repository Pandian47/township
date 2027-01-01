using NUnit.Framework;
using TownBuilder.Domain;

namespace TownBuilder.Tests
{
    /// <summary>v0.45.55: field crops are kept in the silo, everything else in the barn, each with its own space.</summary>
    public sealed class SiloStorageTests
    {
        private static Inventory Make(int barn, int silo)
        {
            var inventory = new Inventory(barn, silo);
            inventory.SetSiloItems(id => id == "wheat" || id == "corn");
            return inventory;
        }

        [Test]
        public void Crops_GoInTheSilo_GoodsInTheBarn()
        {
            var inventory = Make(10, 5);
            Assert.IsTrue(inventory.TryAdd("wheat", 4));
            Assert.IsTrue(inventory.TryAdd("bread", 8));
            Assert.AreEqual(4, inventory.SiloTotal);
            Assert.AreEqual(8, inventory.Total);
            Assert.AreEqual(1, inventory.SiloFreeSpace);
            Assert.AreEqual(2, inventory.FreeSpace);
        }

        [Test]
        public void AFullSilo_DoesNotBlockTheBarn_AndTheOtherWayRound()
        {
            var inventory = Make(3, 2);
            Assert.IsTrue(inventory.TryAdd("corn", 2));
            Assert.IsFalse(inventory.TryAdd("wheat", 1), "silo full");
            Assert.IsTrue(inventory.TryAdd("bread", 3), "the barn still has room");
            Assert.IsFalse(inventory.TryAdd("milk", 1), "barn full");
            Assert.IsTrue(inventory.TryRemove("corn", 1));
            Assert.IsTrue(inventory.TryAdd("wheat", 1), "space in the silo again");
        }

        [Test]
        public void LoadedItems_AreCountedInTheirStore()
        {
            var inventory = new Inventory(10, 10);
            inventory.Restore("wheat", 6);
            inventory.Restore("bread", 3);
            Assert.AreEqual(9, inventory.Total, "before the silo items are known, all is in the barn");
            inventory.SetSiloItems(id => id == "wheat");
            Assert.AreEqual(3, inventory.Total);
            Assert.AreEqual(6, inventory.SiloTotal);
        }
    }
}
