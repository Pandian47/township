using System.Collections.Generic;
using UnityEngine;
using TownBuilder.Domain;

namespace TownBuilder
{
    /// <summary>
    /// The visible train and its whole cycle (v0.42.0), drawn from the rules in <see cref="Train"/>: a locomotive pulling one wagon per
    /// crate along the railway. <see cref="State"/> (the <see cref="TrainState"/> enum) is the one place that says what it is doing:
    /// <list type="number">
    /// <item>A new train comes out of the mountain with empty boxes and drives to the platform (ReturningFromMountain).</item>
    /// <item>It stands there while the crates are loaded (WaitingForLoading, Loading, ReadyToSend). Sent off, it speeds up and drives
    /// forward along the railway until the whole train is out of sight (Departing), then travels (Traveling).</item>
    /// <item>When the travel time is over it comes back from the same end along the same railway (Returning, ArrivingAtStation), slows
    /// down and stops at the platform with the rewards (WaitingForCollection).</item>
    /// <item>When every reward is collected it drives to the mountain and goes into the tunnel wagon by wagon (DepartingToMountain,
    /// EnteringTunnel, InsideTunnel); the next train comes out (back to 1).</item>
    /// </list>
    /// What the train does is decided by the rules (<c>TrainPhase</c>) and the clock; this class only follows them, once per frame, with
    /// no coroutines, so it can never run two movements at once and it picks up in the right place after loading a save. Positions are
    /// distances along a <see cref="TrainPath"/> (every wagon is the locomotive's distance minus its spacing), driven by
    /// <see cref="TrainMovement"/> (acceleration, cruising speed, braking onto the stopping point). The mountain's tunnel cuts the train
    /// away with a sprite mask at <c>portalY</c>. The locomotive picture faces up-left; on the way back it either shows the extra
    /// <c>engineBackSprite</c> at the front or, without one, trails behind its wagons (reversing).
    /// </summary>
    public sealed class TrainMover : MonoBehaviour
    {
        [SerializeField] private IsoGrid grid;
        [SerializeField] private TrainController train;
        [Tooltip("Whole train picture (locomotive + wagons); only the locomotive is used, the wagons are drawn per crate.")]
        [SerializeField] private Sprite trainSprite;
        [Tooltip("Optional: the locomotive on its own, facing up-left (1 x 2 cells, pivot = rear corner of its footprint). When empty, the locomotive is cut from the train picture.")]
        [SerializeField] private Sprite engineSprite;
        [Tooltip("Optional: the locomotive facing down-right, for driving back. Without it the up-left locomotive trails behind its wagons when the train goes back.")]
        [SerializeField] private Sprite engineBackSprite;
        [Header("Wagon pictures (all four on the same canvas; when any is missing the wagons are drawn in code)")]
        [Tooltip("Open red box: the crate's items are missing (also while the train drives in).")]
        [SerializeField] private Sprite wagonEmpty;
        [Tooltip("Open red box with a green check: the barn has the items.")]
        [SerializeField] private Sprite wagonAvailable;
        [Tooltip("Closed red box with a green lid: loaded.")]
        [SerializeField] private Sprite wagonLoaded;
        [Tooltip("The green lid on its own: it drops onto the box when a crate is loaded and lifts off when its reward is collected.")]
        [SerializeField] private Sprite wagonCap;
        [Tooltip("v0.45.20: the open yellow wagon the train comes back with; each one shows the reward it brings inside.")]
        [SerializeField] private Sprite wagonReturn;
        [Tooltip("Shown inside a returning wagon whose crate pays only coins and XP.")]
        [SerializeField] private Sprite coinIcon;
        [Tooltip("Editor previews: what the returning wagons carry.")]
        [SerializeField] private Sprite[] previewCargo = new Sprite[0];

        [Header("Railway (grid cells)")]
        [SerializeField] private int railColumn = 9;
        [Tooltip("Grid Y of the train's rear end when a train of the old length (5 cells) stands at the platform; longer trains are centred on the same spot. This is the station stopping point.")]
        [SerializeField] private float stopY = 17f;
        [Tooltip("Grid Y of the mountain's far edge: the tunnel entry and exit (the first track cell).")]
        [SerializeField] private float portalY = 13f;
        [Tooltip("Grid Y of the first cell beyond the map at the railway's far end.")]
        [SerializeField] private float mapEndY = 36f;
        [Tooltip("How far beyond the map end (cells) the train must be before it counts as out of sight; trains return from the same place.")]
        [SerializeField] private float exitMargin = 4f;

