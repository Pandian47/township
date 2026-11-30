using System;
using System.Collections.Generic;

namespace TownBuilder.Domain
{
    /// <summary>A square piece of land (plot coordinates, not cells).</summary>
    public readonly struct PlotCoord : IEquatable<PlotCoord>
    {
        public PlotCoord(int x, int y)
        {
            X = x;
            Y = y;
        }

        public int X { get; }
        public int Y { get; }

        /// <summary>Permanent id used in saves, e.g. "3_2".</summary>
        public string Id => $"{X}_{Y}";

        public static bool TryParse(string id, out PlotCoord plot)
        {
            plot = default;
            if (string.IsNullOrEmpty(id)) return false;
            var parts = id.Split('_');
            if (parts.Length != 2 || !int.TryParse(parts[0], out int x) || !int.TryParse(parts[1], out int y)) return false;
            plot = new PlotCoord(x, y);
            return true;
        }

        public bool Equals(PlotCoord other) => X == other.X && Y == other.Y;
        public override bool Equals(object obj) => obj is PlotCoord other && Equals(other);
        public override int GetHashCode() => (X * 397) ^ Y;
        public override string ToString() => Id;
    }

    /// <summary>
    /// The town's land, split into square plots. A new town owns the plots of the start area; the others are bought one
    /// at a time, each next to land already owned. Buildings may only stand on owned land.
    /// The ring (distance in plots from the start area) decides a plot's price tier.
    /// </summary>
    public sealed class LandPlots
    {
        private readonly HashSet<PlotCoord> _owned = new HashSet<PlotCoord>();
        private readonly Dictionary<PlotCoord, LandClearing> _clearing = new Dictionary<PlotCoord, LandClearing>();
        private readonly List<GridRect> _reserved = new List<GridRect>();
        private readonly Dictionary<PlotCoord, ExpansionRequirement> _offers = new Dictionary<PlotCoord, ExpansionRequirement>();

        /// <param name="bounds">Cell bounds of the map.</param>
        /// <param name="plotSize">Plot edge length in cells.</param>
        /// <param name="startMin">First plot of the start area (inclusive).</param>
        /// <param name="startMax">Last plot of the start area (inclusive).</param>
        public LandPlots(GridRect bounds, int plotSize, PlotCoord startMin, PlotCoord startMax)
        {
            Bounds = bounds;
            PlotSize = Math.Max(1, plotSize);
            Columns = (bounds.Width + PlotSize - 1) / PlotSize;
            Rows = (bounds.Height + PlotSize - 1) / PlotSize;
            StartMin = startMin;
            StartMax = startMax;
        }

        public event Action<PlotCoord> PlotBought;
        /// <summary>A plot finished clearing and is now owned (raised once per plot).</summary>
        public event Action<LandClearing> ClearingFinished;
        /// <summary>Ownership changed (bought, restored).</summary>
        public event Action Changed;

        public GridRect Bounds { get; }
        public int PlotSize { get; }
        public int Columns { get; }
        public int Rows { get; }
        public PlotCoord StartMin { get; }
        public PlotCoord StartMax { get; }
        public IReadOnlyCollection<PlotCoord> Owned => _owned;
        /// <summary>Plots bought and being cleared (v0.43.8), each with its own frozen timer.</summary>
        public IReadOnlyCollection<LandClearing> Clearings => _clearing.Values;

        public bool IsClearing(PlotCoord p) => _clearing.ContainsKey(p);

        /// <summary>
        /// v0.44.1: plots that are never for sale: fixed scenery such as the railway side with the station and the mountain.
        /// Rectangles in plot coordinates. Land already owned there stays owned.
        /// </summary>
        public void SetReserved(IEnumerable<GridRect> plotAreas)
        {
            _reserved.Clear();
            if (plotAreas != null) _reserved.AddRange(plotAreas);
            Changed?.Invoke();
        }

        /// <summary>Plots bought so far (v0.44.3; the start area doesn't count). Saved.</summary>
        public int Expansions { get; private set; }

        /// <summary>The price a plot was offered at (v0.44.3): set once, when it is first for sale, and kept.</summary>
        public bool TryGetOffer(PlotCoord p, out ExpansionRequirement requirement) => _offers.TryGetValue(p, out requirement);

        public IReadOnlyDictionary<PlotCoord, ExpansionRequirement> Offers => _offers;

        /// <summary>Gives every plot for sale that has no price yet one from <paramref name="priceFor"/>. Returns how many got one.</summary>
        public int AssignOffers(Func<PlotCoord, ExpansionRequirement> priceFor)
        {
            int n = 0;
            foreach (var p in PlotsForSale())
            {
                if (_offers.ContainsKey(p)) continue;
                _offers[p] = priceFor(p);
                n++;
            }

            return n;
        }

