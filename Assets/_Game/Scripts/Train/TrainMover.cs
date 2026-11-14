using System.Collections.Generic;
using UnityEngine;
using TownBuilder.Domain;

namespace TownBuilder
{
    /// <summary>
    /// The visible train on the railway: a locomotive (cut from the train picture) pulling one wagon per crate. It rolls in from the
    /// map edge, stands at the platform for as long as the train is at the station, and pulls away over the far edge when it is sent
    /// off. Each wagon shows its crate (v0.42.0): the wagons are red boxes: open and empty while the train rolls in and while the
    /// items are missing, open with a green check when the barn has them, closed with a green lid once loaded.
    /// The railway ends at a mountain (v0.42.0): a new train comes out of the mountain with empty boxes and stops at the platform;
    /// a train that is sent off is hidden at once (it has gone back into the mountain). Nothing is drawn below the mountain's
    /// far edge (<c>portalY</c>): a sprite mask cuts the train there. Visual only: the train's state lives in <see cref="Train"/> /
    /// <see cref="TrainController"/>. The railway is one grid column; the train travels towards +Y (screen up-left), locomotive first.
    /// </summary>
    public sealed class TrainMover : MonoBehaviour
    {
        [SerializeField] private IsoGrid grid;
        [SerializeField] private TrainController train;
        [Tooltip("Whole train picture (locomotive + wagons); only the locomotive is used, the wagons are drawn per crate.")]
        [SerializeField] private Sprite trainSprite;
        [Tooltip("Optional: the locomotive on its own (1 x 2 cells, pivot = rear corner of its footprint). When empty, the locomotive is cut from the train picture.")]
        [SerializeField] private Sprite engineSprite;
        [Header("Wagon pictures (all four on the same canvas; when any is missing the wagons are drawn in code)")]
        [Tooltip("Open red box: the crate's items are missing (also the arriving train).")]
        [SerializeField] private Sprite wagonEmpty;
        [Tooltip("Open red box with a green check: the barn has the items.")]
        [SerializeField] private Sprite wagonAvailable;
        [Tooltip("Closed red box with a green lid: loaded.")]
        [SerializeField] private Sprite wagonLoaded;
        [Tooltip("The green lid on its own: it drops onto the box when a crate is loaded.")]
        [SerializeField] private Sprite wagonCap;
        [SerializeField] private int railColumn = 9;
        [Tooltip("Grid Y of the train's rear end when a train of the old length (5 cells) stands at the platform; longer trains are centred on the same spot.")]
        [SerializeField] private float stopY = 17f;
        [Tooltip("Grid Y of the mountain's far edge: the first track cell. A train appears out of the mountain here and is hidden below it.")]
        [SerializeField] private float portalY = 13f;
        [SerializeField] private float travelSeconds = 5f;
        [Tooltip("Sideways position of the locomotive's pivot in cells from the rail column's edge.")]
        [SerializeField] private float locomotiveAcross = 0.5f;

        // The track is narrow (its rails are about a quarter of a cell apart), so the train is drawn small enough to sit on it.
        private const float WagonScale = 0.74f;
        private const float PictureWagonScale = 0.70f; // the wagon pictures are bigger than the ones drawn in code
        private const float EngineScale = 0.68f;

        // Layout in grid cells along the track.
        private const float DrawnPitch = 1.3f * WagonScale;                     // from one wagon to the next (wagons drawn in code)
        private const float PicturePitch = 0.92f;                               // the same for the wagon pictures
        private const float CroppedLocomotiveCells = 2.4f * EngineScale;        // length of the locomotive cut from the train picture
        private const float OwnLocomotiveCells = 2.0f * EngineScale;            // length of a locomotive picture of its own (1 x 2 cells)

        // Sideways positions in cells from the rail column edge, set by eye against the track picture (the engine picture and the wagons
        // are drawn differently, so their numbers differ).
        private const float WagonAcross = 1.13f;
        private const float PictureWagonAcross = 1.145f;
        private const float OwnEngineAcross = 0.74f;
        private const float PlatformCentreY = 19.5f;      // the station's platform is centred here
        private const float LocomotiveShare = 0.4f;       // part of the train picture (from the left) that is the locomotive
        private const int PreviewWagons = 5;

        // The lid: it starts this high above the box (in the wagon picture's own units), falls, bounces once and settles.
        private const float CapStartHeight = 0.7f;
        private const float CapFallSeconds = 0.2f;
        private const float CapBounceSeconds = 0.14f;
        private const float CapBounceHeight = 0.07f;