        [Header("Movement (cells per second)")]
        [SerializeField] private float departureSpeed = 2.5f;
        [Tooltip("Cruising speed of a train that is coming back (from the far end or out of the mountain).")]
        [SerializeField] private float arrivalSpeed = 2f;
        [SerializeField] private float acceleration = 1.2f;
        [SerializeField] private float deceleration = 1.5f;
        [Tooltip("Distance between two wagons (cells, for the wagon pictures).")]
        [SerializeField] private float wagonSpacing = 0.82f; // v0.45.20: closer (was 0.92)
        [Tooltip("v0.45.20: spacing between the open yellow wagons of the returning train (they are smaller than the closed ones).")]
        [SerializeField] private float returnWagonSpacing = 0.8f;
        [Tooltip("Seconds the train stays inside the mountain before the next one may come out.")]
        [SerializeField] private float tunnelWaitDuration = 2f;
        [Tooltip("Sideways position of the locomotive's pivot in cells from the rail column's edge.")]
        [SerializeField] private float locomotiveAcross = 0.5f;
        [Tooltip("Writes every state change to the console (\"Train: Departing\").")]
        [SerializeField] private bool logStates;

        // The track is narrow (its rails are about a quarter of a cell apart), so the train is drawn small enough to sit on it.
        private const float WagonScale = 0.74f;
        public const float PictureWagonScale = 0.70f; // the wagon pictures are bigger than the ones drawn in code
        public const float EngineScale = 0.58f; // v0.45.12: smaller (was 0.68)

        // Layout in grid cells along the track.
        private const float DrawnPitch = 1.3f * WagonScale;                     // from one wagon to the next (wagons drawn in code)
        private const float CroppedLocomotiveCells = 2.4f * EngineScale;        // length of the locomotive cut from the train picture
        private const float OwnLocomotiveCells = 2.0f * EngineScale;            // length of a locomotive picture of its own (1 x 2 cells)

        // Sideways positions in cells from the rail column edge, set by eye against the track picture (the engine picture and the wagons
        // are drawn differently, so their numbers differ).
        private const float WagonAcross = 1.13f;
        public const float PictureWagonAcross = 1.145f;
        // v0.45.10: measured from the pictures (the lowest line along the track touching each picture is where its wheels meet
        // the rails), so the engine's wheels sit on the same rails as the wagons': going away (seen from behind) and coming back.
        public const float OwnEngineAcross = 1.00f; // v0.45.12: the v2 pictures at the smaller size
        public const float OwnEngineBackAcross = 0.93f;
        // v0.45.13: along the track, how far the engine and the first wagon are pulled together (cells): leading the train
        // away its picture starts short of its slot (a gap behind it); coming back it reaches past its slot (it overlapped).
        public const float EngineLeadPull = 0.2f; // v0.45.20: with the closer wagons (spacing 0.82)
        public const float EngineBackPush = 0.55f;
        private const float LocomotiveShare = 0.4f;       // part of the train picture (from the left) that is the locomotive
        private const int PreviewWagons = 5;

        // The lid: it starts this high above the box (in the wagon picture's own units), falls, bounces once and settles; collecting lifts it off.
        private const float CapStartHeight = 0.7f;
        private const float CapFallSeconds = 0.2f;
        private const float CapBounceSeconds = 0.14f;
        private const float CapBounceHeight = 0.07f;
        private const float CapRiseSeconds = 0.35f;

        private enum Visual { Standing, Departing, Traveling, Returning, DepartingToMountain, InsideTunnel, ReturningFromMountain }

        private sealed class Wagon
        {
            public SpriteRenderer Body;
            public SpriteRenderer Cap;
            public SpriteRenderer Cargo;
            public bool Returning;
            public TrainSprites.WagonLook Look = (TrainSprites.WagonLook)(-1);
            public float CapAge = -1f;   // >= 0 while the lid is falling onto the box (or lifting off it)
            public bool CapRising;
        }

