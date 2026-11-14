using System;
using System.Collections.Generic;

namespace TownBuilder.Domain
{
    /// <summary>
    /// Where the train is in its cycle (what is saved). The visual states (driving off, tunnel...) are the mover's job
    /// (<c>TownBuilder.TrainState</c>) and are derived from this plus the time.
    /// </summary>
    public enum TrainPhase
    {
        /// <summary>Travelling with the loaded crates; comes back at <see cref="Train.ArrivesAtUnixMs"/>. (Saved as 0, like the old "Away".)</summary>
        Away = 0,
        /// <summary>Standing at the platform while the player loads the crates, until it is sent off (no time limit). (Saved as 1, like the old "AtStation".)</summary>
        Loading = 1,
        /// <summary>Back at the platform with the rewards of the crates that were loaded; the player collects them one by one.</summary>
        Collecting = 2,
        /// <summary>Everything collected: the train has gone into the mountain; the next one comes out at <see cref="Train.ArrivesAtUnixMs"/>.</summary>
        Turnaround = 3,
    }

    public enum CrateFillResult
    {
        Filled,
        NotAtStation,
        NoSuchCrate,
        AlreadyFilled,
        MissingItems,
    }

    public enum CrateCollectResult
    {
        Collected,
        NotCollecting,
        NoSuchCrate,
        NothingToCollect,
    }

    /// <summary>One crate the train asks for: N of an item, paying coins and XP (and sometimes a material) once the train is back.</summary>
    public sealed class TrainCrate
    {
        public TrainCrate(string itemId, int amount, long rewardCoins, long rewardXp, bool filled = false,
            string materialId = null, int materialAmount = 0, bool rewardPending = false)
        {
            ItemId = itemId;
            Amount = Math.Max(1, amount);
            RewardCoins = Math.Max(0, rewardCoins);
            RewardXp = Math.Max(0, rewardXp);
            Filled = filled;
            RewardPending = filled && rewardPending;
            MaterialId = string.IsNullOrEmpty(materialId) || materialAmount <= 0 ? null : materialId;
            MaterialAmount = MaterialId == null ? 0 : materialAmount;
        }

        /// <summary>Extra building material paid by this crate (null = none).</summary>
        public string MaterialId { get; }
        public int MaterialAmount { get; }

        public string ItemId { get; }
        public int Amount { get; }
        public long RewardCoins { get; }
        public long RewardXp { get; }
        public bool Filled { get; internal set; }

        /// <summary>
        /// The crate is loaded and its reward has not been collected yet (v0.42.0: rewards are paid when the train is back, one crate
        /// at a time). Crates loaded by an older version were paid at loading and are never pending.
        /// </summary>
        public bool RewardPending { get; internal set; }
    }

    /// <summary>
    /// The town's train. A train comes out of the mountain with a set of crates (<see cref="TrainPhase.Loading"/>), waits at the
    /// station while the player loads them, and travels for a while after being sent off (<see cref="TrainPhase.Away"/>). Back at
    /// the station (<see cref="TrainPhase.Collecting"/>) the player collects the reward of every loaded crate; then the train goes
    /// into the mountain and the next one comes out (<see cref="TrainPhase.Turnaround"/>). Times are UTC timestamps, so it also
    /// travels while the app is closed. A new train starts in the mountain, due at 0: it is there as soon as a station exists.
    /// </summary>
    public sealed class Train
    {
        private readonly List<TrainCrate> _crates = new List<TrainCrate>();

        public TrainPhase Phase { get; private set; } = TrainPhase.Turnaround;

        /// <summary>Away: when the train is back. Turnaround: when the next train comes out of the mountain.</summary>
        public long ArrivesAtUnixMs { get; private set; }

        public IReadOnlyList<TrainCrate> Crates => _crates;

        /// <summary>The train stands at the platform (loading or collecting).</summary>
        public bool IsAtStation => Phase == TrainPhase.Loading || Phase == TrainPhase.Collecting;

        public int FilledCount
        {
            get
            {
                int n = 0;
                foreach (var c in _crates)
                    if (c.Filled) n++;
                return n;
            }
        }

        public bool AllFilled => _crates.Count > 0 && FilledCount == _crates.Count;

        /// <summary>Loaded crates whose reward has not been collected yet.</summary>
        public int PendingCollectCount
        {
            get
            {
                int n = 0;
                foreach (var c in _crates)
                    if (c.RewardPending) n++;
                return n;
            }
        }

        public long RemainingMs(long nowUnixMs) =>
            Phase == TrainPhase.Away || Phase == TrainPhase.Turnaround ? Math.Max(0, ArrivesAtUnixMs - nowUnixMs) : 0;

        /// <summary>A travelling train that is due is back at the platform with its rewards. True when it just arrived.</summary>
        public bool UpdateArrival(long nowUnixMs)
        {
            if (Phase != TrainPhase.Away || nowUnixMs < ArrivesAtUnixMs) return false;
            Phase = TrainPhase.Collecting;
            return true;
        }

        /// <summary>The next train comes out of the mountain with the crates from <paramref name="makeCrates"/>. True when it just did.</summary>
        public bool UpdateTurnaround(long nowUnixMs, Func<IReadOnlyList<TrainCrate>> makeCrates)
        {
            if (Phase != TrainPhase.Turnaround || nowUnixMs < ArrivesAtUnixMs) return false;
            _crates.Clear();
            _crates.AddRange(makeCrates());
            Phase = TrainPhase.Loading;
            return true;
        }