        private enum Motion { None, Arriving }

        private sealed class Wagon
        {
            public SpriteRenderer Body;
            public SpriteRenderer Cap;
            public TrainSprites.WagonLook Look = (TrainSprites.WagonLook)(-1);
            public float CapAge = -1f; // >= 0 while the lid is falling onto the box
        }

        private SpriteRenderer _renderer; // the locomotive
        private readonly List<Wagon> _wagons = new List<Wagon>();
        private Sprite _locomotive;
        private Motion _motion;
        private float _fromY, _toY, _elapsed, _y;
        private TrainSprites.WagonLook[] _preview;
        private SpriteMask _mask;
        private TrainSprites.WagonLook[] _frozen; // how the wagons looked when the train left (its crates are gone by then)

        /// <summary>Seconds for rolling in from the mountain to the platform (tests make it short).</summary>
        public float TravelSeconds
        {
            get => travelSeconds;
            set => travelSeconds = Mathf.Max(0.01f, value);
        }

        public bool IsMoving => _motion != Motion.None;
        public bool IsArriving => _motion == Motion.Arriving;

        /// <summary>Grid Y of the mountain's far edge, where the train comes out.</summary>
        public float PortalY => portalY;

        /// <summary>Grid Y of the rear end when the train has just come out of the mountain (its front is at the portal).</summary>
        public float ArrivalStartY => portalY - TrainCells(WagonCount);

        /// <summary>The cut at the mountain's far edge is in place (tests).</summary>
        public bool HasPortalMask => _mask != null;

        /// <summary>Grid Y of the train's rear end now.</summary>
        public float CurrentY => _y;

        /// <summary>Grid Y of the rear end while standing at the platform (the train is centred on the platform).</summary>
        public float StopY => stopY + 2.5f - TrainCells(WagonCount) * 0.5f;

        /// <summary>Wagons drawn right now (one per crate).</summary>
        public int WagonCount => _preview != null ? _preview.Length : _frozen != null ? _frozen.Length : (train != null && train.Train != null && train.Train.Crates.Count > 0 ? train.Train.Crates.Count : PreviewWagons);

        /// <summary>The train (locomotive and wagons) is drawn (moving, or standing at the platform).</summary>
        public bool IsVisible => _renderer != null && _renderer.enabled;

        /// <summary>The train stands still at the platform.</summary>
        public bool IsStandingAtPlatform => IsVisible && _motion == Motion.None;

        /// <summary>How wagon <paramref name="index"/> (0 = the one behind the locomotive) looks right now.</summary>
        public TrainSprites.WagonLook LookOfWagon(int index) => index >= 0 && index < _wagons.Count ? _wagons[index].Look : TrainSprites.WagonLook.Empty;

        /// <summary>Call after <see cref="TrainController.Initialize"/>. A train already waiting just stands there.</summary>
        public void Initialize()
        {
            if (train == null) return;
            train.Arrived -= OnArrived;
            train.Departed -= OnDeparted;
            train.Arrived += OnArrived;
            train.Departed += OnDeparted;
            SyncStanding();
        }

        private void OnDestroy()
        {
            if (train == null) return;
            train.Arrived -= OnArrived;
            train.Departed -= OnDeparted;
        }

        private void OnArrived()
        {
            if (trainSprite == null) return;
            _frozen = null;
            Begin(Motion.Arriving, ArrivalStartY, StopY); // the train's front starts at the mountain's far edge
        }

        private void OnDeparted(bool full)
        {
            if (trainSprite == null) return;
            // Back into the mountain: the train is hidden at once.
            _motion = Motion.None;
            _frozen = null;
            SetVisible(false);
        }

        private void Begin(Motion motion, float from, float to)
        {
            EnsureParts();
            _motion = motion;
            _fromY = from;
            _toY = to;
            _elapsed = 0f;
            SetVisible(true);
            Place(from);
        }

        private static void SetCapHeight(Wagon w, float height) => w.Cap.transform.localPosition = new Vector3(0f, height, 0f);

        private void EndCap(Wagon w)
        {
            w.CapAge = -1f;
            if (w.Cap != null) w.Cap.enabled = false;
        }

