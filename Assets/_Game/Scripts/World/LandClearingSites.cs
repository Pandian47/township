using System;
using System.Collections.Generic;
using TownBuilder.Domain;
using UnityEngine;
using UnityEngine.Rendering;

namespace TownBuilder
{
    /// <summary>
    /// The building site on every plot being cleared (v0.43.8): a logging truck whose crane swings a log, a bulldozer pushing back
    /// and forth over a dirt patch, a worker with a jackhammer at a rock, one walking, one looking round, safety barriers with
    /// blinking lamps, a warning sign, a log pile and the last trees (more obstacles on harder plots). Everything loops forever
    /// and stays inside the plot. Sites share one atlas (pieces batch together); animation pauses while a site is off screen (the timer
    /// itself is the land's UTC clock and never pauses). When a plot finishes, the site goes in a puff of dust.
    /// Purely visual: the rules are <see cref="LandPlots"/> / <see cref="LandController"/>.
    /// </summary>
    public sealed class LandClearingSites : MonoBehaviour
    {
        [Serializable]
        public sealed class SiteSprites
        {
            public Sprite truck, crane, log, bulldozer, worker, workerJackhammer, barrier, glow, sign, logPile, dirt, puff;
            [Tooltip("Season order (Spring, Summer, Autumn, Winter), from the forest art.")]
            public Sprite[] pine = new Sprite[4], roundTree = new Sprite[4], rock = new Sprite[4];
        }

        [SerializeField] private LandController landController;
        [SerializeField] private IsoGrid grid;
        [SerializeField] private Camera worldCamera;
        [SerializeField] private TownSceneController scene;
        [SerializeField] private FloatingTextLayer floatingText;
        [SerializeField] private SiteSprites sprites = new SiteSprites();

        private const float Ppu = 128f;
        /// <summary>Size of the site's pieces (1 = drawn size).</summary>
        private const float SiteScale = 0.78f;

        private enum Motion { None, Truck, Crane, Bulldozer, Jackhammer, Walker, Looker, Glow }

        private sealed class Piece
        {
            public Transform T;
            public SpriteRenderer R;
            public Motion Motion;
            public Vector3 Home, From, To;
            public float Phase;
        }

        private sealed class Site
        {
            public PlotCoord Plot;
            public GameObject Root;
            public readonly List<Piece> Pieces = new List<Piece>();
            public Vector3 Centre;
        }

        private sealed class Puff
        {
            public SpriteRenderer R;
            public Vector3 From, Velocity;
            public float Age, Life, Size;
        }

        private readonly Dictionary<PlotCoord, Site> _sites = new Dictionary<PlotCoord, Site>();
        private readonly List<Puff> _puffs = new List<Puff>();
        private LandPlots _land;
        private float _clock;

        public int ActiveSites => _sites.Count;
        public bool HasSite(PlotCoord plot) => _sites.ContainsKey(plot);
        public int ActivePuffs => _puffs.Count;

        /// <summary>The world point above a plot's middle (for its countdown bar).</summary>
        public Vector3 PlotTop(PlotCoord plot) => PlotPoint(plot, 1.5f, 1.5f) + new Vector3(0f, 0.95f, 0f);

        private void Start() => Hook();

        private void Hook()
        {
            if (_land != null || landController == null || landController.Land == null) return;
            _land = landController.Land;
            _land.Changed += Sync;
            landController.ClearingCompleted += OnCompleted;
            Sync();
        }

        private void OnDestroy()
        {
            if (_land != null) _land.Changed -= Sync;
            if (landController != null) landController.ClearingCompleted -= OnCompleted;
        }

        private void Update()
        {
            if (_land == null) Hook();
            Step(Time.unscaledDeltaTime);
        }

        /// <summary>Advances the animation (Update, previews and tests).</summary>
        public void Step(float dt)
        {
            _clock += dt;
            var view = ViewRect();
            foreach (var site in _sites.Values)
            {
                bool onScreen = view.Contains(new Vector2(site.Centre.x, site.Centre.y));
                if (!onScreen) continue; // off screen: no animation work (the clearing timer runs on regardless)
                foreach (var p in site.Pieces) Animate(p, _clock + p.Phase);
            }

            for (int i = _puffs.Count - 1; i >= 0; i--)
            {
                var p = _puffs[i];
                p.Age += dt;
                float k = p.Age / p.Life;
                if (k >= 1f)
                {
                    Destroy(p.R.gameObject);
                    _puffs.RemoveAt(i);
                    continue;
                }

                p.R.transform.position = p.From + p.Velocity * (1f - (1f - k) * (1f - k)) * p.Life;
                p.R.transform.localScale = Vector3.one * Mathf.Lerp(p.Size, p.Size * 1.8f, k);
                p.R.color = new Color(0.86f, 0.78f, 0.66f, (1f - k) * 0.85f);
            }
        }