        /// <summary>Restores saved prices and the purchase count (load).</summary>
        public void RestoreOffers(IEnumerable<KeyValuePair<PlotCoord, ExpansionRequirement>> offers, int expansions)
        {
            _offers.Clear();
            if (offers != null)
                foreach (var pair in offers)
                    if (IsValid(pair.Key) && !_owned.Contains(pair.Key) && !_clearing.ContainsKey(pair.Key)) _offers[pair.Key] = pair.Value;
            Expansions = Math.Max(0, expansions);
        }

        public bool IsReserved(PlotCoord p)
        {
            foreach (var r in _reserved)
                if (r.Contains(new GridCoord(p.X, p.Y))) return true;
            return false;
        }

        public bool IsCellClearing(GridCoord cell) => _clearing.ContainsKey(PlotOf(cell));

        public bool TryGetClearing(PlotCoord p, out LandClearing clearing) => _clearing.TryGetValue(p, out clearing);

        public PlotState StateOf(PlotCoord p, long nowUnixMs)
        {
            if (_owned.Contains(p)) return PlotState.Unlocked;
            if (_clearing.TryGetValue(p, out var c)) return c.IsDue(nowUnixMs) ? PlotState.ClearingCompleted : PlotState.ClearingInProgress;
            return IsForSale(p) ? PlotState.AvailableForPurchase : PlotState.Locked;
        }

        public bool IsValid(PlotCoord p) => p.X >= 0 && p.Y >= 0 && p.X < Columns && p.Y < Rows;

        public bool IsOwned(PlotCoord p) => _owned.Contains(p);

        public PlotCoord PlotOf(GridCoord cell) =>
            new PlotCoord(FloorDiv(cell.X - Bounds.MinX, PlotSize), FloorDiv(cell.Y - Bounds.MinY, PlotSize));

        public bool IsCellUnlocked(GridCoord cell) => IsOwned(PlotOf(cell));

        /// <summary>First cell (lowest x/y) of a plot.</summary>
        public GridCoord PlotOrigin(PlotCoord p) => new GridCoord(Bounds.MinX + p.X * PlotSize, Bounds.MinY + p.Y * PlotSize);

        /// <summary>Plot edge sizes in cells (the last row/column may be cut by the map edge).</summary>
        public GridCoord PlotCells(PlotCoord p)
        {
            var o = PlotOrigin(p);
            return new GridCoord(Math.Min(PlotSize, Bounds.MaxX - o.X), Math.Min(PlotSize, Bounds.MaxY - o.Y));
        }

        /// <summary>0 inside the start area, 1 for plots touching it, 2 for the next ring...</summary>
        public int Ring(PlotCoord p)
        {
            int dx = p.X < StartMin.X ? StartMin.X - p.X : p.X > StartMax.X ? p.X - StartMax.X : 0;
            int dy = p.Y < StartMin.Y ? StartMin.Y - p.Y : p.Y > StartMax.Y ? p.Y - StartMax.Y : 0;
            return Math.Max(dx, dy);
        }

        /// <summary>Not bought yet and next to (sharing an edge with) land owned or being cleared.</summary>
        public bool IsForSale(PlotCoord p)
        {
            if (!IsValid(p) || IsOwned(p) || IsClearing(p) || IsReserved(p)) return false;
            return Claimed(new PlotCoord(p.X - 1, p.Y)) || Claimed(new PlotCoord(p.X + 1, p.Y)) ||
                   Claimed(new PlotCoord(p.X, p.Y - 1)) || Claimed(new PlotCoord(p.X, p.Y + 1));
        }

        private bool Claimed(PlotCoord p) => _owned.Contains(p) || _clearing.ContainsKey(p);

        public IEnumerable<PlotCoord> PlotsForSale()
        {
            for (int y = 0; y < Rows; y++)
            for (int x = 0; x < Columns; x++)
            {
                var p = new PlotCoord(x, y);
                if (IsForSale(p)) yield return p;
            }
        }

        /// <summary>
        /// Buys a plot that must be cleared first (v0.43.8): it is claimed now (the price is paid once, by the caller), and owned
        /// when its timer runs out (<see cref="CompleteDue"/>). Nothing can be built on it until then.
        /// </summary>
        public bool BuyWithClearing(PlotCoord p, LandClearing clearing)
        {
            if (clearing == null || !clearing.Plot.Equals(p) || !IsForSale(p)) return false;
            _clearing[p] = clearing;
            _offers.Remove(p);
            Expansions++;
            PlotBought?.Invoke(p);
            Changed?.Invoke();
            return true;
        }

