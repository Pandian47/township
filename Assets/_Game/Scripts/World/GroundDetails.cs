using System.Collections.Generic;
using TownBuilder.Domain;
using UnityEngine;
using UnityEngine.Tilemaps;

namespace TownBuilder
{
    /// <summary>
    /// Small things lying on the grass (v0.43.2): pebbles, the odd mossy rock, flower clumps and bare dirt patches, scattered over
    /// the map in a fixed pattern (the same every time the game starts). Purely cosmetic:
    /// * only on plain grass: hidden where a road, water, rail, field or painted ground style is, and under buildings;
    /// * they come back when the building is moved or removed;
    /// * flowers only in spring and summer, dirt patches not under winter snow.
    /// They lie flat on the ground (Ground sorting layer, above the grass), so buildings, people and the locked-land shading are
    /// drawn over them. Visibility is re-checked twice a second.
    /// </summary>
    public sealed class GroundDetails : MonoBehaviour
    {
        public enum Kind { Pebbles, Rock, Flowers, Dirt }

        [SerializeField] private TownSceneController scene;
        [SerializeField] private Tilemap groundTilemap;
        [Tooltip("Tilemaps whose cells never show details (roads, water, rails, fields).")]
        [SerializeField] private Tilemap[] coveringTilemaps = new Tilemap[0];
        [SerializeField] private Sprite[] pebbles = new Sprite[0];
        [SerializeField] private Sprite[] rocks = new Sprite[0];
        [SerializeField] private Sprite[] flowers = new Sprite[0];
        [SerializeField] private Sprite[] dirtPatches = new Sprite[0];
        [Tooltip("Chance per grass cell of each kind (the rest stay plain).")]
        [SerializeField, Range(0f, 1f)] private float pebbleChance = 0.16f;
        [SerializeField, Range(0f, 1f)] private float rockChance = 0.015f;
        [SerializeField, Range(0f, 1f)] private float flowerChance = 0.06f;
        [SerializeField, Range(0f, 1f)] private float dirtChance = 0.02f;
        [Tooltip("Changes the pattern.")]
        [SerializeField] private int seed = 2611;
        [Tooltip("How far (in cells) a detail may sit from its cell's centre.")]
        [SerializeField, Range(0f, 0.45f)] private float jitter = 0.22f;

        private sealed class Detail
        {
            public GridCoord Cell;
            public Kind Kind;
            public SpriteRenderer Renderer;
        }

        private readonly List<Detail> _details = new List<Detail>();
        private float _nextCheck;
        private bool _built;

        public int Count => _details.Count;

        public int VisibleCount
        {
            get
            {
                int n = 0;
                foreach (var d in _details) if (d.Renderer.enabled) n++;
                return n;
            }
        }

        /// <summary>Cells that hold a detail, with its kind and whether it shows (tests).</summary>
        public IEnumerable<(GridCoord cell, Kind kind, bool visible)> All()
        {
            foreach (var d in _details) yield return (d.Cell, d.Kind, d.Renderer.enabled);
        }

        private void Update()
        {
            if (!_built)
            {
                if (scene == null || !scene.IsReady) return;
                Build();
            }

            if (Time.unscaledTime < _nextCheck) return;
            _nextCheck = Time.unscaledTime + 0.5f;
            Refresh();
        }

        /// <summary>Places the details (once). Also used by the editor preview.</summary>
        public void Build()
        {
            if (_built || groundTilemap == null) return;
            _built = true;
            var grid = groundTilemap.layoutGrid;
            var b = groundTilemap.cellBounds;
            for (int x = b.xMin; x < b.xMax; x++)
            for (int y = b.yMin; y < b.yMax; y++)
            {
                if (!groundTilemap.HasTile(new Vector3Int(x, y, 0))) continue;
                uint h = Hash(x, y, seed);
                float roll = Unit(h);
                Kind kind;
                Sprite[] pool;
                if (roll < dirtChance) { kind = Kind.Dirt; pool = dirtPatches; }
                else if (roll < dirtChance + rockChance) { kind = Kind.Rock; pool = rocks; }
                else if (roll < dirtChance + rockChance + flowerChance) { kind = Kind.Flowers; pool = flowers; }
                else if (roll < dirtChance + rockChance + flowerChance + pebbleChance) { kind = Kind.Pebbles; pool = pebbles; }
                else continue;
                if (pool == null || pool.Length == 0) continue;

                uint h2 = Hash(x, y, seed + 17), h3 = Hash(x, y, seed + 31), h4 = Hash(x, y, seed + 53);
                var centre = grid.GetCellCenterWorld(new Vector3Int(x, y, 0));
                var axisX = grid.CellToWorld(new Vector3Int(1, 0, 0)) - grid.CellToWorld(Vector3Int.zero);
                var axisY = grid.CellToWorld(new Vector3Int(0, 1, 0)) - grid.CellToWorld(Vector3Int.zero);
                var pos = centre + axisX * ((Unit(h2) - 0.5f) * 2f * jitter) + axisY * ((Unit(h3) - 0.5f) * 2f * jitter);

                var go = new GameObject($"{kind}_{x}_{y}");
                go.transform.SetParent(transform, false);
                go.transform.position = new Vector3(pos.x, pos.y, 0f);
                var sr = go.AddComponent<SpriteRenderer>();
                sr.sprite = pool[(int)(h4 % (uint)pool.Length)];
                sr.flipX = (h4 & 0x100) != 0;
                sr.sortingLayerName = SortingLayers.Ground;
                sr.sortingOrder = 1; // over the grass; roads, water and fields hide them anyway
                _details.Add(new Detail { Cell = new GridCoord(x, y), Kind = kind, Renderer = sr });
            }

            Refresh();
        }

        /// <summary>Shows each detail only where its cell is plain, empty grass, and the season allows it.</summary>
        public void Refresh() => Refresh(null);

        /// <param name="occupied">Editor previews: which cells hold a building (the game asks the town).</param>
        public void Refresh(System.Func<GridCoord, bool> occupied)
        {
            var town = scene != null ? scene.Town : null;
            var season = scene != null && scene.Seasons != null ? scene.Seasons.Current : Season.Spring;
            foreach (var d in _details)
            {
                bool built = occupied != null ? occupied(d.Cell) : town != null && town.TryGetAt(d.Cell, out _);
                bool show = SeasonAllows(d.Kind, season) && IsPlainGrass(d.Cell) && !built;
                if (d.Renderer.enabled != show) d.Renderer.enabled = show;
            }
        }

        public static bool SeasonAllows(Kind kind, Season season) =>
            kind == Kind.Flowers ? season == Season.Spring || season == Season.Summer
            : kind != Kind.Dirt || season != Season.Winter;

        private bool IsPlainGrass(GridCoord c)
        {
            var v = new Vector3Int(c.X, c.Y, 0);
            if (!(groundTilemap.GetTile(v) is PatternTile)) return false; // a painted ground style, or no grass art
            foreach (var t in coveringTilemaps)
                if (t != null && t.HasTile(v)) return false;
            return true;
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
        public void EditorConfigure(TownSceneController sceneController, Tilemap ground, Tilemap[] covering,
            Sprite[] pebbleSprites, Sprite[] rockSprites, Sprite[] flowerSprites, Sprite[] dirtSprites)
        {
            scene = sceneController;
            groundTilemap = ground;
            coveringTilemaps = covering;
            pebbles = pebbleSprites;
            rocks = rockSprites;
            flowers = flowerSprites;
            dirtPatches = dirtSprites;
        }
#endif
    }
}