        /// <summary>Creates a site for every plot being cleared and removes the others.</summary>
        public void Sync()
        {
            if (_land == null) return;
            var gone = new List<PlotCoord>();
            foreach (var plot in _sites.Keys)
                if (!_land.IsClearing(plot)) gone.Add(plot);
            foreach (var plot in gone) Release(plot);
            foreach (var c in _land.Clearings)
                if (!_sites.ContainsKey(c.Plot)) Create(c);
        }

        /// <summary>Editor previews: shows the sites for <paramref name="land"/> without the game running.</summary>
        public void PreviewShow(LandPlots land, float time)
        {
            _land = land;
            Sync();
            _clock = time;
            foreach (var site in _sites.Values)
            foreach (var p in site.Pieces) Animate(p, _clock + p.Phase);
        }

        // ------------------------------------------------------------------ Building a site

        private void Create(LandClearing clearing)
        {
            var site = new Site { Plot = clearing.Plot };
            site.Root = new GameObject($"ClearingSite_{clearing.Plot.Id}");
            site.Root.transform.SetParent(transform, false);
            site.Centre = PlotPoint(clearing.Plot, 1.5f, 1.5f);
            int season = scene != null && scene.Seasons != null ? (int)scene.Seasons.Current : 0;
            Sprite Seasonal(Sprite[] set) => set != null && set.Length > 0 ? set[Mathf.Clamp(season, 0, set.Length - 1)] ?? set[0] : null;

            var p = clearing.Plot;
            // Ground first (flat), then everything standing, by its foot.
            Add(site, "Dirt", sprites.dirt, p, 1.45f, 1.45f, Motion.None, flat: true);
            AddTruck(site, p, 2.15f, 1.75f);
            Add(site, "LogPile", sprites.logPile, p, 2.5f, 0.75f, Motion.None);
            var dozer = Add(site, "Bulldozer", sprites.bulldozer, p, 0.75f, 1.05f, Motion.Bulldozer);
            dozer.From = PlotPoint(p, 0.7f, 1.15f);
            dozer.To = PlotPoint(p, 1.75f, 0.95f);
            Add(site, "Rock", Seasonal(sprites.rock), p, 1.35f, 2.55f, Motion.None, scale: 0.9f);
            Add(site, "Jackhammer", sprites.workerJackhammer, p, 0.95f, 2.3f, Motion.Jackhammer);
            var walker = Add(site, "Walker", sprites.worker, p, 0.45f, 0.6f, Motion.Walker, phase: 1.3f);
            walker.From = PlotPoint(p, 0.4f, 0.55f);
            walker.To = PlotPoint(p, 0.45f, 1.85f);
            Add(site, "Looker", sprites.worker, p, 2.55f, 0.35f, Motion.Looker, phase: 2.1f);
            AddBarrier(site, p, 1.1f, 0.12f, 0f);
            AddBarrier(site, p, 0.12f, 1.55f, 0.7f);
            AddBarrier(site, p, 2.9f, 1.15f, 1.4f);
            Add(site, "Sign", sprites.sign, p, 0.25f, 2.7f, Motion.None);
            Add(site, "Pine", Seasonal(sprites.pine), p, 2.7f, 2.75f, Motion.None, scale: 0.95f);
            Add(site, "Tree", Seasonal(sprites.roundTree), p, 1.95f, 2.8f, Motion.None, scale: 0.85f);
            if (clearing.Difficulty != PlotDifficulty.Easy) Add(site, "Rock2", Seasonal(sprites.rock), p, 2.85f, 2.1f, Motion.None, scale: 0.75f);
            if (clearing.Difficulty == PlotDifficulty.Hard) Add(site, "Pine2", Seasonal(sprites.pine), p, 0.3f, 2.05f, Motion.None, scale: 0.85f);

            _sites[clearing.Plot] = site;
        }