        private SpriteRenderer _renderer; // the locomotive
        private readonly List<Wagon> _wagons = new List<Wagon>();
        private readonly TrainMovement _movement = new TrainMovement();
        private TrainPath _path;
        private Sprite _locomotive;
        private SpriteMask _mask;
        private DustPuffs _smoke;
        private Visual _visual = Visual.InsideTunnel;
        private float _y;                 // grid Y of the train's lower (-Y) end
        private float _facing = 1f;       // +1: the locomotive leads towards up-left; -1: the train faces down-right
        private float _tunnelTimer;
        private float _nextPuff;
        private TrainState _loggedState = (TrainState)(-1);
        private TrainSprites.WagonLook[] _preview;
        private TrainSprites.WagonLook[] _frozen; // how the wagons look while the train drives into the mountain (its crates are gone by then)

        /// <summary>Scales speeds and waits (tests make the cycle fast).</summary>
        public float SpeedMultiplier { get; set; } = 1f;

        // ------------------------------------------------------------------ State

        /// <summary>What the train is doing now (see <see cref="TrainState"/>).</summary>
        public TrainState State
        {
            get
            {
                switch (_visual)
                {
                    case Visual.Departing: return TrainState.Departing;
                    case Visual.Traveling: return TrainState.Traveling;
                    case Visual.Returning:
                        return _y - StopY <= arrivalSpeed * arrivalSpeed / (2f * Mathf.Max(0.0001f, deceleration)) + 0.01f
                            ? TrainState.ArrivingAtStation : TrainState.Returning;
                    case Visual.DepartingToMountain: return _y > portalY ? TrainState.DepartingToMountain : TrainState.EnteringTunnel;
                    case Visual.InsideTunnel: return TrainState.InsideTunnel;
                    case Visual.ReturningFromMountain: return TrainState.ReturningFromMountain;
                    default:
                        var t = train != null ? train.Train : null;
                        if (t == null) return TrainState.WaitingForLoading;
                        if (t.Phase == TrainPhase.Collecting) return TrainState.WaitingForCollection;
                        if (t.AllFilled) return TrainState.ReadyToSend;
                        return t.FilledCount > 0 ? TrainState.Loading : TrainState.WaitingForLoading;
                }
            }
        }

        public bool IsMoving => _visual == Visual.Departing || _visual == Visual.Returning || _visual == Visual.DepartingToMountain ||
                                _visual == Visual.ReturningFromMountain;

        /// <summary>The train is driving in towards the platform (from the far end or out of the mountain).</summary>
        public bool IsArriving => _visual == Visual.Returning || _visual == Visual.ReturningFromMountain;

        /// <summary>Grid Y of the train's lower end now.</summary>
        public float CurrentY => _y;

        public float CurrentSpeed => _movement.Speed;

        /// <summary>+1: the train faces up-left (locomotive in front); -1: it faces down-right.</summary>
        public float Facing => _facing;

        /// <summary>Wagons drawn right now (one per crate).</summary>
        public int WagonCount => _preview != null ? _preview.Length : _frozen != null ? _frozen.Length
            : (train != null && train.Train != null && train.Train.Crates.Count > 0 ? train.Train.Crates.Count : PreviewWagons);

        /// <summary>The train (locomotive and wagons) is drawn (moving, or standing at the platform).</summary>
        public bool IsVisible => _renderer != null && _renderer.enabled;

        /// <summary>The train stands still at the platform.</summary>
        public bool IsStandingAtPlatform => IsVisible && _visual == Visual.Standing;

        /// <summary>The train is completely inside the mountain and has waited there long enough for the next one to come out.</summary>
        public bool IsInsideMountain => _visual == Visual.InsideTunnel && _tunnelTimer >= tunnelWaitDuration;

        /// <summary>Grid Y of the mountain's far edge, where trains go in and come out.</summary>
        public float PortalY => portalY;

        /// <summary>Grid Y of the first cell beyond the map; the train is out of sight at <see cref="ExitY"/>.</summary>
        public float ExitY => mapEndY + exitMargin;

        /// <summary>Grid Y of the lower end when the whole train is inside the mountain (and when it has just come out).</summary>
        public float ArrivalStartY => portalY - TrainCells(WagonCount);

        /// <summary>Grid Y of the lower end when the train stands at the platform (the train is centred on the platform).</summary>
        public float StopY => stopY + 2.5f - TrainCells(WagonCount) * 0.5f;

        /// <summary>There is a picture of the locomotive facing down-right (tests).</summary>
        public bool HasBackEngine => engineBackSprite != null;

        /// <summary>The locomotive is drawn facing down-right now, at the lower end of the train (tests).</summary>
        public bool ShowsBackEngine => _renderer != null && engineBackSprite != null && _renderer.sprite == engineBackSprite;

