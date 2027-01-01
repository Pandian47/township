using System;
using System.Collections.Generic;

namespace TownBuilder.Domain
{
    public enum SellResult
    {
        Sold,
        NotEnoughItems,
        NotSellable,
        InvalidAmount,
    }

    /// <summary>Barn transactions that touch both the inventory and the wallet; either both change or neither.</summary>
    public static class Market
    {
        public static SellResult TrySell(Inventory inventory, Wallet wallet, string itemId, int amount, int unitPrice, out long coinsEarned)
        {
            coinsEarned = 0;
            if (amount <= 0) return SellResult.InvalidAmount;
            if (unitPrice <= 0) return SellResult.NotSellable;
            if (inventory.Count(itemId) < amount) return SellResult.NotEnoughItems;

            coinsEarned = checked((long)amount * unitPrice);
            inventory.TryRemove(itemId, amount);
            wallet.AddCoins(coinsEarned);
            return SellResult.Sold;
        }
    }

    /// <summary>
    /// Paid barn expansion. Coins grow linearly: level 1 costs BaseCost, level 2 costs 2 x BaseCost, and so on.
    /// v0.45.58 (owner's design): no cap of 10 any more, the space added grows (+<see cref="GrowthAmount"/> every
    /// <see cref="GrowthEvery"/> levels), and each upgrade also needs barn materials (<see cref="MaterialIds"/>), which can't be
    /// bought with coins: they come from playing (train crates, the truck, tasks). Each upgrade needs
    /// <see cref="MaterialBase"/> + level / <see cref="MaterialEvery"/> of each kind it asks for. Low levels ask for the first
    /// <see cref="KindsBase"/> kinds only; one more kind joins every <see cref="KindsEvery"/> levels (in list order).
    /// Coins also climb faster as the barn grows: + <see cref="CostGrowth"/> x level².
    /// </summary>
    public sealed class StorageUpgrades
    {
        private static readonly string[] NoMaterials = new string[0];

        public StorageUpgrades(int level, int capacityPerLevel, int baseCost, int maxLevel, int growthEvery = 0, int growthAmount = 0,
            IReadOnlyList<string> materialIds = null, int materialBase = 0, int materialEvery = 0, int kindsBase = 0, int kindsEvery = 0,
            int costGrowth = 0)
        {
            if (capacityPerLevel < 0) throw new ArgumentOutOfRangeException(nameof(capacityPerLevel));
            if (baseCost < 0) throw new ArgumentOutOfRangeException(nameof(baseCost));
            MaxLevel = Math.Max(0, maxLevel);
            Level = Math.Max(0, Math.Min(level, MaxLevel));
            CapacityPerLevel = capacityPerLevel;
            BaseCost = baseCost;
            GrowthEvery = Math.Max(0, growthEvery);
            GrowthAmount = Math.Max(0, growthAmount);
            MaterialIds = materialIds ?? NoMaterials;
            MaterialBase = Math.Max(0, materialBase);
            MaterialEvery = Math.Max(0, materialEvery);
            KindsBase = Math.Max(0, kindsBase);
            KindsEvery = Math.Max(0, kindsEvery);
            CostGrowth = Math.Max(0, costGrowth);
        }

        public event Action Changed;

        public int Level { get; private set; }
        public int MaxLevel { get; }
        public int CapacityPerLevel { get; }
        public int BaseCost { get; }
        public int GrowthEvery { get; }
        public int GrowthAmount { get; }
        public IReadOnlyList<string> MaterialIds { get; }
        public int MaterialBase { get; }
        public int MaterialEvery { get; }
        public int KindsBase { get; }
        public int KindsEvery { get; }
        public int CostGrowth { get; }

        /// <summary>The material kinds the next upgrade asks for (0 kinds base = all of them).</summary>
        public IReadOnlyList<string> NextMaterialIds
        {
            get
            {
                if (KindsBase <= 0 || MaterialIds.Count == 0) return MaterialIds;
                int kinds = Math.Min(MaterialIds.Count, KindsBase + (KindsEvery > 0 ? Level / KindsEvery : 0));
                var ids = new List<string>(kinds);
                for (int i = 0; i < kinds; i++) ids.Add(MaterialIds[i]);
                return ids;
            }
        }

        /// <summary>Space the upgrade from <paramref name="level"/> to the next one adds.</summary>
        public int StepCapacity(int level) => CapacityPerLevel + (GrowthEvery > 0 ? GrowthAmount * (Math.Max(0, level) / GrowthEvery) : 0);

        public int BonusCapacity
        {
            get
            {
                int sum = 0;
                for (int i = 0; i < Level; i++) sum += StepCapacity(i);
                return sum;
            }
        }

        /// <summary>Space the next upgrade adds.</summary>
        public int NextCapacity => StepCapacity(Level);

        public bool IsMaxed => Level >= MaxLevel;
        public long NextCost => (long)BaseCost * (Level + 1) + (long)CostGrowth * Level * Level;

        /// <summary>How many of each barn material the next upgrade needs (0 = none).</summary>
        public int NextMaterialAmount => MaterialIds.Count == 0 ? 0 : MaterialBase + (MaterialEvery > 0 ? Level / MaterialEvery : 0);

        /// <summary>Each material still missing for the next upgrade, and how many.</summary>
        public List<(string id, int missing)> MissingMaterials(Inventory inventory)
        {
            var missing = new List<(string, int)>();
            int need = NextMaterialAmount;
            foreach (var id in NextMaterialIds)
            {
                int have = inventory != null ? inventory.Count(id) : 0;
                if (have < need) missing.Add((id, need - have));
            }

            return missing;
        }

        public bool CanUpgrade(Wallet wallet, Inventory inventory = null) =>
            !IsMaxed && wallet.CanAffordCoins(NextCost) && MissingMaterials(inventory).Count == 0;

        /// <summary>Pays the coins and the materials and adds a level. Nothing is spent when anything is missing.</summary>
        public bool TryUpgrade(Wallet wallet, Inventory inventory = null)
        {
            if (!CanUpgrade(wallet, inventory)) return false;
            int need = NextMaterialAmount;
            if (!wallet.TrySpendCoins(NextCost)) return false;
            if (need > 0)
                foreach (var id in NextMaterialIds)
                    inventory.TryRemove(id, need);
            Level++;
            Changed?.Invoke();
            return true;
        }
    }
}
