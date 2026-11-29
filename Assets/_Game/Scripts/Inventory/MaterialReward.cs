using System;
using TownBuilder.Domain;

namespace TownBuilder
{
    /// <summary>
    /// Gives a material as a reward (v0.44.2: daily calendar, weekend-event prizes, collection chests): into the barn, or, when the
    /// barn is full, twice its sell price in coins instead (the same rule as the daily reward), so a reward is never lost.
    /// </summary>
    public static class MaterialReward
    {
        /// <returns>Text for the toast ("+1 Axe" or "barn full: +24 coins instead of Axe"), or "" when nothing was given.</returns>
        public static string Give(MaterialDefinition material, int amount, Inventory inventory, Wallet wallet)
        {
            if (material == null || amount <= 0) return "";
            if (inventory != null && inventory.TryAdd(material.Id, amount)) return $"+{amount} {material.DisplayName}";
            long instead = Math.Max(1, material.SellPrice) * (long)amount * 2L;
            wallet?.AddCoins(instead);
            return $"barn full: +{instead:N0} coins instead of {material.DisplayName}";
        }

        /// <summary>Gems to buy <paramref name="missing"/> of a material (0 when it can't be bought or nothing is missing).</summary>
        public static long GemCost(MaterialDefinition material, int missing) =>
            material == null || missing <= 0 || material.GemPrice <= 0 ? 0 : (long)material.GemPrice * missing;
    }
}