        /// <summary>Drops, bounces and settles the lids of wagons that were just loaded.</summary>
        private void StepCaps(float dt)
        {
            foreach (var w in _wagons)
            {
                if (w.CapAge < 0f) continue;
                float before = w.CapAge;
                w.CapAge += dt;
                float t = w.CapAge;
                float height;
                if (t < CapFallSeconds)
                {
                    float k = t / CapFallSeconds;
                    height = Mathf.Lerp(CapStartHeight, 0f, k * k);
                }
                else if (t < CapFallSeconds + CapBounceSeconds)
                {
                    if (before < CapFallSeconds) PopAnimator.Play(w.Body.transform, PopAnimator.Style.Squash, 0.06f, 0.3f); // it lands
                    height = CapBounceHeight * Mathf.Sin(Mathf.PI * (t - CapFallSeconds) / CapBounceSeconds);
                }
                else
                {
                    // Landed: the closed picture takes over from the open box and the loose lid.
                    EndCap(w);
                    w.Body.sprite = SpriteFor(TrainSprites.WagonLook.Loaded);
                    continue;
                }

                SetCapHeight(w, height);
            }
        }

        private void Update()
        {
            StepCaps(Mathf.Min(Time.unscaledDeltaTime, BuildingView.MaxFrameSeconds));
            if (_motion == Motion.None)
            {
                SyncStanding();
                if (IsVisible) RefreshWagons(); // the wagons follow the crates and the barn while the train stands
                return;
            }

            _elapsed += Time.unscaledDeltaTime;
            float k = Mathf.Clamp01(_elapsed / travelSeconds);
            // Slow down into the station.
            float eased = 1f - (1f - k) * (1f - k) * (1f - k);
            Place(Mathf.Lerp(_fromY, _toY, eased));
            if (k < 1f) return;

            // Arrived: keep standing at the platform.
            _motion = Motion.None;
        }

        /// <summary>When not moving: shown at the platform exactly while the (open) station has its train.</summary>
        private void SyncStanding()
        {
            if (trainSprite == null || train == null || train.Train == null) return;
            bool shouldStand = train.HasStation && train.Train.IsAtStation;
            if (shouldStand)
            {
                EnsureParts();
                if (!IsVisible || !Mathf.Approximately(_y, StopY)) Place(StopY);
                SetVisible(true);
            }
            else if (_renderer != null)
            {
                SetVisible(false);
            }
        }

        /// <summary>
        /// Editor previews: shows the train standing on the rails with its rear end at grid Y <paramref name="y"/>: five wagons,
        /// two loaded, one with its items ready, two missing items (or, with <paramref name="arriving"/>, five empty open wagons).
        /// </summary>
        public void PreviewAt(float y, bool arriving = false)
        {
            if (trainSprite == null) return;
            _preview = arriving
                ? new[] { TrainSprites.WagonLook.Empty, TrainSprites.WagonLook.Empty, TrainSprites.WagonLook.Empty, TrainSprites.WagonLook.Empty, TrainSprites.WagonLook.Empty }
                : new[] { TrainSprites.WagonLook.Loaded, TrainSprites.WagonLook.Loaded, TrainSprites.WagonLook.Available, TrainSprites.WagonLook.Empty, TrainSprites.WagonLook.Empty };
            EnsureParts();
            SetVisible(true);
            Place(y);
        }

        /// <summary>Length of the five-wagon preview train in grid cells (editor previews).</summary>
        public float PreviewTrainLength => TrainCells(PreviewWagons);

        // ------------------------------------------------------------------ Drawing

        private bool UsesPictures => wagonEmpty != null && wagonAvailable != null && wagonLoaded != null && wagonCap != null;

        private float Pitch => UsesPictures ? PicturePitch : DrawnPitch;

        private float CurrentWagonScale => UsesPictures ? PictureWagonScale : WagonScale;

        /// <summary>Draw order of the locomotive and of wagon <paramref name="index"/> (tests).</summary>
        public int LocomotiveOrder => _renderer != null ? _renderer.sortingOrder : 0;

        public int WagonOrder(int index) => index >= 0 && index < _wagons.Count ? _wagons[index].Body.sortingOrder : 0;

        /// <summary>True while the lid of wagon <paramref name="index"/> is falling onto its box (tests).</summary>
        public bool IsCapFalling(int index) => index >= 0 && index < _wagons.Count && _wagons[index].CapAge >= 0f;

        private Sprite SpriteFor(TrainSprites.WagonLook look)
        {
            if (!UsesPictures) return TrainSprites.Wagon(look);
            switch (look)
            {
                case TrainSprites.WagonLook.Available: return wagonAvailable;
                case TrainSprites.WagonLook.Loaded: return wagonLoaded;
                default: return wagonEmpty; // missing items, and the arriving train
            }
        }

