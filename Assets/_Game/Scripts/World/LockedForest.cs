using System;
using System.Collections.Generic;
using TownBuilder.Domain;
using UnityEngine;
using UnityEngine.Tilemaps;

namespace TownBuilder
{
    /// <summary>
    /// Wild forest on land not bought yet (v0.43.6): trees, pines, bushes, stumps, rocks and the odd pond, one thing per cell
    /// (plus some undergrowth) in a fixed pattern. Buying a plot clears its forest; the pictures follow the seasons.
    /// Purely cosmetic: nothing is saved, nothing blocks taps (tapping locked land still opens the land window).
    /// Not on roads, water, rails or fields, under landmark buildings, or on the cell of a "for sale" sign.
    /// Everything stands on the Objects layer and sorts by its foot, like buildings; ponds lie flat on the ground.
    /// </summary>
    public sealed class LockedForest : MonoBehaviour
    {
        public enum Kind { RoundTreeA, RoundTreeB, PineA, PineB, BushA, BushB, Stump, Rock, Pond }

        /// <summary>One kind's pictures in Season order (Spring, Summer, Autumn, Winter).</summary>
        [Serializable]
        public sealed class KindSprites
        {
            public Kind kind;
            public Sprite[] seasons = new Sprite[4];
        }

        [SerializeField] private TownSceneController scene;
        [SerializeField] private LandController landController;
        [SerializeField] private Tilemap groundTilemap;
        [Tooltip("Cells with a tile here stay clear (roads, water, rails, fields).")]
        [SerializeField] private Tilemap[] coveringTilemaps = new Tilemap[0];
        [SerializeField] private KindSprites[] sprites = new KindSprites[0];
        [Tooltip("Share of locked cells left open (no tree, bush...).")]
        [SerializeField, Range(0f, 1f)] private float emptyShare = 0.12f;
        [Tooltip("Chance of extra undergrowth (a bush, stump or rock) beside a cell's main thing.")]
        [SerializeField, Range(0f, 1f)] private float undergrowthChance = 0.3f;
        [SerializeField] private int seed = 4177;

        private sealed class Item
        {
            public GridCoord Cell;
            public Kind Kind;
            public SpriteRenderer Renderer;
        }

        private readonly List<Item> _items = new List<Item>();
        private readonly HashSet<GridCoord> _signCells = new HashSet<GridCoord>();
        private Dictionary<Kind, Sprite[]> _byKind;
        private LandPlots _land;
        private Season _season;
        private bool _built;

        public int Count => _items.Count;

        public int VisibleCount
        {
            get
            {
                int n = 0;
                foreach (var i in _items) if (i.Renderer.enabled) n++;
                return n;
            }
        }

        /// <summary>Whether the forest shows anything on <paramref name="cell"/> (tests).</summary>
        public bool HasForestAt(GridCoord cell)
        {
            foreach (var i in _items)
                if (i.Renderer.enabled && i.Cell.Equals(cell)) return true;
            return false;
        }

        private void Update()
        {
            if (_built) return;
            if (scene == null || !scene.IsReady || landController == null || landController.Land == null) return;
            Build(landController.Land, scene.Town, scene.Seasons);
        }

        private void OnDestroy()
        {
            if (_land != null) _land.Changed -= Refresh;
            if (scene != null && scene.Seasons != null) scene.Seasons.Changed -= OnSeasonChanged;
        }

        /// <summary>Plants the forest (once) and shows it on locked land. Also used by the editor preview.</summary>
        public void Build(LandPlots land, Town town, SeasonController seasons)
        {
            if (_built || land == null || groundTilemap == null) return;
            _built = true;
            _land = land;
            _land.Changed += Refresh;
            if (seasons != null) seasons.Changed += OnSeasonChanged;
            _season = seasons != null ? seasons.Current : Season.Spring;
            _byKind = new Dictionary<Kind, Sprite[]>();
            foreach (var k in sprites)
                if (k != null && k.seasons != null) _byKind[k.kind] = k.seasons;

            var grid = groundTilemap.layoutGrid;
            var axisX = grid.CellToWorld(new Vector3Int(1, 0, 0)) - grid.CellToWorld(Vector3Int.zero);
            var axisY = grid.CellToWorld(new Vector3Int(0, 1, 0)) - grid.CellToWorld(Vector3Int.zero);
            var b = land.Bounds;
            for (int x = b.MinX; x < b.MaxX; x++)
            for (int y = b.MinY; y < b.MaxY; y++)
            {
                var cell = new GridCoord(x, y);
                if (!Plantable(cell, town)) continue;
                float roll = Unit(Hash(x, y, seed));
                if (roll < emptyShare) continue;
                var main = PickMain(Unit(Hash(x, y, seed + 7)));
                // Ponds lie in the middle of the cell; things standing up are nudged a little for a natural look.
                float j = main == Kind.Pond ? 0f : 0.22f;
                Add(cell, main, grid, axisX, axisY, j, x, y, 11);
                if (main != Kind.Pond && Unit(Hash(x, y, seed + 23)) < undergrowthChance)
                {
                    var extra = Unit(Hash(x, y, seed + 29)) < 0.6f ? (Unit(Hash(x, y, seed + 31)) < 0.5f ? Kind.BushA : Kind.BushB)
                        : Unit(Hash(x, y, seed + 37)) < 0.5f ? Kind.Stump : Kind.Rock;
                    Add(cell, extra, grid, axisX, axisY, 0.4f, x, y, 41);
                }
            }

            Refresh();
        }