        /// <summary>Hands over every plot whose clearing time is up. Safe to call any number of times (each plot completes once).</summary>
        public List<LandClearing> CompleteDue(long nowUnixMs)
        {
            var done = new List<LandClearing>();
            foreach (var c in _clearing.Values)
                if (c.IsDue(nowUnixMs)) done.Add(c);
            foreach (var c in done) Finish(c);
            if (done.Count > 0) Changed?.Invoke();
            return done;
        }

        /// <summary>Finishes one clearing now (gems paid by the caller). False if the plot is not being cleared.</summary>
        public bool FinishNow(PlotCoord p)
        {
            if (!_clearing.TryGetValue(p, out var c)) return false;
            Finish(c);
            Changed?.Invoke();
            return true;
        }

        /// <summary>
        /// v0.45.2: hands over one plot whose clearing time is up, when the player taps it (<see cref="PlotState.ClearingCompleted"/>
        /// waits for this). False while the timer still runs or if the plot is not being cleared.
        /// </summary>
        public bool Collect(PlotCoord p, long nowUnixMs)
        {
            if (!_clearing.TryGetValue(p, out var c) || !c.IsDue(nowUnixMs)) return false;
            Finish(c);
            Changed?.Invoke();
            return true;
        }

        /// <summary>Plots whose clearing time is up, waiting to be tapped (v0.45.2).</summary>
        public IEnumerable<PlotCoord> ReadyToCollect(long nowUnixMs)
        {
            foreach (var c in _clearing.Values)
                if (c.IsDue(nowUnixMs)) yield return c.Plot;
        }

        private void Finish(LandClearing c)
        {
            _clearing.Remove(c.Plot);
            _owned.Add(c.Plot);
            ClearingFinished?.Invoke(c);
        }

        /// <summary>Restores the plots being cleared (load). Plots already owned or off the map are skipped.</summary>
        public void RestoreClearings(IEnumerable<LandClearing> clearings)
        {
            _clearing.Clear();
            if (clearings != null)
                foreach (var c in clearings)
                    if (c != null && IsValid(c.Plot) && !_owned.Contains(c.Plot)) _clearing[c.Plot] = c;
            Changed?.Invoke();
        }

        /// <summary>Marks a plot as owned. Costs are checked and paid by the caller.</summary>
        public bool Buy(PlotCoord p)
        {
            if (!IsForSale(p)) return false;
            _owned.Add(p);
            PlotBought?.Invoke(p);
            Changed?.Invoke();
            return true;
        }

        /// <summary>
        /// Land for a town without land data (new game or a save from before land existed): the start area plus every
        /// plot that already has a building on it, so nobody loses a building.
        /// </summary>
        public void InitializeDefault(IEnumerable<GridCoord> occupiedCells)
        {
            _owned.Clear();
            for (int y = StartMin.Y; y <= StartMax.Y; y++)
            for (int x = StartMin.X; x <= StartMax.X; x++)
            {
                var p = new PlotCoord(x, y);
                if (IsValid(p)) _owned.Add(p);
            }

            if (occupiedCells != null)
                foreach (var cell in occupiedCells)
                {
                    var p = PlotOf(cell);
                    if (IsValid(p)) _owned.Add(p);
                }

            Changed?.Invoke();
        }

        public void Restore(IEnumerable<PlotCoord> owned)
        {
            _owned.Clear();
            foreach (var p in owned)
                if (IsValid(p)) _owned.Add(p);
            Changed?.Invoke();
        }

        /// <summary>
        /// Save conversion (v0.43.4, plots went from 6 to 3 cells): the plots of this size that lie wholly inside land owned
        /// as plots of <paramref name="oldSize"/>. When the old size is a multiple of the new one, nothing is gained or lost.
        /// </summary>
        public List<PlotCoord> PlotsInside(IEnumerable<PlotCoord> oldOwned, int oldSize)
        {
            oldSize = Math.Max(1, oldSize);
            var cells = new HashSet<GridCoord>();
            foreach (var o in oldOwned)
                for (int dx = 0; dx < oldSize; dx++)
                for (int dy = 0; dy < oldSize; dy++)
                    cells.Add(new GridCoord(Bounds.MinX + o.X * oldSize + dx, Bounds.MinY + o.Y * oldSize + dy));

            var result = new List<PlotCoord>();
            for (int y = 0; y < Rows; y++)
            for (int x = 0; x < Columns; x++)
            {
                var p = new PlotCoord(x, y);
                var origin = PlotOrigin(p);
                var size = PlotCells(p);
                bool all = size.X > 0 && size.Y > 0;
                for (int dx = 0; dx < size.X && all; dx++)
                for (int dy = 0; dy < size.Y && all; dy++)
                    all = cells.Contains(new GridCoord(origin.X + dx, origin.Y + dy));
                if (all) result.Add(p);
            }

            return result;
        }

        private static int FloorDiv(int a, int b) => a >= 0 ? a / b : -((-a + b - 1) / b);
    }
}