        private float LocomotiveCells => engineSprite != null ? OwnLocomotiveCells : CroppedLocomotiveCells;

        private float TrainCells(int wagons) => wagons * Pitch + LocomotiveCells;

        private Vector3 PointAt(float y, float across)
        {
            var origin = grid.FootprintAnchorWorld(new GridCoord(railColumn, 0));
            var world = (Vector2)origin + grid.AxisY * y + grid.AxisX * across;
            return new Vector3(world.x, world.y, 0f);
        }

        /// <summary>
        /// Draw order of the train. Things are drawn by their ground point, and the station's is lower on the screen than most wagons',
        /// so the platform would be drawn over them although the track runs in FRONT of it. Wherever the train is beside the station
        /// it is therefore drawn one step above the station (and above its own lid, icon and so on).
        /// </summary>
        private int OrderNear(Vector3 position)
        {
            if (train == null || !train.TryGetStationView(out var station) || station.SpriteRenderer == null) return 0;
            var area = station.SpriteRenderer.bounds;
            area.Expand(new Vector3(1.2f, 1.2f, 100f));
            return area.Contains(new Vector3(position.x, position.y, area.center.z)) ? station.SpriteRenderer.sortingOrder + 1 : 0;
        }

        private void Place(float y)
        {
            _y = y;
            RefreshWagons();
            int n = _wagons.Count;
            // A locomotive picture of its own has its pivot on the footprint's rear corner (the track's centre line is half a cell across).
            _renderer.transform.position = PointAt(y + n * Pitch, engineSprite != null ? OwnEngineAcross : locomotiveAcross);
            _renderer.sortingOrder = OrderNear(_renderer.transform.position);
            for (int k = 0; k < n; k++)
            {
                var w = _wagons[k];
                w.Body.transform.position = PointAt(y + (n - 1 - k) * Pitch, UsesPictures ? PictureWagonAcross : WagonAcross);
                int order = OrderNear(w.Body.transform.position);
                w.Body.sortingOrder = order;
                w.Cap.sortingOrder = order + 2;
            }
        }

        private void SetVisible(bool visible)
        {
            if (_renderer == null) return;
            _renderer.enabled = visible;
            foreach (var w in _wagons) w.Body.enabled = visible;
            if (!visible) foreach (var w in _wagons) EndCap(w);
        }

        /// <summary>Makes the wagon list match the crates and gives every wagon the look of its crate.</summary>
        private void RefreshWagons()
        {
            if (_renderer == null) return;
            int n = WagonCount;
            while (_wagons.Count < n) _wagons.Add(MakeWagon(_wagons.Count));
            while (_wagons.Count > n)
            {
                Destroy(_wagons[_wagons.Count - 1].Body.gameObject);
                _wagons.RemoveAt(_wagons.Count - 1);
            }

            for (int k = 0; k < n; k++)
            {
                var w = _wagons[k];
                var look = LookFor(k);
                if (look != w.Look)
                {
                    var before = w.Look;
                    w.Look = look;
                    bool loadedJustNow = UsesPictures && look == TrainSprites.WagonLook.Loaded && _preview == null && _frozen == null &&
                                         _motion == Motion.None && w.Body.enabled && !MotionPreferences.ReduceMotion &&
                                         (before == TrainSprites.WagonLook.Available || before == TrainSprites.WagonLook.Empty);
                    if (loadedJustNow)
                    {
                        // The lid drops onto the open box; the closed picture takes over when it has landed.
                        w.Body.sprite = wagonEmpty;
                        w.CapAge = 0f;
                        w.Cap.sprite = wagonCap;
                        w.Cap.enabled = true;
                        SetCapHeight(w, CapStartHeight);
                    }
                    else
                    {
                        EndCap(w);
                        w.Body.sprite = SpriteFor(look);
                    }
                }
            }
        }

        private TrainSprites.WagonLook LookFor(int index)
        {
            if (_preview != null) return _preview[Mathf.Min(index, _preview.Length - 1)];
            if (_frozen != null) return _frozen[Mathf.Min(index, _frozen.Length - 1)];
            if (_motion == Motion.Arriving) return TrainSprites.WagonLook.Empty; // empty boxes come out of the mountain
            if (train == null || train.Train == null || index >= train.Train.Crates.Count) return TrainSprites.WagonLook.Empty;
            if (train.Train.Crates[index].Filled) return TrainSprites.WagonLook.Loaded;
            return train.HasItemsFor(index) ? TrainSprites.WagonLook.Available : TrainSprites.WagonLook.Empty;
        }

