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
        private Tile[] _edgeTiles;

        public event Action<string> Notification;
        public event Action Modified;
        /// <summary>Locked land was tapped (the plot it belongs to).</summary>
        public event Action<PlotCoord> PlotTapped;
        public event Action<PlotCoord> Bought;
        public event Action Failed;
        /// <summary>A plot being cleared was tapped (v0.43.8): show its time left and the finish-now offer.</summary>
        public event Action<LandClearing> ClearingTapped;
        /// <summary>A plot finished clearing (its timer ran out, or finished with gems): the XP it gave.</summary>
        public event Action<LandClearing, int> ClearingCompleted;

        public LandPlots Land => _land;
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
            CompleteDue(); // time that passed while the game was closed counts
        }

        private void Update()
        {
            if (_land == null || _land.Clearings.Count == 0 || Time.unscaledTime < _nextCheck) return;
            _nextCheck = Time.unscaledTime + 0.5f;
            CompleteDue();
        }

        // ------------------------------------------------------------------ Clearing (v0.43.8)

        /// <summary>How long clearing this plot would take if bought now (frozen once bought).</summary>
        public long ClearingDurationFor(PlotCoord plot) => Rules.DurationMs(_progress != null ? _progress.Level : 1, DifficultyOf(plot));

        public PlotDifficulty DifficultyOf(PlotCoord plot) => Rules.DifficultyFor(plot, _land.Ring(plot));

        public int GemCostToFinish(PlotCoord plot) =>
            _land.TryGetClearing(plot, out var c) ? Rules.GemCost(c.RemainingMs(NowUnixMs)) : 0;

        /// <summary>Hands over every plot whose time is up (XP once per plot) and saves.</summary>
        public void CompleteDue()
        {
            if (_land == null) return;
            var done = _land.CompleteDue(NowUnixMs);
            foreach (var c in done) Reward(c);
            if (done.Count > 0) Modified?.Invoke();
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

        public LandTier TierFor(PlotCoord plot) => _content.LandTierForRing(_land.Ring(plot));

        public bool IsLevelReached(PlotCoord plot)
        {
            var tier = TierFor(plot);
            return tier == null || _progress.IsUnlocked(tier.unlockLevel);
        }

        public bool CanAfford(PlotCoord plot)
        {
            var tier = TierFor(plot);
            if (tier == null) return false;
            if (!_wallet.CanAffordCoins(tier.coins)) return false;
            foreach (var m in tier.materials)
                if (m.material != null && _inventory.Count(m.material.Id) < m.amount) return false;
            return true;
        }

        public int Have(MaterialDefinition material) => material != null ? _inventory.Count(material.Id) : 0;

        public bool HasCoins(int coins) => _wallet.CanAffordCoins(coins);

        // ------------------------------------------------------------------ Commands

        public bool TryBuy(PlotCoord plot)
        {
            var tier = TierFor(plot);
            if (tier == null || !_land.IsForSale(plot)) return false;
            if (!IsLevelReached(plot))
            {
                Notification?.Invoke($"This land opens at level {tier.unlockLevel}.");
                Failed?.Invoke();
                return false;
            }

            if (!CanAfford(plot))
            {
                Notification?.Invoke("Not enough coins or materials for this land yet.");
                Failed?.Invoke();
                return false;
            }

            _wallet.TrySpendCoins(tier.coins);
            foreach (var m in tier.materials)
                if (m.material != null) _inventory.TryRemove(m.material.Id, m.amount);
            // v0.43.8: bought land is cleared first; the time is frozen now (levelling up later doesn't change it).
            var clearing = new LandClearing(plot, DifficultyOf(plot), _progress != null ? _progress.Level : 1, ClearingDurationFor(plot), NowUnixMs);
            _land.BuyWithClearing(plot, clearing);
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