        /// <summary>The cut at the mountain's far edge is in place (tests).</summary>
        public bool HasPortalMask => _mask != null;

        /// <summary>How wagon <paramref name="index"/> (0 = the one next to the locomotive) looks right now.</summary>
        public TrainSprites.WagonLook LookOfWagon(int index) => index >= 0 && index < _wagons.Count ? _wagons[index].Look : TrainSprites.WagonLook.Empty;

        /// <summary>Draw order of the locomotive and of wagon <paramref name="index"/> (tests).</summary>
        public int LocomotiveOrder => _renderer != null ? _renderer.sortingOrder : 0;

        public int WagonOrder(int index) => index >= 0 && index < _wagons.Count ? _wagons[index].Body.sortingOrder : 0;

        /// <summary>True while the lid of wagon <paramref name="index"/> is falling onto its box (tests).</summary>
        public bool IsCapFalling(int index) => index >= 0 && index < _wagons.Count && _wagons[index].CapAge >= 0f && !_wagons[index].CapRising;

        /// <summary>True while the lid of wagon <paramref name="index"/> lifts off because its reward was collected (tests).</summary>
        public bool IsCapRising(int index) => index >= 0 && index < _wagons.Count && _wagons[index].CapAge >= 0f && _wagons[index].CapRising;

        /// <summary>Length of the five-wagon preview train in grid cells (editor previews).</summary>
        public float PreviewTrainLength => TrainCells(PreviewWagons);

        // ------------------------------------------------------------------ Start and sync

        /// <summary>Call after <see cref="TrainController.Initialize"/>. Puts the train where the rules say it is (also after loading a save).</summary>
        public void Initialize()
        {
            if (train == null) return;
            train.PlatformProbe = () => IsStandingAtPlatform;
            train.InsideMountainProbe = () => IsInsideMountain;
            SyncToRules();
        }

        private void OnDestroy()
        {
            if (train == null) return;
            if (train.PlatformProbe != null) train.PlatformProbe = null;
            if (train.InsideMountainProbe != null) train.InsideMountainProbe = null;
        }

        /// <summary>Instantly shows what the rules say: standing at the platform, away, or inside the mountain.</summary>
        private void SyncToRules()
        {
            if (trainSprite == null || train == null || train.Train == null) return;
            if (!train.HasStation) { HideInsideMountain(true); return; }
            EnsureParts();
            switch (train.Train.Phase)
            {
                case TrainPhase.Loading: Stand(1f); break;
                case TrainPhase.Collecting: Stand(-1f); break;
                case TrainPhase.Away:
                    _visual = Visual.Traveling;
                    SetVisible(false);
                    break;
                default: HideInsideMountain(true); break;
            }
        }

        private void Stand(float facing)
        {
            _facing = facing;
            _visual = Visual.Standing;
            _frozen = null;
            _movement.Reset(StopY);
            SetVisible(true);
            Place(StopY);
        }

        private void HideInsideMountain(bool alreadyWaited)
        {
            _visual = Visual.InsideTunnel;
            _tunnelTimer = alreadyWaited ? tunnelWaitDuration : 0f;
            _frozen = null;
            _movement.Reset(ArrivalStartY);
            if (_renderer != null) SetVisible(false);
        }

        // ------------------------------------------------------------------ The cycle

        private void Update()
        {
            float realDt = Mathf.Min(Time.unscaledDeltaTime, BuildingView.MaxFrameSeconds);
            StepCaps(realDt);
            if (_preview != null || trainSprite == null || train == null || train.Train == null) return;
            float dt = realDt * Mathf.Max(0f, SpeedMultiplier);
            Advance(dt);
            EmitSmoke(realDt);
            if (logStates && State != _loggedState)
            {
                _loggedState = State;
                Debug.Log("Train: " + _loggedState);
            }
        }

