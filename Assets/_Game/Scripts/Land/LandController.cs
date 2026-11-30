using System;
using System.Collections.Generic;
using TownBuilder.Domain;
using UnityEngine;
using UnityEngine.Tilemaps;

namespace TownBuilder
{
    /// <summary>
    /// Land expansion in the Town scene: darkens land the player doesn't own, puts a "for sale" sign on every plot that
    /// can be bought, opens the land panel when locked ground is tapped, and handles buying (coins + materials).
    /// Rules live in <see cref="LandPlots"/>; prices in <see cref="GameContent"/> (Land).
    /// </summary>
    public sealed class LandController : MonoBehaviour
    {
        [SerializeField] private IsoGrid grid;
        [SerializeField] private PlacementSystem placement;
        [Tooltip("Overlay tilemap that darkens land the player doesn't own.")]
        [SerializeField] private Tilemap lockedTilemap;
        [SerializeField] private TileBase lockedTile;
        [SerializeField] private Sprite saleSign;
        [SerializeField] private Transform signsRoot;
        [Tooltip("Dashed plot outlines, shown while a building is being placed or moved (edit mode).")]
        [SerializeField] private Tilemap plotGridTilemap;
        [Tooltip("16 cell pictures of dashed edges, index = edges drawn: 1 = -X, 2 = -Y, 4 = +X, 8 = +Y.")]
        [SerializeField] private Sprite[] plotEdgeSprites = new Sprite[16];

        private readonly List<GameObject> _signs = new List<GameObject>();
        private LandPlots _land;
        private Inventory _inventory;
        private Wallet _wallet;
        private PlayerProgress _progress;
        private GameContent _content;
        private IClock _clock;
        private ClearingRules _rules;
        private float _nextCheck;
        private readonly HashSet<PlotCoord> _announcedReady = new HashSet<PlotCoord>();
        private Tile[] _edgeTiles;

        public event Action<string> Notification;
        public event Action Modified;
        /// <summary>Locked land was tapped (the plot it belongs to).</summary>
        public event Action<PlotCoord> PlotTapped;
        public event Action<PlotCoord> Bought;
        public event Action Failed;
        /// <summary>A plot being cleared was tapped (v0.43.8): show its time left and the finish-now offer.</summary>
        public event Action<LandClearing> ClearingTapped;
        /// <summary>A plot was handed over (tapped when ready, or finished with gems): the XP it gave.</summary>
        public event Action<LandClearing, int> ClearingCompleted;
        /// <summary>v0.45.2: a plot's clearing time ran out; it now waits to be tapped.</summary>
        public event Action<PlotCoord> ClearingReady;

        public LandPlots Land => _land;
        public GameContent Content => _content;
        public ClearingRules Rules => _rules ??= (_content != null ? _content.LandClearing.ToRules() : ClearingRules.Default);
        public long NowUnixMs => _clock != null ? _clock.UtcNowUnixMs : DateTimeOffset.UtcNow.ToUnixTimeMilliseconds();

        public void Initialize(LandPlots land, Inventory inventory, Wallet wallet, PlayerProgress progress, GameContent content, IClock clock = null)
        {
            Unsubscribe();
            _land = land;
            _inventory = inventory;
            _wallet = wallet;
            _progress = progress;
            _content = content;
            _clock = clock;
            _rules = null;
            _land.Changed += Repaint;
            if (placement != null)
            {
                placement.GroundTapped += OnGroundTapped;
                placement.StateChanged += UpdatePlotGrid;
            }

            Repaint();
            PaintPlotGrid();
            UpdatePlotGrid();
            _announcedReady.Clear();
            CheckReady(); // time that passed while the game was closed counts: those plots wait to be tapped
            AssignPrices();
        }

        private void Update()
        {
            if (_land == null || _land.Clearings.Count == 0 || Time.unscaledTime < _nextCheck) return;
            _nextCheck = Time.unscaledTime + 0.5f;
            CheckReady();
        }