        /// <summary>Takes the crate's items from the inventory (once). The reward is paid when the crate is collected.</summary>
        public CrateFillResult TryFill(int index, Inventory inventory)
        {
            if (Phase != TrainPhase.Loading) return CrateFillResult.NotAtStation;
            if (index < 0 || index >= _crates.Count) return CrateFillResult.NoSuchCrate;
            var crate = _crates[index];
            if (crate.Filled) return CrateFillResult.AlreadyFilled;
            if (!inventory.TryRemove(crate.ItemId, crate.Amount)) return CrateFillResult.MissingItems;
            crate.Filled = true;
            crate.RewardPending = true;
            return CrateFillResult.Filled;
        }

        /// <summary>Sends the train away (filled or not): it comes back after <paramref name="travelMs"/> with the rewards of the loaded crates.</summary>
        public bool SendOff(long nowUnixMs, long travelMs)
        {
            if (Phase != TrainPhase.Loading) return false;
            Phase = TrainPhase.Away;
            ArrivesAtUnixMs = nowUnixMs + Math.Max(0, travelMs);
            return true;
        }

        /// <summary>Brings a travelling train back now (e.g. after a rewarded ad). It arrives on the next update.</summary>
        public bool ArriveNow(long nowUnixMs)
        {
            if (Phase != TrainPhase.Away || ArrivesAtUnixMs <= nowUnixMs) return false;
            ArrivesAtUnixMs = nowUnixMs;
            return true;
        }

        /// <summary>Marks the reward of a loaded crate as collected (once). The caller pays it.</summary>
        public CrateCollectResult TryCollect(int index, out TrainCrate crate)
        {
            crate = null;
            if (Phase != TrainPhase.Collecting) return CrateCollectResult.NotCollecting;
            if (index < 0 || index >= _crates.Count) return CrateCollectResult.NoSuchCrate;
            crate = _crates[index];
            if (!crate.RewardPending) { crate = null; return CrateCollectResult.NothingToCollect; }
            crate.RewardPending = false;
            return CrateCollectResult.Collected;
        }

        /// <summary>Everything is collected: the train goes into the mountain and the next one comes out after <paramref name="delayMs"/>.</summary>
        public bool BeginTurnaround(long nowUnixMs, long delayMs)
        {
            if (Phase != TrainPhase.Collecting || PendingCollectCount > 0) return false;
            _crates.Clear();
            Phase = TrainPhase.Turnaround;
            ArrivesAtUnixMs = nowUnixMs + Math.Max(0, delayMs);
            return true;
        }

        public void Restore(TrainPhase phase, long arrivesAtUnixMs, IEnumerable<TrainCrate> crates)
        {
            Phase = phase;
            ArrivesAtUnixMs = arrivesAtUnixMs;
            _crates.Clear();
            if (crates != null) _crates.AddRange(crates);
            // A train at the platform with nothing on it can't be loaded or collected: let a fresh one come out of the mountain.
            if ((Phase == TrainPhase.Loading || Phase == TrainPhase.Collecting) && _crates.Count == 0) Phase = TrainPhase.Turnaround;
            // A new town (nothing saved: "away, due at 0") has its first train come straight out of the mountain.
            if (Phase == TrainPhase.Away && ArrivesAtUnixMs <= 0 && _crates.Count == 0) Phase = TrainPhase.Turnaround;
            if (Phase == TrainPhase.Turnaround) _crates.Clear();
        }
    }

    /// <summary>Builds a train's crates from what the player can currently make (same candidates as orders).</summary>
    public static class TrainCrateGenerator
    {
        /// <param name="materialIds">Building materials a crate may also pay (1 unit, with <paramref name="materialChance"/>).</param>
        public static List<TrainCrate> Generate(IReadOnlyList<OrderCandidate> candidates, int count, double coinMultiplier, int xpDivisor, Random random,
            IReadOnlyList<string> materialIds = null, double materialChance = 0)
        {
            var crates = new List<TrainCrate>();
            if (candidates == null || candidates.Count == 0) return crates;
            for (int i = 0; i < count; i++)
            {
                var c = candidates[random.Next(candidates.Count)];
                // Cheap raw goods come in bigger batches than valuable products.
                int amount = c.UnitValue <= 10 ? random.Next(3, 7) : c.UnitValue <= 40 ? random.Next(2, 4) : random.Next(1, 3);
                long value = (long)c.UnitValue * amount;
                long coins = (long)Math.Ceiling(value * coinMultiplier);
                long xp = Math.Max(1, value / Math.Max(1, xpDivisor));
                string material = null;
                if (materialIds != null && materialIds.Count > 0 && random.NextDouble() < materialChance)
                    material = materialIds[random.Next(materialIds.Count)];
                crates.Add(new TrainCrate(c.ItemId, amount, coins, xp, false, material, material != null ? 1 : 0));
            }

            return crates;
        }

        /// <summary>Extra coins for sending off a completely filled train: a share of all crate rewards.</summary>
        public static long FullTrainBonus(IReadOnlyList<TrainCrate> crates, double fraction)
        {
            long sum = 0;
            foreach (var c in crates) sum += c.RewardCoins;
            return (long)Math.Round(sum * Math.Max(0, fraction), MidpointRounding.AwayFromZero);
        }
    }
}