        /// <summary>One frame of the state machine: look at what the rules say and move the train accordingly.</summary>
        private void Advance(float dt)
        {
            if (!train.HasStation)
            {
                if (_visual != Visual.InsideTunnel || IsVisible) HideInsideMountain(true);
                return;
            }

            EnsureParts();
            var phase = train.Train.Phase;
            switch (_visual)
            {
                case Visual.Standing:
                    if (phase == TrainPhase.Away) BeginDeparting();
                    else if (phase == TrainPhase.Turnaround) BeginToMountain();
                    else RefreshWagons(); // the wagons follow the crates and the barn while the train stands
                    break;

                case Visual.Departing:
                    // Forward along the railway until the whole train is beyond the visible end; only then is it hidden.
                    if (_movement.Step(ExitY, departureSpeed, acceleration, deceleration, false, dt))
                    {
                        Place(ExitY);
                        _visual = Visual.Traveling;
                        SetVisible(false);
                    }
                    else Place(_movement.Position);
                    break;

                case Visual.Traveling:
                    if (phase == TrainPhase.Collecting) BeginReturning();
                    else if (phase == TrainPhase.Loading) SyncToRules();
                    else if (phase == TrainPhase.Turnaround) HideInsideMountain(false);
                    break;

                case Visual.Returning:
                    if (_movement.Step(StopY, arrivalSpeed, acceleration, deceleration, true, dt)) Stand(-1f);
                    else Place(_movement.Position);
                    break;

                case Visual.DepartingToMountain:
                    // Into the tunnel: wagon by wagon the mask cuts the train away; inside once the whole train is below the edge.
                    if (_movement.Step(ArrivalStartY, departureSpeed, acceleration, deceleration, false, dt)) HideInsideMountain(false);
                    else Place(_movement.Position);
                    break;

                case Visual.InsideTunnel:
                    _tunnelTimer += dt;
                    if (phase == TrainPhase.Loading && _tunnelTimer >= tunnelWaitDuration) BeginEmerging();
                    break;

                case Visual.ReturningFromMountain:
                    if (_movement.Step(StopY, arrivalSpeed, acceleration, deceleration, true, dt)) Stand(1f);
                    else Place(_movement.Position);
                    break;
            }
        }

        private void BeginDeparting()
        {
            _visual = Visual.Departing;
            _movement.Reset(StopY);
        }

        private void BeginToMountain()
        {
            // The crates are gone from the rules by now: keep the wagons as they stand (all emptied).
            _frozen = new TrainSprites.WagonLook[Mathf.Max(1, _wagons.Count)];
            for (int i = 0; i < _frozen.Length; i++) _frozen[i] = TrainSprites.WagonLook.Empty;
            _visual = Visual.DepartingToMountain;
            _movement.Reset(StopY);
        }

        private void BeginReturning()
        {
            _facing = -1f;
            _visual = Visual.Returning;
            _movement.Reset(ExitY);
            SetVisible(true);
            Place(ExitY);
        }

        private void BeginEmerging()
        {
            _facing = 1f;
            _visual = Visual.ReturningFromMountain;
            _frozen = null;
            _movement.Reset(ArrivalStartY);
            SetVisible(true);
            Place(ArrivalStartY);
        }

        /// <summary>
        /// Editor previews: shows the train standing on the rails with its lower end at grid Y <paramref name="y"/>: five wagons,
        /// two loaded, one with its items ready, two missing items (or, with <paramref name="arriving"/>, five empty open wagons).
        /// </summary>
        public void PreviewAt(float y, bool arriving = false, float facing = 1f)
        {
            if (trainSprite == null) return;
            _preview = arriving
                ? new[] { TrainSprites.WagonLook.Empty, TrainSprites.WagonLook.Empty, TrainSprites.WagonLook.Empty, TrainSprites.WagonLook.Empty, TrainSprites.WagonLook.Empty }
                : new[] { TrainSprites.WagonLook.Loaded, TrainSprites.WagonLook.Loaded, TrainSprites.WagonLook.Available, TrainSprites.WagonLook.Empty, TrainSprites.WagonLook.Empty };
            _facing = facing;
            EnsureParts();
            SetVisible(true);
            Place(y);
        }

        // ------------------------------------------------------------------ Drawing

        private bool UsesPictures => wagonEmpty != null && wagonAvailable != null && wagonLoaded != null && wagonCap != null;

        private float Pitch => !UsesPictures ? DrawnPitch
            : IsReturningTrain(train != null && train.Train != null ? train.Train.Phase : TrainPhase.Turnaround) ? returnWagonSpacing : wagonSpacing;

        private float CurrentWagonScale => UsesPictures ? PictureWagonScale : WagonScale;

        private float LocomotiveCells => engineSprite != null ? OwnLocomotiveCells : CroppedLocomotiveCells;

        private float TrainCells(int wagons) => wagons * Pitch + LocomotiveCells;