        // ------------------------------------------------------------------ Clearing (v0.43.8)

        /// <summary>How long clearing this plot would take if bought now (frozen once bought).</summary>
        public long ClearingDurationFor(PlotCoord plot) => Rules.DurationMs(_progress != null ? _progress.Level : 1, DifficultyOf(plot));

        public PlotDifficulty DifficultyOf(PlotCoord plot) => Rules.DifficultyFor(plot, _land.Ring(plot));

        public int GemCostToFinish(PlotCoord plot) =>
            _land.TryGetClearing(plot, out var c) ? Rules.GemCost(c.RemainingMs(NowUnixMs)) : 0;

        /// <summary>v0.45.2: announces plots whose time just ran out (once each). They are handed over only when tapped.</summary>
        public void CheckReady()
        {
            if (_land == null) return;
            foreach (var plot in _land.ReadyToCollect(NowUnixMs))
                if (_announcedReady.Add(plot)) ClearingReady?.Invoke(plot);
        }

        /// <summary>True when a plot's clearing time is up and it waits to be tapped.</summary>
        public bool IsReadyToCollect(PlotCoord plot) => _land != null && _land.StateOf(plot, NowUnixMs) == PlotState.ClearingCompleted;

        /// <summary>v0.45.2: the player tapped a ready plot: it is handed over (dust, XP) and saved. False if it is not ready.</summary>
        public bool Collect(PlotCoord plot)
        {
            if (_land == null || !_land.TryGetClearing(plot, out var c) || !_land.Collect(plot, NowUnixMs)) return false;
            _announcedReady.Remove(plot);
            Reward(c);
            AssignPrices();
            Modified?.Invoke();
            return true;
        }

        /// <summary>Hands over every plot whose time is up (XP once per plot) and saves. Tools and tests only: in play, ready plots wait to be tapped.</summary>
        public void CompleteDue()
        {
            if (_land == null) return;
            var done = _land.CompleteDue(NowUnixMs);
            foreach (var c in done) Reward(c);
            if (done.Count > 0)
            {
                AssignPrices();
                Modified?.Invoke();
            }
        }

        /// <summary>Finishes a clearing now for gems.</summary>
        public bool FinishWithGems(PlotCoord plot)
        {
            if (!_land.TryGetClearing(plot, out var c)) return false;
            int cost = Rules.GemCost(c.RemainingMs(NowUnixMs));
            if (cost > 0 && !_wallet.TrySpendGems(cost))
            {
                Notification?.Invoke($"You need {cost} gems.");
                Failed?.Invoke();
                return false;
            }

            if (!_land.FinishNow(plot)) return false;
            Reward(c);
            Modified?.Invoke();
            return true;
        }

        private void Reward(LandClearing c)
        {
            var tier = TierFor(c.Plot);
            int xp = tier != null ? tier.clearXp : 0;
            if (xp > 0) _progress?.AddXp(xp);
            Notification?.Invoke(xp > 0 ? $"The land is cleared!   +{xp} XP" : "The land is cleared!");
            ClearingCompleted?.Invoke(c, xp);
        }

        private void OnDestroy() => Unsubscribe();

        private void Unsubscribe()
        {
            if (_land != null) _land.Changed -= Repaint;
            if (placement != null)
            {
                placement.GroundTapped -= OnGroundTapped;
                placement.StateChanged -= UpdatePlotGrid;
            }
        }

        // ------------------------------------------------------------------ Queries

        /// <summary>Ring tier of a plot: only its clearing XP is used now (v0.44.3: prices come from the expansion table).</summary>
        public LandTier TierFor(PlotCoord plot) => _content.LandTierForRing(_land.Ring(plot));

        private ExpansionTable _table;
        private Func<int> _population;

        public ExpansionTable Table => _table ??= _content.LandExpansion.ToTable();

        /// <summary>Town population for the requirement check (v0.44.3; without it population isn't checked).</summary>
        public void SetPopulation(Func<int> population) => _population = population;

        public int Population => _population != null ? _population() : int.MaxValue;

