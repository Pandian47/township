using System.Collections.Generic;
using TownBuilder.Domain;
using UnityEngine;
using UnityEngine.Tilemaps;

namespace TownBuilder
{
    /// <summary>
    /// v0.45.21: a wall of rocky cliffs round the land, so its edge reads as an angled box.
    /// v0.45.23: the world goes on past it so the camera never shows empty sea: outer ground (on its own tilemap, painted by
    /// the scene builder) with a cliff band <see cref="cliffRows"/> deep at the land's edge and wild trees and rocks beyond,
    /// out to <see cref="margin"/> cells. Corridors stay open where the road and railway leave the map. Plain rock in spring,
    /// summer and autumn, snow-capped in winter; the trees wear the season. Purely visual; everything depth-sorts on Objects.
    /// </summary>
    public sealed class LandCliffs : MonoBehaviour
    {
        [System.Serializable]
        public sealed class SeasonSprites
        {
            [Tooltip("In Season order: Spring, Summer, Autumn, Winter.")]
            public Sprite[] seasons = new Sprite[4];
        }

        [SerializeField] private IsoGrid grid;
        [SerializeField] private TownSceneController scene;
        [Tooltip("Road and rail tilemaps: where they reach the map's edge, the surroundings leave a corridor.")]
        [SerializeField] private Tilemap[] exitTilemaps = new Tilemap[0];
        [Tooltip("Cliff pictures without snow (variants).")]
        [SerializeField] private Sprite[] plain = new Sprite[0];
        [Tooltip("The same pictures with snow on top, in the same order (winter).")]
        [SerializeField] private Sprite[] snowy = new Sprite[0];
        [Tooltip("v0.45.23: wild trees, bushes and rocks scattered beyond the cliffs (each in Season order).")]
        [SerializeField] private SeasonSprites[] wild = new SeasonSprites[0];
        [Tooltip("How many cells out the surroundings go (enough that the camera never reaches past them).")]
        [SerializeField, Min(1)] private int margin = 28;
        [Tooltip("How many rows of cliffs stand round the land.")]
        [SerializeField, Min(1)] private int cliffRows = 3;
        [Tooltip("Share of the outer cells beyond the cliffs that get a tree, bush or rock.")]
        [SerializeField, Range(0f, 1f)] private float wildDensity = 0.3f;
        [SerializeField] private int seed = 9127;
        [SerializeField, Range(0f, 0.5f)] private float jitter = 0.18f;
        [Tooltip("How far (cells) the first row of cliffs stands in from the ring outside the land, so they sit on its edge.")]
        [SerializeField, Range(0f, 1f)] private float edgeInset = 0.6f;

        private sealed class Piece
        {
            public SpriteRenderer Renderer;
            public bool Cliff;
            public int Variant;
        }

        private readonly List<Piece> _pieces = new List<Piece>();
        private readonly List<GridCoord> _cells = new List<GridCoord>();
        private Season _season;

        public int Count => _pieces.Count;

        /// <summary>The cells of the cliff band (tests).</summary>
        public IEnumerable<GridCoord> Cells { get { foreach (var c in _cells) yield return c; } }

        public int Margin => margin;

        private void Start()
        {
            Build();
            if (scene != null && scene.Seasons != null)
            {
                scene.Seasons.Changed += OnSeasonChanged;
                SetSeason(scene.Seasons.Current);
            }
        }

        private void OnDestroy()
        {
            if (scene != null && scene.Seasons != null) scene.Seasons.Changed -= OnSeasonChanged;
        }

        private void OnSeasonChanged() => SetSeason(scene.Seasons.Current);