        private Sprite SpriteFor(TrainSprites.WagonLook look)
        {
            if (!UsesPictures) return TrainSprites.Wagon(look);
            switch (look)
            {
                case TrainSprites.WagonLook.Available: return wagonAvailable;
                case TrainSprites.WagonLook.Loaded: return wagonLoaded;
                default: return wagonEmpty; // missing items, and the train driving in
            }
        }

        /// <summary>The world place at grid Y <paramref name="y"/>, <paramref name="across"/> cells beside the track's centre line: along the path.</summary>
        /// <summary>Sideways position of the locomotive (cells from the rail column edge) for the picture it shows.</summary>
        private float EngineAcross(bool comingBack) =>
            engineSprite == null ? locomotiveAcross : comingBack ? OwnEngineBackAcross : OwnEngineAcross;

        /// <summary>World position of the locomotive's pivot (previews).</summary>
        public Vector3 EnginePosition => _renderer != null ? _renderer.transform.position : transform.position;

        /// <summary>Where the locomotive and the wagons stand across the track, in cells from the rail column edge (tests).</summary>
        public (float engine, float wagons) AcrossNow() =>
            (EngineAcross(_facing < 0f && engineBackSprite != null), UsesPictures ? PictureWagonAcross : WagonAcross);

        private Vector3 PointAt(float y, float across)
        {
            EnsurePath();
            var p = _path.PointAt(y - portalY);
            var origin = (Vector2)grid.FootprintAnchorWorld(new GridCoord(0, 0));
            var world = origin + grid.AxisY * p.y + grid.AxisX * (p.x + across);
            return new Vector3(world.x, world.y, 0f);
        }

        private void EnsurePath()
        {
            if (_path != null) return;
            _path = new TrainPath(new[] { new Vector2(railColumn, portalY), new Vector2(railColumn, ExitY + 20f) });
        }

        /// <summary>
        /// Draw order of the train. Things are drawn by their ground point, and the station's is lower on the screen than most wagons',
        /// so the platform would be drawn over them although the track runs in FRONT of it. Wherever the train is beside the station
        /// it is therefore drawn one step above the station (and above its own lid and so on).
        /// </summary>
        private int OrderNear(Vector3 position)
        {
            if (train == null || !train.TryGetStationView(out var station) || station.SpriteRenderer == null) return 0;
            var area = station.SpriteRenderer.bounds;
            area.Expand(new Vector3(1.2f, 1.2f, 100f));
            return area.Contains(new Vector3(position.x, position.y, area.center.z)) ? station.SpriteRenderer.sortingOrder + 1 : 0;
        }

        /// <summary>
        /// Puts the whole train along the path with its lower end at <paramref name="y"/>. The locomotive is at the end the train faces
        /// (up-left); a train facing down-right shows the extra locomotive picture at its lower end, or without one keeps the locomotive
        /// at the upper end (the train is reversing). Every wagon is a fixed spacing from the locomotive.
        /// </summary>
        private void Place(float y)
        {
            _y = y;
            RefreshWagons();
            int n = _wagons.Count;
            bool engineLow = _facing < 0f && engineBackSprite != null;
            float engineY = engineLow ? y : y + n * Pitch - (engineSprite != null ? EngineLeadPull : 0f);
            var wanted = engineLow ? engineBackSprite : _locomotive;
            if (_renderer.sprite != wanted) _renderer.sprite = wanted;
            _renderer.transform.position = PointAt(engineY, EngineAcross(engineLow));
            _renderer.sortingOrder = OrderNear(_renderer.transform.position);
            for (int k = 0; k < n; k++)
            {
                var w = _wagons[k];
                float wagonY = engineLow ? y + LocomotiveCells + (engineSprite != null ? EngineBackPush : 0f) + k * Pitch : y + (n - 1 - k) * Pitch;
                w.Body.transform.position = PointAt(wagonY, UsesPictures ? PictureWagonAcross : WagonAcross);
                int order = OrderNear(w.Body.transform.position);
                w.Body.sortingOrder = order;
                w.Cap.sortingOrder = order + 2;
                if (w.Cargo != null) w.Cargo.sortingOrder = order + 1;
            }
        }

