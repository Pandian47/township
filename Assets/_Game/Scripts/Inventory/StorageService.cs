using System;
using TownBuilder.Domain;

namespace TownBuilder
{
    /// <summary>
    /// The barn and silo: barn space (base + Barn + paid expansions), silo space (base + Silo + space kept from extra silos, v0.45.55),
    /// selling and expanding.
    /// Plain C#, owned by the Town scene; UI and farming use it through its methods and events.
    /// </summary>
    public sealed class StorageService : IDisposable
    {
        private readonly Town _town;
        private readonly Wallet _wallet;
        private readonly GameContent _content;
        private readonly Func<string, bool> _isBuilt;
        private readonly int _keptSiloStorage;

        public StorageService(Town town, Inventory inventory, Wallet wallet, StorageUpgrades upgrades, GameContent content,
            Func<string, bool> isBuilt = null, int keptSiloStorage = 0)
        {
            _keptSiloStorage = keptSiloStorage;
            _town = town;
            Inventory = inventory;
            _wallet = wallet;
            Upgrades = upgrades;
            _content = content;
            _isBuilt = isBuilt;

            _town.BuildingAdded += OnBuildingsChanged;
            _town.BuildingRemoved += OnBuildingsChanged;
            Upgrades.Changed += RecalculateCapacity;
            RecalculateCapacity();
        }

        /// <summary>Barn contents or expansion changed by a player action (autosave hook).</summary>
        public event Action Modified;

        public event Action<string> Notification;
        public event Action<string> Sold;
        public event Action Expanded;
        public event Action Failed;

        public Inventory Inventory { get; }
        public StorageUpgrades Upgrades { get; }

        /// <summary>Enough coins and barn materials for the next upgrade.</summary>
        public bool CanAffordExpansion => Upgrades.CanUpgrade(_wallet, Inventory);

        public SellResult Sell(string itemId, int amount)
        {
            if (!_content.TryGetItem(itemId, out var item)) return SellResult.NotSellable;
            var result = Market.TrySell(Inventory, _wallet, itemId, amount, item.SellPrice, out long earned);
            if (result == SellResult.Sold)
            {
                Notification?.Invoke($"Sold {amount} {item.DisplayName}   +{earned:N0} coins");
                Sold?.Invoke(itemId);
                Modified?.Invoke();
            }

            return result;
        }

        public SellResult SellAll(string itemId) => Sell(itemId, Inventory.Count(itemId));

        public bool TryExpand()
        {
            if (!Upgrades.TryUpgrade(_wallet, Inventory))
            {
                Notification?.Invoke(WhyNot());
                Failed?.Invoke();
                return false;
            }

            Notification?.Invoke($"Barn expanded to {Inventory.Capacity}!");
            Expanded?.Invoke();
            Modified?.Invoke();
            return true;
        }

        /// <summary>What stops the next upgrade, in words.</summary>
        public string WhyNot()
        {
            if (Upgrades.IsMaxed) return "The barn is fully expanded.";
            var missing = Upgrades.MissingMaterials(Inventory);
            if (missing.Count > 0)
            {
                var parts = new System.Collections.Generic.List<string>();
                foreach (var (id, n) in missing) parts.Add($"{n} {_content.ItemName(id)}");
                return $"You need {string.Join(", ", parts)} more. Get them from train crates, the truck and tasks.";
            }

            return _wallet.CanAffordCoins(Upgrades.NextCost) ? "" : $"You need {Upgrades.NextCost:N0} coins.";
        }

        public void Dispose()
        {
            _town.BuildingAdded -= OnBuildingsChanged;
            _town.BuildingRemoved -= OnBuildingsChanged;
            Upgrades.Changed -= RecalculateCapacity;
        }

        private void OnBuildingsChanged(PlacedBuilding building)
        {
            if (_content.TryGetBuilding(building.DefinitionId, out var def) && def.StorageCapacityBonus > 0) RecalculateCapacity();
        }

        /// <summary>Recalculate capacity, e.g. when a storage building finishes construction.</summary>
        public void Refresh() => RecalculateCapacity();

        private void RecalculateCapacity()
        {
            int barn = _content.BaseStorageCapacity + Upgrades.BonusCapacity;
            int silo = _content.BaseSiloCapacity + _keptSiloStorage;
            foreach (var b in _town.Buildings)
            {
                if (_isBuilt != null && !_isBuilt(b.InstanceId)) continue; // under construction: no bonus yet
                if (!_content.TryGetBuilding(b.DefinitionId, out var def)) continue;
                if (def.IsSilo) silo += def.StorageCapacityBonus;
                else barn += def.StorageCapacityBonus;
            }
            Inventory.SetCapacities(barn, silo);
        }
    }
}