        private static Kind PickMain(float r) =>
            r < 0.04f ? Kind.Pond :
            r < 0.24f ? Kind.RoundTreeA :
            r < 0.40f ? Kind.RoundTreeB :
            r < 0.54f ? Kind.PineA :
            r < 0.64f ? Kind.PineB :
            r < 0.78f ? Kind.BushA :
            r < 0.88f ? Kind.BushB :
            r < 0.94f ? Kind.Stump : Kind.Rock;

        private void Add(GridCoord cell, Kind kind, Grid grid, Vector3 axisX, Vector3 axisY, float jitter, int x, int y, int salt)
        {
            var centre = grid.GetCellCenterWorld(new Vector3Int(x, y, 0));
            float jx = (Unit(Hash(x, y, seed + salt)) - 0.5f) * 2f * jitter;
            float jy = (Unit(Hash(x, y, seed + salt + 1)) - 0.5f) * 2f * jitter;
            var pos = centre + axisX * jx + axisY * jy;
            var go = new GameObject($"{kind}_{x}_{y}");
            go.transform.SetParent(transform, false);
            go.transform.position = new Vector3(pos.x, pos.y, 0f);
            float scale = kind == Kind.Pond ? 1f : 0.9f + 0.25f * Unit(Hash(x, y, seed + salt + 2));
            go.transform.localScale = new Vector3(scale, scale, 1f);
            var sr = go.AddComponent<SpriteRenderer>();
            sr.flipX = (Hash(x, y, seed + salt + 3) & 1) != 0;
            if (kind == Kind.Pond)
            {
                sr.sortingLayerName = SortingLayers.Ground;
                sr.sortingOrder = 1; // flat on the ground, under everything standing
            }
            else
            {
                sr.sortingLayerName = SortingLayers.Objects;
                sr.spriteSortPoint = SpriteSortPoint.Pivot;
            }

            _items.Add(new Item { Cell = cell, Kind = kind, Renderer = sr });
        }

        private bool Plantable(GridCoord cell, Town town)
        {
            var v = new Vector3Int(cell.X, cell.Y, 0);
            if (!(groundTilemap.GetTile(v) is PatternTile)) return false; // grass only (not the lake's sandy shore)
            foreach (var t in coveringTilemaps)
                if (t != null && t.HasTile(v)) return false;
            return town == null || !town.TryGetAt(cell, out _);
        }

        private void OnSeasonChanged()
        {
            if (scene != null && scene.Seasons != null) _season = scene.Seasons.Current;
            Refresh();
        }

        /// <summary>Shows the forest on locked land only (and never on a for-sale sign's cell), in the current season.</summary>
        public void Refresh()
        {
            if (_land == null) return;
            _signCells.Clear();
            foreach (var plot in _land.PlotsForSale())
            {
                var o = _land.PlotOrigin(plot);
                var size = _land.PlotCells(plot);
                _signCells.Add(new GridCoord(o.X + size.X / 2, o.Y + size.Y / 2));
            }

            foreach (var i in _items)
            {
                bool show = !_land.IsCellUnlocked(i.Cell) && !_land.IsCellClearing(i.Cell) && !_signCells.Contains(i.Cell);
                if (show && _byKind != null && _byKind.TryGetValue(i.Kind, out var set) && set.Length > 0)
                {
                    var sprite = set[Mathf.Clamp((int)_season, 0, set.Length - 1)] ?? set[0];
                    if (i.Renderer.sprite != sprite) i.Renderer.sprite = sprite;
                }

                if (i.Renderer.enabled != show) i.Renderer.enabled = show;
            }
        }

        /// <summary>Editor previews: the season to draw.</summary>
        public void PreviewSeason(Season season)
        {
            _season = season;
            Refresh();
        }

        private static uint Hash(int x, int y, int s)
        {
            unchecked
            {
                uint h = (uint)(x * 73856093) ^ (uint)(y * 19349663) ^ (uint)(s * 83492791);
                h ^= h >> 13;
                h *= 0x5bd1e995;
                h ^= h >> 15;
                return h;
            }
        }

        private static float Unit(uint h) => (h & 0xFFFFFF) / (float)0x1000000;

#if UNITY_EDITOR
        public void EditorConfigure(TownSceneController sceneController, LandController land, Tilemap ground, Tilemap[] covering, KindSprites[] pictures)
        {
            scene = sceneController;
            landController = land;
            groundTilemap = ground;
            coveringTilemaps = covering;
            sprites = pictures;
        }
#endif
    }
}