        private void SetVisible(bool visible)
        {
            if (_renderer == null) return;
            _renderer.enabled = visible;
            foreach (var w in _wagons) w.Body.enabled = visible;
            if (!visible)
                foreach (var w in _wagons)
                {
                    EndCap(w);
                    if (w.Cargo != null) w.Cargo.enabled = false;
                }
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

            var phase = train != null && train.Train != null ? train.Train.Phase : TrainPhase.Turnaround;
            bool returning = IsReturningTrain(phase);
            for (int k = 0; k < n; k++)
            {
                var w = _wagons[k];
                var look = LookFor(k);
                if (returning)
                {
                    // v0.45.20: open yellow wagons, each with the reward it brings inside until it is collected.
                    if (!w.Returning || look != w.Look) EndCap(w);
                    w.Returning = true;
                    w.Look = look;
                    w.Body.sprite = wagonReturn;
                    var cargo = look == TrainSprites.WagonLook.Loaded || look == TrainSprites.WagonLook.Available ? CargoFor(k) : null;
                    SetCargo(w, cargo);
                    continue;
                }

                if (w.Returning)
                {
                    w.Returning = false;
                    w.Look = (TrainSprites.WagonLook)(-1);
                    SetCargo(w, null);
                }

                if (look == w.Look) continue;

                var before = w.Look;
                w.Look = look;
                bool standing = _preview == null && _frozen == null && _visual == Visual.Standing && w.Body.enabled && !MotionPreferences.ReduceMotion && UsesPictures;
                if (standing && look == TrainSprites.WagonLook.Loaded && (before == TrainSprites.WagonLook.Available || before == TrainSprites.WagonLook.Empty))
                {
                    // Loaded: the lid drops onto the open box; the closed picture takes over when it has landed.
                    w.Body.sprite = wagonEmpty;
                    BeginCap(w, false);
                }
                else if (standing && phase == TrainPhase.Collecting && look == TrainSprites.WagonLook.Empty && before == TrainSprites.WagonLook.Loaded)
                {
                    // Collected: the lid lifts off and the open, empty box stays.
                    w.Body.sprite = wagonEmpty;
                    BeginCap(w, true);
                }
                else
                {
                    EndCap(w);
                    w.Body.sprite = SpriteFor(look);
                }
            }
        }

        /// <summary>v0.45.20: the train coming back (on its way, at the platform until collected, and driving off into the mountain).</summary>
        private bool IsReturningTrain(TrainPhase phase)
        {
            if (wagonReturn == null || !UsesPictures) return false;
            if (_preview != null) return _facing < 0f;
            if (_visual == Visual.Returning) return true;
            if (_visual == Visual.Standing) return phase == TrainPhase.Collecting;
            return _frozen != null && (_visual == Visual.DepartingToMountain || _visual == Visual.InsideTunnel);
        }

        private Sprite CargoFor(int index)
        {
            if (_preview != null) return previewCargo != null && previewCargo.Length > 0 ? previewCargo[index % previewCargo.Length] : coinIcon;
            var icon = train != null ? train.RewardIconFor(index) : null;
            return icon != null ? icon : coinIcon;
        }

        /// <summary>Puts <paramref name="icon"/> inside the open wagon's box (about half its width), or empties it.</summary>
        private void SetCargo(Wagon w, Sprite icon)
        {
            if (w.Cargo == null) return;
            w.Cargo.enabled = icon != null && w.Body.enabled;
            if (icon == null || w.Cargo.sprite == icon) return;
            w.Cargo.sprite = icon;
            float width = Mathf.Max(0.01f, icon.bounds.size.x);
            float s = CargoWidth / width;
            w.Cargo.transform.localScale = new Vector3(s, s, 1f);
            // Its middle on the middle of the box's opening (whatever the icon's own pivot).
            var mid = icon.bounds.center * s;
            w.Cargo.transform.localPosition = new Vector3(-mid.x, CargoMiddle - mid.y, 0f);
        }

        // Inside the yellow wagon (its own units, before the wagon's scale): the middle of the box's opening above the wagon's
        // ground point, and how wide the item is drawn.
        private const float CargoMiddle = 0.3f;
        private const float CargoWidth = 0.55f;

        /// <summary>True when a wagon shows the open returning wagon (tests).</summary>
        public bool WagonIsReturning(int index) => index >= 0 && index < _wagons.Count && _wagons[index].Returning;

        /// <summary>The item shown inside a wagon, or null (tests).</summary>
        public Sprite CargoOfWagon(int index) =>
            index >= 0 && index < _wagons.Count && _wagons[index].Cargo != null && _wagons[index].Cargo.enabled ? _wagons[index].Cargo.sprite : null;

