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
        private Tile[] _edgeTiles;

        public event Action<string> Notification;
        public event Action Modified;
        /// <summary>Locked land was tapped (the plot it belongs to).</summary>
        public event Action<PlotCoord> PlotTapped;
        public event Action<PlotCoord> Bought;
        public event Action Failed;

        public LandPlots Land => _land;

        public void Initialize(LandPlots land, Inventory inventory, Wallet wallet, PlayerProgress progress, GameContent content)
        {
            Unsubscribe();
            _land = land;
            _inventory = inventory;
            _wallet = wallet;
            _progress = progress;
            _content = content;
            _land.Changed += Repaint;
            if (placement != null)
            {
                placement.GroundTapped += OnGroundTapped;
                placement.StateChanged += UpdatePlotGrid;
            }

            Repaint();
            PaintPlotGrid();
            UpdatePlotGrid();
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
            _land.Buy(plot);
            Notification?.Invoke("New land! You can build there now.");
            Bought?.Invoke(plot);
            Modified?.Invoke();
            return true;
        }

        // ------------------------------------------------------------------ Visuals

        private void OnGroundTapped(GridCoord cell)
        {
            if (_land == null || !_land.Bounds.Contains(cell) || _land.IsCellUnlocked(cell)) return;
            var plot = _land.PlotOf(cell);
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
                int m = EdgeMask(new GridCoord(x, y), b, _land.PlotSize, c => !_land.IsCellUnlocked(c));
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