        private Piece Add(Site site, string name, Sprite sprite, PlotCoord plot, float u, float v, Motion motion, float scale = 1f,
            bool flat = false, float phase = 0f, Transform parent = null)
        {
            var go = new GameObject(name);
            go.transform.SetParent(parent != null ? parent : site.Root.transform, false);
            if (parent == null) go.transform.position = PlotPoint(plot, u, v);
            if (parent == null) scale *= flat ? 0.85f : SiteScale; // the whole site fits its 3 x 3 plot
            go.transform.localScale = new Vector3(scale, scale, 1f);
            var sr = go.AddComponent<SpriteRenderer>();
            sr.sprite = sprite;
            if (flat)
            {
                sr.sortingLayerName = SortingLayers.Ground;
                sr.sortingOrder = 2;
            }
            else
            {
                sr.sortingLayerName = SortingLayers.Objects;
                sr.spriteSortPoint = SpriteSortPoint.Pivot;
            }

            var piece = new Piece { T = go.transform, R = sr, Motion = motion, Home = go.transform.localPosition, Phase = phase };
            site.Pieces.Add(piece);
            return piece;
        }

        /// <summary>The truck with its crane and the log in the claw, drawn as one group (crane and log over the truck).</summary>
        private void AddTruck(Site site, PlotCoord plot, float u, float v)
        {
            var truck = Add(site, "Truck", sprites.truck, plot, u, v, Motion.Truck);
            var group = truck.T.gameObject.AddComponent<SortingGroup>();
            group.sortingLayerName = SortingLayers.Objects;
            var crane = Add(site, "Crane", sprites.crane, plot, 0f, 0f, Motion.Crane, parent: truck.T);
            crane.T.localPosition = new Vector3(-40f / Ppu, 80f / Ppu, 0f);
            crane.Home = crane.T.localPosition;
            crane.R.sortingOrder = 2;
            var log = Add(site, "Log", sprites.log, plot, 0f, 0f, Motion.None, parent: crane.T);
            log.T.localPosition = new Vector3(72f / Ppu, -30f / Ppu, 0f);
            log.R.sortingOrder = 1;
        }

        private void AddBarrier(Site site, PlotCoord plot, float u, float v, float phase)
        {
            var barrier = Add(site, "Barrier", sprites.barrier, plot, u, v, Motion.None);
            var group = barrier.T.gameObject.AddComponent<SortingGroup>();
            group.sortingLayerName = SortingLayers.Objects;
            foreach (float lx in new[] { -26f, 26f })
            {
                var glow = Add(site, "Lamp", sprites.glow, plot, 0f, 0f, Motion.Glow, phase: phase + (lx > 0 ? Mathf.PI / 4f : 0f), parent: barrier.T);
                glow.T.localPosition = new Vector3(lx / Ppu, 36f / Ppu, 0f);
                glow.Home = glow.T.localPosition;
                glow.R.sortingOrder = 1;
            }
        }

        private void Release(PlotCoord plot)
        {
            if (!_sites.TryGetValue(plot, out var site)) return;
            _sites.Remove(plot);
            if (Application.isPlaying) Destroy(site.Root);
            else DestroyImmediate(site.Root);
        }

        // ------------------------------------------------------------------ Motion (all loops; t in seconds)

        private static void Animate(Piece p, float t)
        {
            switch (p.Motion)
            {
                case Motion.Truck:
                    p.T.localPosition = p.Home + new Vector3(0f, Mathf.Sin(t * 31f) * 0.0018f, 0f); // engine idling
                    break;
                case Motion.Crane:
                {
                    // Swings the log up off the truck and back down: 6 s a cycle.
                    float swing = Mathf.Sin(t * Mathf.PI * 2f / 6f);
                    p.T.localRotation = Quaternion.Euler(0f, 0f, 14f + 18f * swing);
                    if (p.T.childCount > 0) p.T.GetChild(0).localRotation = Quaternion.Euler(0f, 0f, -(14f + 18f * swing)); // the log stays level
                    break;
                }
                case Motion.Bulldozer:
                {
                    // Pushes forward, backs up: eased ends, 8 s a cycle; faces the way it drives.
                    float k = 0.5f - 0.5f * Mathf.Cos(t * Mathf.PI * 2f / 8f);
                    float dir = Mathf.Sin(t * Mathf.PI * 2f / 8f);
                    p.T.position = Vector3.Lerp(p.From, p.To, k) + new Vector3(0f, Mathf.Abs(Mathf.Sin(t * 11f)) * 0.006f, 0f);
                    if (Mathf.Abs(dir) > 0.05f) p.R.flipX = (p.To.x - p.From.x) * dir > 0f; // the art faces left
                    break;
                }
                case Motion.Jackhammer:
                {
                    // Bursts of hammering: 1.6 s on, 0.9 s off.
                    bool on = Mathf.Repeat(t, 2.5f) < 1.6f;
                    float shake = on ? Mathf.Sin(t * 70f) * 0.009f : 0f;
                    p.T.localPosition = p.Home + new Vector3(on ? Mathf.Sin(t * 53f) * 0.004f : 0f, shake, 0f);
                    break;
                }
                case Motion.Walker:
                {
                    // Walks between two spots and back, pausing at each end: 10 s a cycle.
                    float c = Mathf.Repeat(t, 10f);
                    float k = c < 4f ? Mathf.SmoothStep(0f, 1f, c / 4f) : c < 5f ? 1f : c < 9f ? 1f - Mathf.SmoothStep(0f, 1f, (c - 5f) / 4f) : 0f;
                    bool walking = (c < 4f) || (c >= 5f && c < 9f);
                    float bob = walking ? Mathf.Abs(Mathf.Sin(t * 8f)) * 0.012f : 0f;
                    p.T.position = Vector3.Lerp(p.From, p.To, k) + new Vector3(0f, bob, 0f);
                    float screenDx = (p.To.x - p.From.x) * (c < 5f ? 1f : -1f);
                    p.R.flipX = screenDx > 0f;
                    break;
                }
                case Motion.Looker:
                    p.R.flipX = Mathf.Repeat(t, 7f) > 3.5f; // looks one way, then the other
                    p.T.localPosition = p.Home + new Vector3(0f, Mathf.Abs(Mathf.Sin(t * 1.3f)) * 0.004f, 0f);
                    break;
                case Motion.Glow:
                {
                    float a = 0.5f + 0.5f * Mathf.Sin(t * 4f);
                    var col = p.R.color;
                    col.a = a;
                    p.R.color = col;
                    break;
                }
            }
        }