        /// <summary>
        /// What a plot needs: its frozen price when it has one, otherwise a fixed per-plot price from the settings, otherwise the
        /// table at the player's level now.
        /// </summary>
        public ExpansionRequirement RequirementFor(PlotCoord plot)
        {
            if (_land.TryGetOffer(plot, out var offered)) return offered;
            return NewPrice(plot);
        }

        private ExpansionRequirement NewPrice(PlotCoord plot) =>
            _content.LandExpansion.TryGetOverride(plot, out var fixedPrice) ? fixedPrice : Table.For(_progress != null ? _progress.Level : 1);

        /// <summary>Freezes the price of every plot newly for sale (on start and whenever the land changes).</summary>
        private void AssignPrices()
        {
            if (_land == null || _content == null) return;
            if (_land.AssignOffers(NewPrice) > 0) Modified?.Invoke();
        }

        public bool IsLevelReached(PlotCoord plot) => _progress == null || _progress.Level >= Table.UnlockLevel;

        public bool HasPopulation(PlotCoord plot) => Population >= RequirementFor(plot).Population;

        public int Have(string itemId) => _inventory != null ? _inventory.Count(itemId) : 0;

        public bool CanAfford(PlotCoord plot)
        {
            var r = RequirementFor(plot);
            if (!_wallet.CanAffordCoins(r.Coins)) return false;
            foreach (var (id, amount) in r.Tools())
                if (amount > 0 && Have(id) < amount) return false;
            return true;
        }

        public int Have(MaterialDefinition material) => material != null ? _inventory.Count(material.Id) : 0;

        // ------------------------------------------------------------------ Missing tools (v0.44.4)

        /// <summary>How many of a tool are still missing for a plot (0 = enough).</summary>
        public int Missing(PlotCoord plot, string toolId)
        {
            foreach (var (id, amount) in RequirementFor(plot).Tools())
                if (id == toolId) return Math.Max(0, amount - Have(id));
            return 0;
        }

        public MaterialDefinition Tool(string toolId) =>
            _content != null && _content.TryGetItem(toolId, out var item) ? item as MaterialDefinition : null;

        /// <summary>Gems to buy exactly the missing tools of one kind (0 when none are missing or it can't be bought).</summary>
        public long GemCostForMissing(PlotCoord plot, string toolId) => MaterialReward.GemCost(Tool(toolId), Missing(plot, toolId));

        /// <summary>
        /// Buys exactly the missing tools of one kind with gems (never more). Checks the price, the gems and the barn space first;
        /// gems are only taken when the tools fit. Population can't be bought.
        /// </summary>
        public bool BuyMissingTools(PlotCoord plot, string toolId)
        {
            var tool = Tool(toolId);
            int missing = Missing(plot, toolId);
            long gems = MaterialReward.GemCost(tool, missing);
            if (tool == null || missing <= 0 || gems <= 0) return false;
            if (!_inventory.CanAdd(missing))
            {
                Notification?.Invoke("The barn is full. Make room first.");
                Failed?.Invoke();
                return false;
            }

            if (!_wallet.TrySpendGems(gems))
            {
                Notification?.Invoke($"You need {gems} gems.");
                Failed?.Invoke();
                return false;
            }

            _inventory.TryAdd(toolId, missing);
            Notification?.Invoke($"+{missing} {tool.DisplayName}");
            Modified?.Invoke();
            return true;
        }

        public bool HasCoins(long coins) => _wallet.CanAffordCoins(coins);

        public long Coins => _wallet != null ? _wallet.Coins : 0;

        // ------------------------------------------------------------------ Commands