        /// <summary>Places the surroundings (Start; previews call it directly).</summary>
        public void Build()
        {
            foreach (var p in _pieces) if (p.Renderer != null) DestroyImmediate(p.Renderer.gameObject);
            _pieces.Clear();
            _cells.Clear();
            if (grid == null || plain == null || plain.Length == 0) return;
            if (grid.Bounds.IsEmpty) grid.Build();
            var b = grid.Bounds;

            var exits = new List<GridCoord>();
            foreach (var map in exitTilemaps)
            {
                if (map == null) continue;
                for (int x = b.MinX; x < b.MaxX; x++)
                for (int y = b.MinY; y < b.MaxY; y++)
                {
                    bool edge = x == b.MinX || y == b.MinY || x == b.MaxX - 1 || y == b.MaxY - 1;
                    if (edge && map.HasTile(new Vector3Int(x, y, 0)))
                        exits.Add(LandEdge.ExitBeyond(new GridCoord(x - b.MinX, y - b.MinY), b.Width, b.Height));
                }
            }

            var rng = new System.Random(seed);
            foreach (var (c, d) in LandEdge.Outside(b.Width, b.Height, margin, exits))
            {
                bool cliff = d <= cliffRows;
                if (!cliff && (wild == null || wild.Length == 0 || rng.NextDouble() > wildDensity)) continue;
                var cell = new GridCoord(c.X + b.MinX, c.Y + b.MinY);
                if (cliff) _cells.Add(cell);

                Vector2 inward = Vector2.zero;
                if (d == 1)
                {
                    // The first row stands on the land's edge line, not a cell out.
                    if (c.X < 0) inward += grid.AxisX;
                    if (c.X >= b.Width) inward -= grid.AxisX;
                    if (c.Y < 0) inward += grid.AxisY;
                    if (c.Y >= b.Height) inward -= grid.AxisY;
                }

                Vector2 p = (Vector2)grid.FootprintAnchorWorld(cell) + (grid.AxisX + grid.AxisY) * 0.5f + inward * edgeInset
                            + grid.AxisX * (float)((rng.NextDouble() - 0.5) * 2 * jitter)
                            + grid.AxisY * (float)((rng.NextDouble() - 0.5) * 2 * jitter);
                var go = new GameObject(cliff ? "Cliff" : "Wild");
                go.transform.SetParent(transform, false);
                go.transform.position = new Vector3(p.x, p.y, 0f);
                float s = cliff ? 0.85f + (float)rng.NextDouble() * 0.35f : 0.8f + (float)rng.NextDouble() * 0.4f;
                go.transform.localScale = new Vector3(rng.Next(2) == 0 ? s : -s, s, 1f);
                var sr = go.AddComponent<SpriteRenderer>();
                sr.sortingLayerName = SortingLayers.Objects;
                sr.spriteSortPoint = SpriteSortPoint.Pivot;
                _pieces.Add(new Piece { Renderer = sr, Cliff = cliff, Variant = rng.Next(cliff ? plain.Length : wild.Length) });
            }

            SetSeason(_season, force: true);
        }

        /// <summary>Shows a season: snow on the cliffs in winter, the trees in their season (previews call it directly).</summary>
        public void SetSeason(Season season, bool force = false)
        {
            if (season == _season && !force) return;
            _season = season;
            bool winter = season == Season.Winter;
            foreach (var p in _pieces)
            {
                if (p.Cliff)
                {
                    var set = winter && snowy != null && snowy.Length > p.Variant && snowy[p.Variant] != null ? snowy : plain;
                    p.Renderer.sprite = set[p.Variant];
                }
                else
                {
                    var s = wild[p.Variant].seasons;
                    int i = Mathf.Clamp((int)season, 0, s.Length - 1);
                    p.Renderer.sprite = s[i] != null ? s[i] : s[0];
                }
            }
        }

        /// <summary>Older name kept for previews.</summary>
        public void SetWinter(bool winter, bool force = false) => SetSeason(winter ? Season.Winter : Season.Spring, force);

#if UNITY_EDITOR
        public void EditorConfigure(IsoGrid isoGrid, TownSceneController sceneController, Tilemap[] exits, Sprite[] plainSprites, Sprite[] snowySprites,
            SeasonSprites[] wildSprites, int marginCells)
        {
            grid = isoGrid;
            scene = sceneController;
            exitTilemaps = exits;
            plain = plainSprites;
            snowy = snowySprites;
            wild = wildSprites;
            margin = marginCells;
        }
#endif
    }
}