        // ------------------------------------------------------------------ Completion

        private void OnCompleted(LandClearing clearing, int xp)
        {
            var centre = PlotPoint(clearing.Plot, 1.5f, 1.5f);
            Sync();
            if (sprites.puff != null)
            {
                for (int i = 0; i < 14; i++)
                {
                    float a = i * Mathf.PI * 2f / 14f;
                    var go = new GameObject("ClearPuff");
                    go.transform.SetParent(transform, false);
                    var sr = go.AddComponent<SpriteRenderer>();
                    sr.sprite = sprites.puff;
                    sr.sortingLayerName = SortingLayers.Effects;
                    var offset = new Vector3(Mathf.Cos(a) * 0.55f, Mathf.Sin(a) * 0.28f, 0f);
                    _puffs.Add(new Puff
                    {
                        R = sr, From = centre + offset, Velocity = offset * 0.9f + new Vector3(0f, 0.25f, 0f), Life = 0.9f + (i % 3) * 0.15f,
                        Size = 0.9f + (i % 4) * 0.15f,
                    });
                }
            }

            if (floatingText != null)
            {
                var lines = new List<FloatingLine> { new FloatingLine("Land cleared!", Color.white) };
                if (xp > 0) lines.Add(new FloatingLine($"+{xp} XP", new Color(0.55f, 0.85f, 1f)));
                floatingText.Spawn(centre + new Vector3(0f, 0.6f, 0f), lines);
            }
        }

        // ------------------------------------------------------------------ Helpers

        /// <summary>A point inside a plot: (u, v) in cells from the plot's first cell along the grid's X and Y axes.</summary>
        private Vector3 PlotPoint(PlotCoord plot, float u, float v)
        {
            var origin = _land != null ? _land.PlotOrigin(plot) : new GridCoord(plot.X * 3, plot.Y * 3);
            var corner = grid != null ? (Vector2)grid.FootprintAnchorWorld(origin) : Vector2.zero;
            var p = corner + (grid != null ? grid.AxisX * u + grid.AxisY * v : Vector2.zero);
            return new Vector3(p.x, p.y, 0f);
        }

        private Rect ViewRect()
        {
            var cam = worldCamera != null ? worldCamera : Camera.main;
            if (cam == null) return new Rect(-1e6f, -1e6f, 2e6f, 2e6f);
            float h = cam.orthographicSize + 1.5f, w = cam.orthographicSize * cam.aspect + 1.5f;
            var c = cam.transform.position;
            return new Rect(c.x - w, c.y - h, 2f * w, 2f * h);
        }

#if UNITY_EDITOR
        public void EditorConfigure(LandController land, IsoGrid isoGrid, Camera cam, TownSceneController sceneController, FloatingTextLayer floating, SiteSprites art)
        {
            landController = land;
            grid = isoGrid;
            worldCamera = cam;
            scene = sceneController;
            floatingText = floating;
            sprites = art;
        }
#endif
    }
}