        public bool TryBuy(PlotCoord plot)
        {
            if (_land == null || !_land.IsForSale(plot)) return false;
            if (!IsLevelReached(plot))
            {
                Notification?.Invoke($"Land opens at level {Table.UnlockLevel}.");
                Failed?.Invoke();
                return false;
            }

            var r = RequirementFor(plot);
            if (!HasPopulation(plot))
            {
                Notification?.Invoke($"You need {r.Population:N0} people in town. Build more houses!");
                Failed?.Invoke();
                return false;
            }

            if (!CanAfford(plot))
            {
                Notification?.Invoke("Not enough coins or tools for this land yet.");
                Failed?.Invoke();
                return false;
            }

            // Everything checked: pay coins and tools (population is only a requirement), all at once.
            if (!_wallet.TrySpendCoins(r.Coins)) return false;
            foreach (var (id, amount) in r.Tools())
                if (amount > 0) _inventory.TryRemove(id, amount);

            // v0.43.8: bought land is cleared first; the time is frozen now (levelling up later doesn't change it).
            var clearing = new LandClearing(plot, DifficultyOf(plot), _progress != null ? _progress.Level : 1, ClearingDurationFor(plot), NowUnixMs);
            _land.BuyWithClearing(plot, clearing);
            AssignPrices(); // the plots that just came up for sale get their price now
            Notification?.Invoke($"Clearing the land... ready in {ClearingRules.Format(clearing.DurationMs)}");
            Bought?.Invoke(plot);
            Modified?.Invoke();
            return true;
        }

        // ------------------------------------------------------------------ Visuals

        private void OnGroundTapped(GridCoord cell)
        {
            if (_land == null || !_land.Bounds.Contains(cell) || _land.IsCellUnlocked(cell)) return;
            var plot = _land.PlotOf(cell);
            if (_land.TryGetClearing(plot, out var clearing))
            {
                if (Collect(plot)) return; // v0.45.2: time is up: tapping hands it over
                ClearingTapped?.Invoke(clearing);
                return;
            }

            if (!_land.IsForSale(plot))
            {
                Notification?.Invoke("Buy the land next to it first.");
                return;
            }

            PlotTapped?.Invoke(plot);
        }

        /// <summary>Darkens unowned cells and places a sign on each plot for sale.</summary>
        public void Repaint()
        {
            if (_land == null) return;
            if (lockedTilemap != null)
            {
                lockedTilemap.ClearAllTiles();
                var b = _land.Bounds;
                for (int x = b.MinX; x < b.MaxX; x++)
                for (int y = b.MinY; y < b.MaxY; y++)
                {
                    var cell = new GridCoord(x, y);
                    if (!_land.IsCellUnlocked(cell)) lockedTilemap.SetTile(new Vector3Int(x, y, 0), lockedTile);
                }
            }

            foreach (var s in _signs)
                if (s != null) DestroySafe(s);
            _signs.Clear();
            if (saleSign == null || grid == null)
            {
                PaintPlotGrid();
                return;
            }

            foreach (var plot in _land.PlotsForSale())
            {
                var origin = _land.PlotOrigin(plot);
                var cells = _land.PlotCells(plot);
                var centre = new GridCoord(origin.X + cells.X / 2, origin.Y + cells.Y / 2);
                var go = new GameObject($"ForSale_{plot.Id}");
                go.transform.SetParent(signsRoot != null ? signsRoot : transform, false);
                var world = grid.CellCenterWorld(centre);
                go.transform.position = new Vector3(world.x, world.y, 0f);
                var sr = go.AddComponent<SpriteRenderer>();
                sr.sprite = saleSign;
                sr.sortingLayerName = SortingLayers.Objects;
                sr.spriteSortPoint = SpriteSortPoint.Pivot;
                _signs.Add(go);
            }

            PaintPlotGrid(); // only land not bought yet is outlined
        }

        public int SignCount => _signs.Count;

        // ------------------------------------------------------------------ Plot outlines (edit mode)

        /// <summary>Whether the outline tilemap has a picture on <paramref name="cell"/> (tests).</summary>
        public bool PlotGridHasTile(GridCoord cell) => plotGridTilemap != null && plotGridTilemap.HasTile(new Vector3Int(cell.X, cell.Y, 0));

