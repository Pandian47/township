using System;
using System.Collections.Generic;

namespace TownBuilder.Domain
{
    /// <summary>
    /// Items the player owns, kept in two stores (v0.45.55, the owner's design): the <b>silo</b> holds field crops (wheat, corn,
    /// soybean, sugarcane...), the <b>barn</b> holds everything else (goods, fruit, materials). Each store has its own space.
    /// <see cref="Capacity"/>/<see cref="Total"/>/<see cref="FreeSpace"/> are the barn's; the Silo* ones the silo's. Which items
    /// are silo items is set by <see cref="SetSiloItems"/> (until then everything goes in the barn).
    /// A capacity can drop below what is stored (e.g. after removing a building); then nothing new can be added to that store
    /// until items are used, but nothing is destroyed.
    /// </summary>
    public sealed class Inventory
    {
        private readonly Dictionary<string, int> _items = new Dictionary<string, int>();
        private Func<string, bool> _inSilo;

        public Inventory(int capacity, int siloCapacity = 0)
        {
            Capacity = Math.Max(0, capacity);
            SiloCapacity = Math.Max(0, siloCapacity);
        }

        public event Action Changed;

        /// <summary>Barn space.</summary>
        public int Capacity { get; private set; }

        /// <summary>Items in the barn.</summary>
        public int Total { get; private set; }

        public int FreeSpace => Math.Max(0, Capacity - Total);

        public int SiloCapacity { get; private set; }
        public int SiloTotal { get; private set; }
        public int SiloFreeSpace => Math.Max(0, SiloCapacity - SiloTotal);

        public IReadOnlyDictionary<string, int> Items => _items;

        public int Count(string itemId) => itemId != null && _items.TryGetValue(itemId, out var n) ? n : 0;

        /// <summary>The item is kept in the silo (else the barn).</summary>
        public bool InSilo(string itemId) => _inSilo != null && itemId != null && _inSilo(itemId);

        /// <summary>Free space in the store this item goes to.</summary>
        public int FreeSpaceFor(string itemId) => InSilo(itemId) ? SiloFreeSpace : FreeSpace;

        /// <summary>Room in the barn (materials, goods).</summary>
        public bool CanAdd(int amount) => amount >= 0 && amount <= FreeSpace;

        /// <summary>Room for this item in its own store.</summary>
        public bool CanAdd(string itemId, int amount) => amount >= 0 && amount <= FreeSpaceFor(itemId);

        public bool TryAdd(string itemId, int amount)
        {
            if (string.IsNullOrEmpty(itemId)) throw new ArgumentException("Item id is required.", nameof(itemId));
            if (amount < 0) throw new ArgumentOutOfRangeException(nameof(amount));
            if (!CanAdd(itemId, amount)) return false;
            if (amount == 0) return true;

            Put(itemId, amount);
            Changed?.Invoke();
            return true;
        }

        public bool TryRemove(string itemId, int amount)
        {
            if (amount < 0) throw new ArgumentOutOfRangeException(nameof(amount));
            int have = Count(itemId);
            if (have < amount) return false;
            if (amount == 0) return true;

            if (have == amount) _items.Remove(itemId);
            else _items[itemId] = have - amount;
            if (InSilo(itemId)) SiloTotal -= amount;
            else Total -= amount;
            Changed?.Invoke();
            return true;
        }

        public void SetCapacity(int capacity) => SetCapacities(capacity, SiloCapacity);

        public void SetCapacities(int barn, int silo)
        {
            barn = Math.Max(0, barn);
            silo = Math.Max(0, silo);
            if (barn == Capacity && silo == SiloCapacity) return;
            Capacity = barn;
            SiloCapacity = silo;
            Changed?.Invoke();
        }

        /// <summary>Says which items are kept in the silo; the totals are recounted.</summary>
        public void SetSiloItems(Func<string, bool> inSilo)
        {
            _inSilo = inSilo;
            Total = 0;
            SiloTotal = 0;
            foreach (var pair in _items)
            {
                if (InSilo(pair.Key)) SiloTotal += pair.Value;
                else Total += pair.Value;
            }

            Changed?.Invoke();
        }

        /// <summary>Loads saved amounts, ignoring the capacity limit (never lose items on load).</summary>
        public void Restore(string itemId, int amount)
        {
            if (string.IsNullOrEmpty(itemId) || amount <= 0) return;
            Put(itemId, amount);
            Changed?.Invoke();
        }

        private void Put(string itemId, int amount)
        {
            _items[itemId] = Count(itemId) + amount;
            if (InSilo(itemId)) SiloTotal += amount;
            else Total += amount;
        }
    }
}