        private void EnsureParts()
        {
            if (_renderer == null)
            {
                var go = new GameObject("Locomotive");
                go.transform.SetParent(transform, false);
                _renderer = go.AddComponent<SpriteRenderer>();
                _locomotive = MakeLocomotive();
                _renderer.sprite = _locomotive;
                _renderer.transform.localScale = Vector3.one * EngineScale;
                _renderer.sortingLayerName = SortingLayers.Objects;
                _renderer.spriteSortPoint = SpriteSortPoint.Pivot;
                _renderer.maskInteraction = SpriteMaskInteraction.VisibleInsideMask;
                _renderer.enabled = false;
                TrainSprites.Warm();
                EnsureMask();
            }

            RefreshWagons();
        }

        private Wagon MakeWagon(int index)
        {
            var go = new GameObject("Wagon_" + index);
            go.transform.SetParent(transform, false);
            go.transform.localScale = Vector3.one * CurrentWagonScale;
            var body = go.AddComponent<SpriteRenderer>();
            body.sortingLayerName = SortingLayers.Objects;
            body.spriteSortPoint = SpriteSortPoint.Pivot;
            body.maskInteraction = SpriteMaskInteraction.VisibleInsideMask;
            body.enabled = false;

            var capGo = new GameObject("Cap");
            capGo.transform.SetParent(go.transform, false);
            var cap = capGo.AddComponent<SpriteRenderer>();
            cap.sortingLayerName = SortingLayers.Objects;
            cap.spriteSortPoint = SpriteSortPoint.Pivot;
            cap.maskInteraction = SpriteMaskInteraction.VisibleInsideMask;
            cap.sortingOrder = 2;
            cap.enabled = false;
            return new Wagon { Body = body, Cap = cap };
        }

        private static Sprite _maskSprite;

        /// <summary>
        /// A big square sprite mask lying on the far side of the mountain's far edge (the line of cells at <c>portalY</c>, along the grid's X
        /// axis). The train only shows inside it, so the part of the train that is still "inside the mountain" is cut away.
        /// </summary>
        private void EnsureMask()
        {
            if (_mask != null || grid == null) return;
            if (_maskSprite == null)
            {
                var tex = new Texture2D(4, 4, TextureFormat.RGBA32, false) { hideFlags = HideFlags.HideAndDontSave };
                var pixels = new Color32[16];
                for (int i = 0; i < pixels.Length; i++) pixels[i] = new Color32(255, 255, 255, 255);
                tex.SetPixels32(pixels);
                tex.Apply();
                _maskSprite = Sprite.Create(tex, new Rect(0, 0, 4, 4), new Vector2(0.5f, 0.5f), 1f);
            }

            var go = new GameObject("PortalMask");
            go.transform.SetParent(transform, false);
            _mask = go.AddComponent<SpriteMask>();
            _mask.sprite = _maskSprite;
            _mask.alphaCutoff = 0.1f;

            const float size = 120f;
            var along = grid.AxisX.normalized;                                   // the cut runs along the grid's X axis
            var inwards = new Vector2(-along.y, along.x);                        // perpendicular, towards the track's far end
            if (Vector2.Dot(inwards, grid.AxisY) < 0f) inwards = -inwards;
            var edge = PointAt(portalY, 0.5f);
            go.transform.position = edge + (Vector3)(inwards * (size * 0.5f));
            go.transform.rotation = Quaternion.Euler(0f, 0f, Mathf.Atan2(along.y, along.x) * Mathf.Rad2Deg);
            go.transform.localScale = new Vector3(size / 4f, size / 4f, 1f);
        }

        /// <summary>The locomotive: the left part of the train picture, pivot on the track's centre line at its rear end.</summary>
        private Sprite MakeLocomotive()
        {
            if (engineSprite != null) return engineSprite;
            var rect = trainSprite.rect;
            float width = rect.width * LocomotiveShare;
            var crop = new Rect(rect.x, rect.y, width, rect.height);
            // The picture is 1 x 5 cells at 64 x 32 px per cell: its track centre line leaves the rear edge's middle (352, 16) towards
            // the upper left; the locomotive's rear end is where that line crosses the crop's right edge.
            float s = (352f - width) / 64f;
            var pivot = new Vector2(width, 16f + 32f * s);
            return Sprite.Create(trainSprite.texture, crop, new Vector2(pivot.x / width, pivot.y / rect.height), trainSprite.pixelsPerUnit);
        }
    }
}