        private TrainSprites.WagonLook LookFor(int index)
        {
            if (_preview != null) return _preview[Mathf.Min(index, _preview.Length - 1)];
            if (_frozen != null) return _frozen[Mathf.Min(index, _frozen.Length - 1)];
            if (_visual == Visual.ReturningFromMountain) return TrainSprites.WagonLook.Empty; // empty boxes come out of the mountain
            var t = train != null ? train.Train : null;
            if (t == null || index >= t.Crates.Count) return TrainSprites.WagonLook.Empty;
            var crate = t.Crates[index];
            switch (t.Phase)
            {
                case TrainPhase.Loading:
                    if (crate.Filled) return TrainSprites.WagonLook.Loaded;
                    return train.HasItemsFor(index) ? TrainSprites.WagonLook.Available : TrainSprites.WagonLook.Empty;
                case TrainPhase.Away:
                case TrainPhase.Collecting:
                    return crate.RewardPending ? TrainSprites.WagonLook.Loaded : TrainSprites.WagonLook.Empty; // closed until its reward is collected
                default:
                    return TrainSprites.WagonLook.Empty;
            }
        }

        // ------------------------------------------------------------------ The lids

        private static void SetCapHeight(Wagon w, float height) => w.Cap.transform.localPosition = new Vector3(0f, height, 0f);

        private void BeginCap(Wagon w, bool rising)
        {
            w.CapAge = 0f;
            w.CapRising = rising;
            w.Cap.sprite = wagonCap;
            w.Cap.color = Color.white;
            w.Cap.enabled = true;
            SetCapHeight(w, rising ? 0f : CapStartHeight);
        }

        private void EndCap(Wagon w)
        {
            w.CapAge = -1f;
            w.CapRising = false;
            if (w.Cap == null) return;
            w.Cap.enabled = false;
            w.Cap.color = Color.white;
        }

        /// <summary>Drops, bounces and settles the lids of wagons that were just loaded; lifts the lids of wagons that were just collected.</summary>
        private void StepCaps(float dt)
        {
            foreach (var w in _wagons)
            {
                if (w.CapAge < 0f) continue;
                float before = w.CapAge;
                w.CapAge += dt;
                float t = w.CapAge;

                if (w.CapRising)
                {
                    if (t >= CapRiseSeconds) { EndCap(w); continue; }
                    float k = t / CapRiseSeconds;
                    SetCapHeight(w, CapStartHeight * 0.9f * (1f - (1f - k) * (1f - k)));
                    w.Cap.color = new Color(1f, 1f, 1f, 1f - k);
                    continue;
                }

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

        // ------------------------------------------------------------------ Smoke

        /// <summary>Puffs of smoke from the locomotive's chimney while it drives.</summary>
        private void EmitSmoke(float dt)
        {
            if (_smoke == null || _renderer == null || !_renderer.enabled || _movement.Speed < 0.3f) return;
            _nextPuff -= dt;
            if (_nextPuff > 0f) return;
            _nextPuff = Mathf.Lerp(0.35f, 0.14f, Mathf.Clamp01(_movement.Speed / Mathf.Max(0.1f, departureSpeed)));
            var bounds = _renderer.bounds;
            var chimney = new Vector3(bounds.min.x + bounds.size.x * 0.3f, bounds.max.y - bounds.size.y * 0.04f, 0f);
            var drift = (Vector3)(-grid.AxisY.normalized * (_movement.Direction >= 0f ? 1f : -1f) * 0.25f);
            _smoke.Emit(chimney, new Vector3(0f, 0.55f, 0f) + drift, 0.9f, 0.1f, 0.34f, 0.5f, new Color(0.88f, 0.88f, 0.9f));
        }

        // ------------------------------------------------------------------ Parts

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
                _smoke = new GameObject("TrainSmoke").AddComponent<DustPuffs>();
                _smoke.transform.SetParent(transform, false);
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

            var cargoGo = new GameObject("Cargo");
            cargoGo.transform.SetParent(go.transform, false);
            var cargo = cargoGo.AddComponent<SpriteRenderer>();
            cargo.sortingLayerName = SortingLayers.Objects;
            cargo.spriteSortPoint = SpriteSortPoint.Pivot;
            cargo.maskInteraction = SpriteMaskInteraction.VisibleInsideMask;
            cargo.sortingOrder = 1;
            cargo.enabled = false;
            return new Wagon { Body = body, Cap = cap, Cargo = cargo };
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

            const float size = 160f;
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