        /// <summary>True while the dashed plot outlines show (a building is being placed or moved).</summary>
        public bool PlotGridVisible => plotGridTilemap != null && plotGridTilemap.gameObject.activeSelf;

        /// <summary>The edges a cell draws: its low sides on plot boundaries, plus the far sides at the map edge (each line once).</summary>
        public static int EdgeMask(GridCoord cell, GridRect bounds, int plotSize)
        {
            int mask = 0;
            if ((cell.X - bounds.MinX) % plotSize == 0) mask |= 1;
            if ((cell.Y - bounds.MinY) % plotSize == 0) mask |= 2;
            if (cell.X == bounds.MaxX - 1) mask |= 4;
            if (cell.Y == bounds.MaxY - 1) mask |= 8;
            return mask;
        }

        /// <summary>
        /// The edges a cell draws when only land not bought yet is outlined (v0.43.5): a border shows when the cell on either
        /// side of it is locked, so owned land has no lines and the edge between owned and locked land still shows.
        /// </summary>
        public static int EdgeMask(GridCoord cell, GridRect bounds, int plotSize, Func<GridCoord, bool> isLocked)
        {
            int mask = EdgeMask(cell, bounds, plotSize);
            if (mask == 0 || isLocked == null) return mask;
            bool Locked(GridCoord c) => bounds.Contains(c) && isLocked(c);
            bool here = Locked(cell);
            if ((mask & 1) != 0 && !here && !Locked(new GridCoord(cell.X - 1, cell.Y))) mask &= ~1;
            if ((mask & 2) != 0 && !here && !Locked(new GridCoord(cell.X, cell.Y - 1))) mask &= ~2;
            if ((mask & 4) != 0 && !here) mask &= ~4; // map edge: nothing beyond it
            if ((mask & 8) != 0 && !here) mask &= ~8;
            return mask;
        }

        private void PaintPlotGrid()
        {
            if (plotGridTilemap == null || _land == null || plotEdgeSprites == null || plotEdgeSprites.Length < 16) return;
            if (_edgeTiles == null)
            {
                _edgeTiles = new Tile[16];
                for (int m = 1; m < 16; m++)
                {
                    if (plotEdgeSprites[m] == null) continue;
                    _edgeTiles[m] = ScriptableObject.CreateInstance<Tile>();
                    _edgeTiles[m].sprite = plotEdgeSprites[m];
                    _edgeTiles[m].colliderType = Tile.ColliderType.None;
                }
            }

            plotGridTilemap.ClearAllTiles();
            var b = _land.Bounds;
            for (int x = b.MinX; x < b.MaxX; x++)
            for (int y = b.MinY; y < b.MaxY; y++)
            {
                int m = EdgeMask(new GridCoord(x, y), b, _land.PlotSize, c => !_land.IsCellUnlocked(c) && !_land.IsReserved(_land.PlotOf(c)));
                if (m != 0 && _edgeTiles[m] != null) plotGridTilemap.SetTile(new Vector3Int(x, y, 0), _edgeTiles[m]);
            }
        }

        private void UpdatePlotGrid()
        {
            if (plotGridTilemap == null) return;
            bool editing = placement != null && (placement.CurrentMode == PlacementSystem.Mode.PlacingNew || placement.CurrentMode == PlacementSystem.Mode.Moving);
            if (plotGridTilemap.gameObject.activeSelf != editing) plotGridTilemap.gameObject.SetActive(editing);
        }

        /// <summary>Editor previews: shows or hides the plot outlines.</summary>
        public void PreviewPlotGrid(bool show)
        {
            PaintPlotGrid();
            if (plotGridTilemap != null) plotGridTilemap.gameObject.SetActive(show);
        }

        /// <summary>Editor previews: draws the overlay and signs for <paramref name="land"/> without any gameplay hooks.</summary>
        public void PreviewPaint(LandPlots land)
        {
            _land = land;
            Repaint();
        }

        private static void DestroySafe(GameObject go)
        {
            if (Application.isPlaying) Destroy(go);
            else DestroyImmediate(go);
        }
    }
}
