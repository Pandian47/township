using NUnit.Framework;
using TownBuilder.Domain;

namespace TownBuilder.Tests
{
    public sealed class MarketTests
    {
        [Test]
        public void Sell_MovesItemsToCoins()
        {
            var inv = new Inventory(50);
            inv.TryAdd("wheat", 10);
            var wallet = new Wallet(0, 0);

            Assert.AreEqual(SellResult.Sold, Market.TrySell(inv, wallet, "wheat", 4, 2, out long earned));
            Assert.AreEqual(8, earned);
            Assert.AreEqual(8, wallet.Coins);
            Assert.AreEqual(6, inv.Count("wheat"));
        }

        [Test]
        public void Sell_MoreThanOwned_ChangesNothing()
        {
            var inv = new Inventory(50);
            inv.TryAdd("wheat", 3);
            var wallet = new Wallet(5, 0);

            Assert.AreEqual(SellResult.NotEnoughItems, Market.TrySell(inv, wallet, "wheat", 4, 2, out _));
            Assert.AreEqual(5, wallet.Coins);
            Assert.AreEqual(3, inv.Count("wheat"));
        }

        [Test]
        public void Sell_UnsellableOrZero_IsRejected()
        {
            var inv = new Inventory(50);
            inv.TryAdd("gem_ore", 3);
            var wallet = new Wallet(0, 0);
            Assert.AreEqual(SellResult.NotSellable, Market.TrySell(inv, wallet, "gem_ore", 1, 0, out _));
            Assert.AreEqual(SellResult.InvalidAmount, Market.TrySell(inv, wallet, "gem_ore", 0, 5, out _));
        }

        [Test]
        public void StorageUpgrades_CostGrows_AndCapacityAdds()
        {
            var upgrades = new StorageUpgrades(0, 25, 200, 3);
            var wallet = new Wallet(1000, 0);

            Assert.AreEqual(200, upgrades.NextCost);
            Assert.IsTrue(upgrades.TryUpgrade(wallet));
            Assert.AreEqual(25, upgrades.BonusCapacity);
            Assert.AreEqual(400, upgrades.NextCost);
            Assert.AreEqual(800, wallet.Coins);
        }

        [Test]
        public void StorageUpgrades_NotEnoughCoins_OrMaxed_Fails()
        {
            var poor = new StorageUpgrades(0, 25, 200, 3);
            Assert.IsFalse(poor.TryUpgrade(new Wallet(199, 0)));
            Assert.AreEqual(0, poor.Level);

            var maxed = new StorageUpgrades(3, 25, 200, 3);
            Assert.IsTrue(maxed.IsMaxed);
            Assert.IsFalse(maxed.TryUpgrade(new Wallet(100000, 0)));
        }

        [Test]
        public void StorageUpgrades_NeedBarnMaterials_AndUseThemUp()
        {
            // v0.45.58: coins plus one of each material (one more every 5 levels).
            var upgrades = new StorageUpgrades(0, 25, 200, 50, 10, 5, new[] { "bolt", "hinge" }, 1, 5);
            var wallet = new Wallet(100000, 0);
            var inventory = new Inventory(1000);

            Assert.AreEqual(1, upgrades.NextMaterialAmount);
            Assert.IsFalse(upgrades.TryUpgrade(wallet, inventory), "no materials");
            Assert.AreEqual(100000, wallet.Coins, "nothing spent");
            inventory.TryAdd("bolt", 1);
            Assert.AreEqual(1, upgrades.MissingMaterials(inventory).Count, "hinge still missing");
            Assert.IsFalse(upgrades.TryUpgrade(wallet, inventory));
            Assert.AreEqual(1, inventory.Count("bolt"), "nothing spent");
            inventory.TryAdd("hinge", 1);
            Assert.IsTrue(upgrades.TryUpgrade(wallet, inventory));
            Assert.AreEqual(0, inventory.Count("bolt") + inventory.Count("hinge"));
            Assert.AreEqual(100000 - 200, wallet.Coins);
            Assert.IsFalse(upgrades.TryUpgrade(wallet), "materials can't be skipped");

            Assert.AreEqual(2, new StorageUpgrades(5, 25, 200, 50, 10, 5, new[] { "bolt" }, 1, 5).NextMaterialAmount);
            Assert.AreEqual(3, new StorageUpgrades(10, 25, 200, 50, 10, 5, new[] { "bolt" }, 1, 5).NextMaterialAmount);
        }

        [Test]
        public void StorageUpgrades_HigherLevels_AskForMoreKinds_AndMoreCoins()
        {
            var ids = new[] { "bolt", "hinge", "varnish", "planks", "bricks" };
            StorageUpgrades At(int level) => new StorageUpgrades(level, 25, 200, 50, 10, 5, ids, 1, 5, 2, 5, 20);

            CollectionAssert.AreEqual(new[] { "bolt", "hinge" }, At(0).NextMaterialIds);
            CollectionAssert.AreEqual(new[] { "bolt", "hinge", "varnish" }, At(5).NextMaterialIds);
            Assert.AreEqual(5, At(15).NextMaterialIds.Count);
            Assert.AreEqual(5, At(40).NextMaterialIds.Count, "never more than the list");

            Assert.AreEqual(200, At(0).NextCost);
            Assert.AreEqual(200 * 11 + 20 * 100, At(10).NextCost, "coins climb faster than before");
            Assert.Greater(At(30).NextCost - At(29).NextCost, At(10).NextCost - At(9).NextCost);

            var inventory = new Inventory(1000);
            inventory.TryAdd("bolt", 1);
            inventory.TryAdd("hinge", 1);
            Assert.IsTrue(At(0).TryUpgrade(new Wallet(1000, 0), inventory), "varnish not needed yet");
        }

        [Test]
        public void StorageUpgrades_AddMoreSpace_AsTheyGo()
        {
            var at10 = new StorageUpgrades(10, 25, 200, 50, 10, 5);
            Assert.AreEqual(250, at10.BonusCapacity, "the first ten add 25 each (old towns keep their space)");
            Assert.AreEqual(30, at10.NextCapacity, "then 30");
            Assert.AreEqual(250 + 10 * 30, new StorageUpgrades(20, 25, 200, 50, 10, 5).BonusCapacity);
            Assert.AreEqual(35, new StorageUpgrades(20, 25, 200, 50, 10, 5).NextCapacity);
        }

        [Test]
        public void StorageUpgrades_SavedLevelAboveMax_IsClamped()
        {
            Assert.AreEqual(3, new StorageUpgrades(99, 25, 200, 3).Level);
        }
    }
}
