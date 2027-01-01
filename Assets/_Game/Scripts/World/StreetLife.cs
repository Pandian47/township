using System.Collections.Generic;
using TownBuilder.Domain;
using UnityEngine;
using UnityEngine.Tilemaps;

namespace TownBuilder
{
    /// <summary>
    /// Pedestrians and cars moving along the roads. Purely cosmetic: they walk a graph built from the road tilemap
    /// (cell to neighbouring road cell, avoiding U-turns unless at a dead end), pedestrians on the side of the road and cars
    /// in the right-hand lane. The pedestrians are the rendered walkers (<see cref="WalkerType"/>).
    /// </summary>
    public sealed class StreetLife : MonoBehaviour
    {
        [SerializeField] private IsoGrid grid;
        [SerializeField] private Tilemap roadTilemap;
        [Tooltip("v0.45.15: cells with no road drawn that still join the roads (the tunnel through the mountain): walked and driven through, nobody starts there.")]
        [SerializeField] private Vector2Int[] passageCells = new Vector2Int[0];
        [Tooltip("Car seen from the front / back, along the grid X axis (pivot at the bottom corner). Used when no vehicle types are set.")]
        [SerializeField] private Sprite carFront;
        [SerializeField] private Sprite carBack;

        /// <summary>v0.44.5: a kind of vehicle on the roads (car, van, shop van, ambulance, fire engine).</summary>
        [System.Serializable]
        public sealed class VehicleType
        {
            public string id;
            [Tooltip("Driving towards the viewer (nose at the lower left), pivot at the rear bottom corner.")]
            public Sprite front;
            [Tooltip("Driving away (rear at the lower left).")]
            public Sprite back;
            [Tooltip("Length along the road and width across it, in cells (centres the vehicle in its lane).")]
            public float length = 0.98f;
            public float width = 0.52f;
            [Tooltip("How often it appears compared with the others.")]
            [Min(0f)] public float weight = 1f;
        }

        [SerializeField] private VehicleType[] vehicleTypes = new VehicleType[0];

        /// <summary>
        /// v0.45.26: a walker rendered from a 3D character (Tools/blender/mixamo_walker_sprites.py, imported with
        /// Greenly > Art > Import Rendered Walkers). Front and back sheets with a looping "walk" and a one-off "turn" (180 degrees).
        /// The walking speed comes from the stride measured in the render, so the feet stay planted on the road.
        /// v0.45.32: sheets with the root-motion clips "turn_left", "turn_right", "walk_stop" and "turn_back" (the catwalk boy)
        /// turn with them at junctions, bends and dead ends instead (see WalkManeuver); "turn" is then not needed.
        /// </summary>
        [System.Serializable]
        public sealed class WalkerType
        {
            public string id;
            [Tooltip("Walking towards the viewer, to the lower left (mirrored for the lower right). Clips: walk, turn.")]
            public CharacterAnimation front;
            [Tooltip("Walking away, to the upper left (mirrored for the upper right). Clips: walk, turn.")]
            public CharacterAnimation back;
            [Tooltip("How many of them walk the roads.")]
            [Min(0)] public int count = 1;
            [Tooltip("Size on screen (1 = as rendered).")]
            [Min(0.1f)] public float scale = 1f;
            [Tooltip("Plays the walk faster or slower; the walking speed follows, so the feet never slide.")]
            [Min(0.1f)] public float animationSpeed = 1f;
            [Tooltip("Walk frame to carry on from after the turn (the turn ends in the middle of a step).")]
            [Min(0)] public int walkFrameAfterTurn = 8;
            [Tooltip("v0.45.27: seconds of walking between stops (a random time between X and Y each time).")]
            public Vector2 walkSeconds = new Vector2(8f, 20f);
            [Tooltip("v0.45.27: what they stop to do (one picked at random by weight). Empty = they never stop.")]
            public WalkerActivity[] activities = new WalkerActivity[0];
            [Tooltip("v0.45.28: the road cell the first one starts on. (-1, -1) or a cell that is not road = a random road cell.")]
            public Vector2Int spawnCell = new Vector2Int(-1, -1);
            [Tooltip("v0.45.33: the activity (one of Activities, by id) they do standing at the kerb before crossing a road. " +
                     "Empty, or one they do not have = they cross without waiting.")]
            public string crossingActivity = "idle";
            [Tooltip("v0.45.33: how long they wait before crossing, in seconds (a random time between X and Y each time).")]
            public Vector2 crossingWaitSeconds = new Vector2(1f, 2.5f);
            [Tooltip("v0.45.64: how often they stop at the kerb before a crossing (0..1, rolled at each crossing); the rest cross straight away.")]
            [Range(0f, 1f)] public float crossingWaitChance = 0.5f;
            [Tooltip("v0.45.34: the walker type (by id) that walks beside each of these as a pair (the talking couple); its own " +
                     "Count is usually 0. They go where this one goes and stop when it stops, each doing their own clips of the " +
                     "same activity id. Empty = walks alone. A pair turns corners the plain way (no root-motion turns).")]
            public string companionId = "";
            [Tooltip("v0.45.34: how far apart the pair walk across the pavement, in cells (this one on the outer side).")]
            [Min(0f)] public float companionGap = 0.1f;
        }

        /// <summary>
        /// v0.45.27: something a rendered walker stops to do: a looping clip between an "into" and an "out of" transition
        /// clip, all in the walker's front and back sheets. Today only "idle" (Standing Idle). More (thinking, looking
        /// around, waving, talking, stretching...) are new entries with their own clips: render them, add a row here.
        /// </summary>
        [System.Serializable]
        public sealed class WalkerActivity
        {
            public string id = "idle";
            [Tooltip("The looping clip played while doing it.")]
            public string clip = "idle";
            [Tooltip("Transition from the walk into it (played once, standing still).")]
            public string enterClip = "stop";
            [Tooltip("Transition from it back into the walk (played once, standing still).")]
            public string exitClip = "start";
            [Tooltip("How long it lasts, in seconds (a random time between X and Y each time).")]
            public Vector2 seconds = new Vector2(3f, 8f);
            [Tooltip("How often it is picked compared with the other activities.")]
            [Min(0f)] public float weight = 1f;
            [Tooltip("Frames per second of the looping clip (the transitions play at the walk's rate).")]
            [Min(1f)] public float fps = 8f;
        }

        [Header("Animated walkers (v0.45.26)")]
        [SerializeField] private WalkerType[] walkerTypes = new WalkerType[0];
        [Tooltip("v0.45.6: other walkers (the street dog) that get the same drawing order in front of buildings.")]
        [SerializeField] private SpriteRenderer[] alsoSort = new SpriteRenderer[0];
        [SerializeField] private int cars = 4;
        [Tooltip("Cells per second; a walker whose render has no measured stride walks at 0.3 x this.")]
        [SerializeField] private float walkSpeed = 0.55f;
        [SerializeField] private float driveSpeed = 0.55f; // v0.45.66: slower again at the owner's request (0.9; v0.44.8 was 1.9)
        [Tooltip("Sideways offset from the road centre, in cells: walkers on the pavement, cars in the right-hand lane.")]
        // v0.45.31: on the asphalt road's slab pavement, clear of the curb (RoadTileBuilder.PavementWalkCells; was 0.36, on the curb).
        [SerializeField] private float sidewalkOffset = 0.40f; // v0.45.62: middle of the wider raised walkway
        [SerializeField] private float laneOffset = 0.2f; // v0.44.8: the smaller vehicles keep to their half of the road
        [Tooltip("v0.45.65: half the asphalt's width, in cells (RoadTileBuilder.RoadHalf / 2). A vehicle's lane is moved in so its " +
                 "outer side stays on the asphalt, never on the curb.")]
        [SerializeField] private float asphaltHalf = 0.31f;

        /// <summary>v0.45.65: space kept between a vehicle's outer side and the curb, in cells.</summary>
        private const float CurbClearance = 0.02f;

        /// <summary>v0.45.65: how far right of the road's middle this vehicle drives: its lane, or nearer the middle for a wide one.</summary>
        private float LaneOf(Agent a) => LaneForWidth(a.Vehicle != null ? a.Vehicle.width : CarWidth);

        /// <summary>The lane a vehicle type drives in (tests).</summary>
        public float LaneFor(VehicleType v) => LaneForWidth(v.width);

        private float LaneForWidth(float width) => Mathf.Max(0f, Mathf.Min(laneOffset, asphaltHalf - CurbClearance - width * 0.5f));

        // Fallback car (no vehicle types): footprint 1.3 long (X) × 0.7 wide (Y) cells.
        private const float CarLength = 1.3f, CarWidth = 0.7f;

        private sealed class Agent
        {
            public bool IsCar;
            public VehicleType Vehicle;
            public float CarWait;          // v0.45.63: seconds this vehicle has been standing (giving way)
            public float Clock;
            public int ShownFrame = -1;
            public SpriteRenderer Renderer;
            public GridCoord From, To;
            public float T;
            public float Side; // +1 / -1: which side of the road a walker is on
            public Vector3 Feet;     // v0.45.6: where they stand (the holder moves to their sorting point)
            public Vector3 ArtLocal; // the picture's offset from the feet
            // v0.45.26: rendered walkers.
            public WalkerType Walker;
            public float Speed;            // cells per second (from the measured stride)
            public float Fps;
            public CharacterAnimation Shown; // the sheet on screen now (front or back)
            public float TurnLeft;         // seconds of the 180-degree turn still to play (0 = walking)
            public float TurnClock;
            public CharacterAnimation TurnSheet;
            public bool TurnFlip;
            public int Turns;
            public Vector2 SideOffset;     // the pavement offset shown now (glides round corners)
            public bool SideReady;
            public float SideGlide;        // how far SideOffset may move this step (world units)
            // v0.45.27: walking and stopping.
            public StrollSchedule Schedule;
            public WalkerActivity Doing;       // the activity's clips while stopped
            public CharacterAnimation StopSheet; // sheet and mirroring kept while stopped (they keep facing the same way)
            public bool StopFlip;
            // v0.45.32: root-motion turns (walkers whose sheets have turn_left, turn_right, walk_stop and turn_back).
            public bool Maneuvers;
            public readonly List<GridCoord> Route = new List<GridCoord>(); // the next cells after To (two ahead)
            public float ClockRate = 1f;      // walk playback rate (lines the walk up with the next clip's first frame)
            public string Move;               // the root-motion clip playing now (null = walking)
            public CharacterAnimation MoveSheet;
            public bool MoveFlip;
            public float MoveClock;
            public Vector3 MoveOrigin;        // where the feet were when the clip started
            public WalkTurn MoveTurn;
            public bool SkipTurnAtTo;         // the clip at To could not start cleanly: round the corner the old way
            public bool WaitedAtTo;           // v0.45.33: already stood at the kerb before crossing at To
            // v0.45.34: walking as a pair (the talking couple).
            public float PathOffset;          // distance from the road's middle, in cells (sidewalkOffset when walking alone)
            public Agent Partner;             // the leader's companion
            public Agent Leader;              // the companion's leader (he goes where she goes, on her schedule)
            public string FaceSide = "";      // v0.45.35: "_L" / "_R": the activity's clips turned to face the partner (sheet's own left/right)
            // v0.45.61 (developer mode): picked up with the mouse or a finger.
            public bool Held;                 // carried: frozen on their last frame, drawn over everything, not walking
            public Vector3 HeldOffset;        // the feet's offset from the pointer (leader) or from the leader's feet (companion)
        }

        /// <summary>v0.45.32: the clips a walker needs (in both sheets) to turn with root motion.</summary>
        private static readonly string[] ManeuverClips = { "turn_left", "turn_right", "walk_stop", "turn_back" };

        /// <summary>v0.45.32: a walker is kept from stopping (activity) this close (cells) to a turn's start point.</summary>
        private const float StopClearOfTurnCells = 1.25f;

        private readonly Dictionary<string, int> _movesPlayed = new Dictionary<string, int>();

        /// <summary>v0.45.32: a walker's route state in words (test failure messages).</summary>
        public string DescribeWalker(string id)
        {
            foreach (var a in _agents)
                if (a.Walker != null && a.Walker.id == id)
                    return $"from {a.From} to {a.To} T {a.T:0.###} side {a.Side} move {a.Move ?? "-"} ({a.MoveClock * a.Fps:0.#} frames, origin {GridPoint(a.MoveOrigin)}) " +
                           $"route {string.Join(" ", a.Route)} skip {a.SkipTurnAtTo} sideOffset {GridVector(a.SideOffset)} " +
                           $"neighbours of To {string.Join(" ", Neighbours(a.To))}";
            return id + ": none";
        }

        /// <summary>v0.45.32: corners rounded the old way because the walk could not be lined up with the turn clip (tests).</summary>
        public int TurnsSkipped { get; private set; }

        /// <summary>v0.45.32: the worst walk-frame mismatch seen when a clip started (0 = always on the clip's first frame; tests).</summary>
        public float WorstEntryError { get; private set; }

        /// <summary>v0.45.32: how often each root-motion clip was started (tests, previews).</summary>
        public int MovesPlayed(string clip) => _movesPlayed.TryGetValue(clip, out var n) ? n : 0;

        /// <summary>v0.45.33: the same for one walker type.</summary>
        public int MovesPlayed(string walkerId, string clip) => MovesPlayed(walkerId + "/" + clip);

        private void CountMove(Agent a, string clip)
        {
            _movesPlayed[clip] = MovesPlayed(clip) + 1;
            string key = a.Walker.id + "/" + clip;
            _movesPlayed[key] = MovesPlayed(key) + 1;
        }

        /// <summary>v0.45.27: a walker stops only this far (world units) from any other pedestrian (never blocks them).</summary>
        private const float StopClearance = 0.4f;

        /// <summary>v0.45.26: how fast a walker's pavement offset glides round a corner (world units per second).</summary>
        private const float CornerGlideSpeed = 0.6f;

        private readonly List<GridCoord> _roadCells = new List<GridCoord>();
        private readonly HashSet<GridCoord> _road = new HashSet<GridCoord>();
        private readonly List<Agent> _agents = new List<Agent>();
        private Town _town;
        private GameContent _content;
        private System.Random _random = new System.Random();
        private readonly List<DepthShape> _footprints = new List<DepthShape>();
        private readonly Dictionary<string, float> _artHeights = new Dictionary<string, float>();

        /// <summary>v0.45.26: rendered walkers (the catwalk boy) on the roads.</summary>
        public int Walkers => _agents.FindAll(a => a.Walker != null).Count;

        /// <summary>v0.45.34: the walker types (tests, previews).</summary>
        public IReadOnlyList<WalkerType> WalkerTypes => walkerTypes;

        /// <summary>v0.45.35: which way (sheet's own "_L" / "_R") each of a pair turned for their last stop (tests).</summary>
        public IEnumerable<(string leaderSide, string companionSide)> PairFaceSides()
        {
            foreach (var a in _agents)
                if (a.Partner != null)
                    yield return (a.FaceSide, a.Partner.FaceSide);
        }

        /// <summary>v0.45.34: where each walking pair stand now: the leader's and the companion's feet (tests).</summary>
        public IEnumerable<(string leader, string companion, Vector3 leaderFeet, Vector3 companionFeet)> Pairs()
        {
            foreach (var a in _agents)
                if (a.Partner != null)
                    yield return (a.Walker.id, a.Partner.Walker.id, a.Feet, a.Partner.Feet);
        }

        /// <summary>v0.45.26: each rendered walker: its type, picture, where it stands, whether it is turning, how often it turned (tests, previews).</summary>
        public IEnumerable<(string id, Sprite sprite, bool flipX, Vector3 feet, bool turning, int turns, float speed, StrollState state, int stops)> WalkerStates()
        {
            foreach (var a in _agents)
                if (a.Walker != null)
                    yield return (a.Walker.id, a.Renderer.sprite, a.Renderer.flipX, a.Feet, a.TurnLeft > 0f || a.Move != null, a.Turns, a.Speed,
                        a.Schedule != null ? a.Schedule.State : StrollState.Walking, a.Schedule != null ? a.Schedule.Stops : 0);
        }

        public int Cars => _agents.FindAll(a => a.IsCar).Count;

        /// <summary>Kinds of vehicle on the road now (tests).</summary>
        public IEnumerable<string> VehicleKinds()
        {
            foreach (var a in _agents)
                if (a.IsCar) yield return a.Vehicle != null ? a.Vehicle.id : "car";
        }

        public IReadOnlyList<VehicleType> VehicleTypes => vehicleTypes;

        private VehicleType PickVehicle()
        {
            if (vehicleTypes == null || vehicleTypes.Length == 0) return null;
            float total = 0f;
            foreach (var v in vehicleTypes) if (v != null && v.front != null) total += v.weight;
            if (total <= 0f) return null;
            float r = (float)_random.NextDouble() * total;
            foreach (var v in vehicleTypes)
            {
                if (v == null || v.front == null) continue;
                r -= v.weight;
                if (r <= 0f) return v;
            }

            return vehicleTypes[vehicleTypes.Length - 1];
        }
        public int RoadCellCount => _roadCells.Count;

        /// <summary>World positions of all agents (tests).</summary>
        public IEnumerable<Vector3> Positions()
        {
            foreach (var a in _agents) yield return a.Feet;
        }

        public void Initialize(Town town, GameContent content, int? seed = null)
        {
            _town = town;
            _content = content;
            if (seed.HasValue) _random = new System.Random(seed.Value);
            BuildGraph();
            for (int i = 0; i < cars; i++) SpawnCar();
            SpawnWalkers();
        }

        /// <summary>Road cells around <paramref name="cell"/> that a walker can step to.</summary>
        public List<GridCoord> Neighbours(GridCoord cell)
        {
            var list = new List<GridCoord>(4);
            foreach (var n in new[] { new GridCoord(cell.X + 1, cell.Y), new GridCoord(cell.X - 1, cell.Y), new GridCoord(cell.X, cell.Y + 1), new GridCoord(cell.X, cell.Y - 1) })
                if (_road.Contains(n)) list.Add(n);
            return list;
        }

        public bool IsRoad(GridCoord cell) => _road.Contains(cell);

        /// <summary>After landscape painting: re-reads the roads and moves anyone left off-road onto a road.</summary>
        public void RefreshRoads()
        {
            BuildGraph();
            foreach (var a in _agents)
            {
                bool lost = !_road.Contains(a.From) || !_road.Contains(a.To);
                a.Renderer.enabled = _roadCells.Count > 0;
                if (a.Leader != null) continue; // v0.45.34: a companion follows his leader wherever she is put
                if (a.Maneuvers && (lost || a.Route.Exists(c => !_road.Contains(c))))
                {
                    // v0.45.32: the road ahead changed: drop the planned route (and any turn in progress).
                    a.Move = null;
                    a.Route.Clear();
                    a.SkipTurnAtTo = false;
                }

                if (a.Maneuvers && !lost && _roadCells.Count > 0) EnsureRoute(a);
                if (!lost || _roadCells.Count == 0) continue;
                var c = _roadCells[_random.Next(_roadCells.Count)];
                a.From = a.To = c;
                a.T = 0f;
                if (a.Maneuvers) EnsureRoute(a);
            }
        }

        private void BuildGraph()
        {
            _road.Clear();
            _roadCells.Clear();
            if (roadTilemap == null) return;
            var b = roadTilemap.cellBounds;
            for (int x = b.xMin; x < b.xMax; x++)
            for (int y = b.yMin; y < b.yMax; y++)
            {
                if (!roadTilemap.HasTile(new Vector3Int(x, y, 0))) continue;
                var c = new GridCoord(x, y);
                _road.Add(c);
                _roadCells.Add(c);
            }

            // v0.45.15: passages (the tunnel through the mountain) join the road network; walkers only start on real road.
            if (passageCells == null) return;
            foreach (var c in passageCells) _road.Add(new GridCoord(c.x, c.y));
        }

        /// <summary>True when the road network includes this cell (tests).</summary>
        public bool IsWalkable(GridCoord cell) => _road.Contains(cell);

        private bool SpawnCar()
        {
            if (_roadCells.Count == 0) return false;
            var vehicle = PickVehicle();
            var sprite = vehicle != null ? vehicle.front : carFront;
            if (sprite == null) return false;

            var start = _roadCells[_random.Next(_roadCells.Count)];
            var next = Neighbours(start);
            if (next.Count == 0) return false;

            var holder = new GameObject("Car");
            holder.transform.SetParent(transform, false);
            AddSortingGroup(holder);
            var art = new GameObject("Sprite");
            art.transform.SetParent(holder.transform, false);
            var sr = art.AddComponent<SpriteRenderer>();
            sr.sprite = sprite;
            sr.sortingLayerName = SortingLayers.Objects;
            sr.spriteSortPoint = SpriteSortPoint.Pivot;

            var agent = new Agent
            {
                IsCar = true, Vehicle = vehicle, Renderer = sr, From = start, To = next[_random.Next(next.Count)],
                T = (float)_random.NextDouble(), Side = _random.Next(2) == 0 ? 1f : -1f, Speed = driveSpeed,
            };
            _agents.Add(agent);
            Place(agent);
            return true;
        }

        /// <summary>v0.45.26: every rendered walker type, Count of each, started away from the other animated walkers.</summary>
        private void SpawnWalkers()
        {
            if (walkerTypes == null) return;
            foreach (var w in walkerTypes)
                if (w != null)
                    for (int i = 0; i < w.count; i++)
                        SpawnWalker(w);
        }

        private bool SpawnWalker(WalkerType w)
        {
            if (w.front == null || w.front.Frames.Count == 0 || !w.front.TryGetClip("walk", out var walk) || _roadCells.Count == 0) return false;
            // Natural spacing: a start cell at least 5 cells from the other walkers (best of a few tries).
            GridCoord start = _roadCells[_random.Next(_roadCells.Count)];
            for (int tries = 0; tries < 12 && TooClose(start); tries++) start = _roadCells[_random.Next(_roadCells.Count)];
            // v0.45.28: a fixed start cell for the first of this type, when it is on the road.
            var fixedCell = new GridCoord(w.spawnCell.x, w.spawnCell.y);
            if (_road.Contains(fixedCell) && !_agents.Exists(o => o.Walker == w)) start = fixedCell;
            var next = Neighbours(start);
            if (next.Count == 0) return false;
            var sr = CreateWalkerRenderer(w, walk);
            float fps = Mathf.Max(1f, w.front.FramesPerSecond * w.animationSpeed);
            float axis = grid.AxisX.magnitude;
            // The render's stride (sheet pixels per frame) at this size and frame rate, in cells per second: the feet stay planted.
            float worldPerSecond = w.front.RunStrideWorld * w.scale * fps;
            var agent = new Agent
            {
                Walker = w, Renderer = sr, From = start, To = next[_random.Next(next.Count)], Fps = fps,
                Speed = axis > 1e-5f && worldPerSecond > 0f ? worldPerSecond / axis : walkSpeed * 0.3f,
                T = (float)_random.NextDouble(), Side = _random.Next(2) == 0 ? 1f : -1f,
                Clock = (float)_random.NextDouble() * walk.frameCount / fps, // not in step with anyone else
            };
            agent.Schedule = BuildSchedule(w, fps);
            agent.PathOffset = sidewalkOffset;
            var companion = FindWalkerType(w.companionId);
            // v0.45.34: a pair turns corners the plain way (the companion cannot follow her root-motion clips).
            agent.Maneuvers = companion == null && HasManeuvers(w);
            if (agent.Maneuvers) EnsureRoute(agent);
            _agents.Add(agent);
            Place(agent);
            AnimateWalker(agent, 0f);
            if (companion != null) SpawnCompanion(agent, companion);
            return true;
        }

        private SpriteRenderer CreateWalkerRenderer(WalkerType w, CharacterAnimation.Clip walk)
        {
            var holder = new GameObject("Walker_" + w.id);
            holder.transform.SetParent(transform, false);
            AddSortingGroup(holder);
            var art = new GameObject("Sprite");
            art.transform.SetParent(holder.transform, false);
            art.transform.localScale = new Vector3(w.scale, w.scale, 1f);
            var sr = art.AddComponent<SpriteRenderer>();
            sr.sprite = w.front.Frames[walk.firstFrame];
            sr.sortingLayerName = SortingLayers.Objects;
            sr.spriteSortPoint = SpriteSortPoint.Pivot;
            return sr;
        }

        /// <summary>v0.45.34: the walker type with this id (not alone: null for an empty id or an unknown one).</summary>
        private WalkerType FindWalkerType(string id)
        {
            if (string.IsNullOrEmpty(id) || walkerTypes == null) return null;
            foreach (var t in walkerTypes)
                if (t != null && t.id == id && t.front != null && t.front.Frames.Count > 0 && t.front.TryGetClip("walk", out _))
                    return t;
            return null;
        }

        /// <summary>
        /// v0.45.34: the companion of a walking pair, beside <paramref name="leader"/> across the pavement (she on the outer
        /// side). His walk plays at the frame rate that makes his stride cover her speed, so neither slides.
        /// </summary>
        private void SpawnCompanion(Agent leader, WalkerType w)
        {
            if (!w.front.TryGetClip("walk", out var walk)) return;
            float strideWorld = w.front.RunStrideWorld * w.scale;
            float fps = (float)WalkingPair.CompanionFps(leader.Speed * grid.AxisX.magnitude, strideWorld);
            if (fps <= 0f) fps = Mathf.Max(1f, w.front.FramesPerSecond * w.animationSpeed);
            float half = leader.Walker.companionGap * 0.5f;
            leader.PathOffset = sidewalkOffset + half;
            var f = new Agent
            {
                Walker = w, Renderer = CreateWalkerRenderer(w, walk), From = leader.From, To = leader.To, T = leader.T, Side = leader.Side,
                Fps = fps, Speed = leader.Speed, Schedule = leader.Schedule, Leader = leader, PathOffset = sidewalkOffset - half,
                Clock = (float)_random.NextDouble() * walk.frameCount / fps,
            };
            leader.Partner = f;
            _agents.Add(f);
            Place(leader);
            Place(f);
            AnimateWalker(f, 0f);
        }

        /// <summary>v0.45.34: the walk frame (from the walk clip's first) a walker's stop clip starts from, or -1.</summary>
        private static int StopWalkFrame(WalkerType w) =>
            w.front.StopFrame >= 0 && w.front.TryGetClip("walk", out var clip) ? w.front.StopFrame - clip.firstFrame : -1;

        private static int WalkCycle(WalkerType w) => w.front.TryGetClip("walk", out var clip) ? clip.frameCount : 0;

        /// <summary>
        /// v0.45.34: the companion goes exactly where his leader goes (her route, her T, her side of the road; his own line
        /// across the pavement) and stops when she stops, doing his own clips of her activity, from his own stop frame. While
        /// she looks for a spot to stop, his walk is lined up with hers (<see cref="WalkingPair.CompanionRate"/>).
        /// </summary>
        private void StepFollower(Agent f, float dt)
        {
            var l = f.Leader;
            var s = l.Schedule;
            f.From = l.From;
            f.To = l.To;
            f.T = l.T;
            f.Side = l.Side;
            f.SideGlide = dt * CornerGlideSpeed;
            if (s != null && !s.Moves)
            {
                if (f.Doing == null)
                {
                    f.Doing = FindActivity(f.Walker, s.Activity != null ? s.Activity.Id : null);
                    f.StopSheet = l.StopSheet == l.Walker.back && f.Walker.back != null ? f.Walker.back : f.Walker.front;
                    f.StopFlip = l.StopFlip;
                    f.FaceSide = FaceSuffix(!(l.Side > 0f), f.StopFlip); // v0.45.35: turn to her
                }

                AnimateWalker(f, 0f); // standing where he stopped, like her
                return;
            }

            if (f.Doing != null)
            {
                // Back into the walk on his stop frame (where his "out of" transition ends), as she does on hers.
                f.Doing = null;
                int stop = StopWalkFrame(f.Walker);
                if (stop >= 0) f.Clock = (stop + 0.5f) / f.Fps;
            }

            f.ClockRate = s != null && s.WantsToStop
                // (her walk has already moved on by this step: line him up from where she was when his step starts)
                ? (float)WalkingPair.CompanionRate((l.Clock - dt * l.ClockRate) * l.Fps, StopWalkFrame(l.Walker), WalkCycle(l.Walker), l.Fps,
                    f.Clock * f.Fps, StopWalkFrame(f.Walker), WalkCycle(f.Walker), f.Fps)
                : 1f;
            Place(f);
            AnimateWalker(f, l.TurnLeft > 0f ? 0f : dt);
        }

        /// <summary>
        /// v0.45.27: the walker's walk/stop timing, with only the activities its sheets have clips for. Its own random
        /// generator (seeded from the street's), so every walker draws independent durations.
        /// </summary>
        private StrollSchedule BuildSchedule(WalkerType w, float fps)
        {
            var list = new List<StrollActivity>();
            if (w.activities != null)
                foreach (var act in w.activities)
                {
                    if (act == null || !TryActivityClip(w.front, act.clip, "_L", out _)) continue;
                    float enter = TryActivityClip(w.front, act.enterClip, "_L", out var e) ? e.frameCount / fps : 0f;
                    float exit = TryActivityClip(w.front, act.exitClip, "_L", out var x) ? x.frameCount / fps : 0f;
                    list.Add(new StrollActivity(act.id, act.seconds.x, act.seconds.y, act.weight, enter, exit));
                }

            return new StrollSchedule(w.walkSeconds.x, w.walkSeconds.y, list, new System.Random(_random.Next()));
        }

        /// <summary>
        /// v0.45.35: an activity clip, turned to one side when the sheet has that version (the couple turn to face each other:
        /// "talking_L" / "talking_in_R" ...), otherwise the plain one.
        /// </summary>
        private static bool TryActivityClip(CharacterAnimation sheet, string name, string side, out CharacterAnimation.Clip clip)
        {
            if (!string.IsNullOrEmpty(side) && sheet.TryGetClip(name + side, out clip)) return true;
            return sheet.TryGetClip(name, out clip);
        }

        /// <summary>
        /// v0.45.35: the turned clips that face a walking pair towards each other. She walks on the outer line (further to the
        /// right-hand side of the road for Side +1), so on Side +1 she turns to her left and he to his right. The renders turn
        /// to the character's own left or right; a mirrored sheet (flipX) swaps them.
        /// </summary>
        private static string FaceSuffix(bool turnsLeft, bool flip) => turnsLeft != flip ? "_L" : "_R";

        private WalkerActivity FindActivity(WalkerType w, string id)
        {
            if (w.activities != null)
                foreach (var act in w.activities)
                    if (act != null && act.id == id) return act;
            return null;
        }

        /// <summary>The walk frame on screen now (0-based within the walk clip), or -1.</summary>
        private static int WalkFrame(Agent a)
        {
            if (!a.Walker.front.TryGetClip("walk", out var clip) || clip.frameCount <= 0) return -1;
            return (int)(a.Clock * a.Fps) % clip.frameCount;
        }

        /// <summary>
        /// v0.45.27: a good place and moment to stop: on the stop frame of the walk (feet passing, where the stop clip begins),
        /// not on or next to a crossing, and not within <see cref="StopClearance"/> of another pedestrian.
        /// </summary>
        private bool CanStopNow(Agent a)
        {
            int stop = a.Walker.front.StopFrame;
            if (stop >= 0 && a.Walker.front.TryGetClip("walk", out var clip) && WalkFrame(a) != stop - clip.firstFrame) return false;
            if (Neighbours(a.From).Count > 2 || Neighbours(a.To).Count > 2) return false;
            if (a.Maneuvers && NextManeuver(a, out _, out _) < StopClearOfTurnCells) return false; // v0.45.32
            // v0.45.34: a pair stop together only when he is on his stop frame too (his stop clip starts from that pose).
            var p = a.Partner;
            if (p != null && !WalkingPair.InStep(p.Clock * p.Fps, StopWalkFrame(p.Walker), WalkCycle(p.Walker))) return false;
            foreach (var o in _agents)
                if (o != a && o != p && !o.IsCar && (o.Feet - a.Feet).sqrMagnitude < StopClearance * StopClearance) return false;
            return true;
        }

        private bool TooClose(GridCoord cell)
        {
            foreach (var a in _agents)
                if (a.Walker != null && Mathf.Abs(a.To.X - cell.X) + Mathf.Abs(a.To.Y - cell.Y) < 5)
                    return true;
            return false;
        }

        /// <summary>
        /// v0.45.26: the walk loops without restarting at each road cell (one clock); front or back sheet and mirroring by the
        /// direction of travel. While turning back at a dead end the turn clip plays once, from the sheet and
        /// mirroring of the direction they were walking.
        /// </summary>
        private void AnimateWalker(Agent a, float dt)
        {
            var w = a.Walker;
            if (a.Schedule != null && !a.Schedule.Moves)
            {
                ShowActivity(a);
                return;
            }

            if (a.TurnLeft > 0f)
            {
                if (a.TurnSheet != null && a.TurnSheet.TryGetClip("turn", out var turn) && turn.frameCount > 0)
                {
                    int k = Mathf.Min(turn.frameCount - 1, (int)(a.TurnClock * a.Fps));
                    int f = turn.firstFrame + k;
                    if (f >= 0 && f < a.TurnSheet.Frames.Count && a.Renderer.sprite != a.TurnSheet.Frames[f]) a.Renderer.sprite = a.TurnSheet.Frames[f];
                    a.Renderer.flipX = a.TurnFlip;
                }

                return;
            }

            a.Clock += dt * a.ClockRate; // v0.45.32: rate 1 except while lining up with a turn
            int dx = a.To.X - a.From.X, dy = a.To.Y - a.From.Y;
            bool towardViewer = dx < 0 || dy < 0;
            var anim = towardViewer || w.back == null ? w.front : w.back;
            if (!anim.TryGetClip("walk", out var clip) || clip.frameCount <= 0) return;
            int frame = clip.firstFrame + (int)(a.Clock * a.Fps) % clip.frameCount;
            var sprite = frame >= 0 && frame < anim.Frames.Count ? anim.Frames[frame] : null;
            if (sprite != null && a.Renderer.sprite != sprite) a.Renderer.sprite = sprite;
            a.Shown = anim;
            // The renders walk to the left; mirror them when the street goes to the right on screen.
            float screenDx = grid.CellCenterWorld(a.To).x - grid.CellCenterWorld(a.From).x;
            if (Mathf.Abs(screenDx) > 0.001f) a.Renderer.flipX = screenDx > 0f;
        }

        /// <summary>
        /// v0.45.27: stopped: the "into" transition, the activity's loop, then the "out of" transition, from the sheet and
        /// mirroring they had when they stopped (same facing throughout; the transitions start and end on the walk's stop frame).
        /// </summary>
        private void ShowActivity(Agent a)
        {
            var s = a.Schedule;
            var act = a.Doing;
            var sheet = a.StopSheet != null ? a.StopSheet : a.Walker.front;
            if (act == null) return;
            string name = s.State == StrollState.Stopping ? act.enterClip : s.State == StrollState.Starting ? act.exitClip : act.clip;
            if (!TryActivityClip(sheet, name, a.FaceSide, out var clip) || clip.frameCount <= 0) return;
            int k = s.State == StrollState.Activity
                ? (int)(s.TimeInState * act.fps) % clip.frameCount
                : Mathf.Min(clip.frameCount - 1, (int)(s.TimeInState * a.Fps));
            int f = clip.firstFrame + k;
            if (f >= 0 && f < sheet.Frames.Count && a.Renderer.sprite != sheet.Frames[f]) a.Renderer.sprite = sheet.Frames[f];
            a.Renderer.flipX = a.StopFlip;
        }

        /// <summary>v0.45.26: a rendered walker reaching a dead end turns round on the spot, on the same side of the road.</summary>
        private void BeginTurn(Agent a)
        {
            var sheet = a.Shown != null ? a.Shown : a.Walker.front;
            a.Turns++;
            if (!sheet.TryGetClip("turn", out var turn) || turn.frameCount <= 0) { a.Side = -a.Side; return; } // no turn clip: just walk back
            a.TurnSheet = sheet;
            a.TurnFlip = a.Renderer.flipX;
            a.TurnClock = 0f;
            a.TurnLeft = turn.frameCount / a.Fps;
            a.Side = -a.Side; // the road's right-hand side flips with the direction: stay on the same pavement
        }

        private void Update()
        {
            if (_agents.Count == 0 && _roadCells.Count == 0) return;
            Step(Time.unscaledDeltaTime);
        }

        /// <summary>Moves and animates everyone by <paramref name="dt"/> seconds (Update and editor previews).</summary>
        public void Step(float dt)
        {
            GiveWay(dt); // v0.45.63: vehicles queue behind each other and stop for crossing pedestrians
            foreach (var a in _agents)
            {
                if (a.Leader != null) continue; // v0.45.34: companions follow their leader (below)
                if (a.Held) continue; // v0.45.61: carried by the developer (Carry moves them)
                if (a.Walker != null && a.Move != null)
                {
                    StepMove(a, dt); // v0.45.32: a root-motion clip moves them
                    continue;
                }

                if (a.Walker != null && a.TurnLeft > 0f)
                {
                    // v0.45.26: turning round on the spot (the turn clip), then on with the walk mid-step.
                    a.TurnLeft -= dt;
                    a.TurnClock += dt;
                    if (a.TurnLeft <= 0f)
                    {
                        a.TurnLeft = 0f;
                        a.Clock = a.Walker.walkFrameAfterTurn / a.Fps;
                    }

                    AnimateWalker(a, 0f);
                    continue;
                }

                if (a.Walker != null && a.Schedule != null)
                {
                    // v0.45.27: walking and stopping. Stopped, nothing moves: position, facing and the route ahead (From, To, T) are kept.
                    bool wasMoving = a.Schedule.Moves;
                    a.Schedule.Tick(dt);
                    if (!wasMoving && a.Schedule.Moves)
                    {
                        // Back into the walk on the frame the "out of" transition ends on (the same frame they stopped on).
                        int stop = a.Walker.front.StopFrame;
                        if (stop >= 0 && a.Walker.front.TryGetClip("walk", out var walkClip)) a.Clock = (stop - walkClip.firstFrame + 0.5f) / a.Fps;
                    }
                    else if (a.Schedule.WantsToStop && CanStopNow(a))
                    {
                        a.StopSheet = a.Shown != null ? a.Shown : a.Walker.front;
                        a.StopFlip = a.Renderer.flipX;
                        a.Schedule.Stop();
                        a.Doing = FindActivity(a.Walker, a.Schedule.Activity.Id);
                        if (a.Partner != null) a.FaceSide = FaceSuffix(a.Side > 0f, a.StopFlip); // v0.45.35: turn to him
                    }

                    if (!a.Schedule.Moves)
                    {
                        AnimateWalker(a, 0f);
                        continue;
                    }
                }

                a.SideGlide = dt * CornerGlideSpeed;
                if (a.Maneuvers)
                {
                    WalkWithManeuvers(a, dt);
                    continue;
                }

                a.T += dt * a.Speed; // v0.45.63: a vehicle's speed is set by GiveWay
                while (a.T >= 1f)
                {
                    a.T -= 1f;
                    var options = Neighbours(a.To);
                    if (options.Count > 1) options.Remove(a.From); // no U-turn unless it's a dead end
                    var next = options.Count > 0 ? options[_random.Next(options.Count)] : a.From;
                    if (a.Walker != null && next == a.From)
                    {
                        // v0.45.26: a dead end: stand at the cell's centre and play the 180-degree turn.
                        a.T = 0f;
                        BeginTurn(a); // uses the sheet and mirroring still on screen (the old direction)
                    }

                    a.From = a.To;
                    a.To = next;
                }

                Place(a);
                if (a.Walker != null) AnimateWalker(a, a.TurnLeft > 0f ? 0f : dt);
            }

            foreach (var a in _agents)
                if (a.Leader != null && !a.Leader.Held) StepFollower(a, dt);

            SortAgainstBuildings();
        }

        // ------------------------------------------------------------------------------------------------------------
        // v0.45.63: traffic. Vehicles never overlap or overtake: each one slows down and stands behind the vehicle in its way
        // (the one ahead in its lane, or one crossing its path at a junction) and stops for a pedestrian crossing the roadway
        // ahead until they are across (Domain TrafficRule). Oncoming vehicles pass each other.

        /// <summary>A vehicle standing this long behind vehicles crossing its path stops waiting for them (no junction jam).</summary>
        private const float GiveUpWaitSeconds = 4f;

        /// <summary>How often vehicles have had to stand still (tests).</summary>
        public int TrafficStops { get; private set; }

        /// <summary>The longest any vehicle has stood still in one go, in seconds (tests: no jams).</summary>
        public float LongestCarWait { get; private set; }

        /// <summary>How often a vehicle stood for a crossing pedestrian (tests).</summary>
        public int PedestrianStops { get; private set; }

        /// <summary>Every vehicle's place on the road in grid units (tests).</summary>
        public IEnumerable<TrafficRule.Body> CarBodies()
        {
            foreach (var a in _agents)
                if (a.IsCar) yield return CarBody(a);
        }

        private TrafficRule.Body CarBody(Agent a)
        {
            var g = GridPoint(a.Feet);
            float length = a.Vehicle != null ? a.Vehicle.length : CarLength, width = a.Vehicle != null ? a.Vehicle.width : CarWidth;
            return new TrafficRule.Body(g.x, g.y, a.To.X - a.From.X, a.To.Y - a.From.Y, length * 0.5, width * 0.5);
        }

        private void GiveWay(float dt)
        {
            if (grid == null) return;
            for (int i = 0; i < _agents.Count; i++)
            {
                var a = _agents[i];
                if (!a.IsCar) continue;
                var body = CarBody(a);
                double free = double.PositiveInfinity;
                bool forPedestrian = false;
                for (int j = 0; j < _agents.Count; j++)
                {
                    if (i == j) continue;
                    var o = _agents[j];
                    double d;
                    if (o.IsCar)
                    {
                        var other = CarBody(o);
                        d = TrafficRule.FreeDistanceToCar(body, other);
                        if (double.IsPositiveInfinity(d)) continue;
                        bool sameWay = body.DirX * other.DirX + body.DirY * other.DirY > 0.5;
                        if (!sameWay)
                        {
                            // Crossing paths: when each is in the other's way, the one further into the other's path goes first.
                            if (!double.IsPositiveInfinity(TrafficRule.FreeDistanceToCar(other, body)))
                            {
                                other.Local(body.X, body.Y, out double mineAhead, out _);
                                body.Local(other.X, other.Y, out double theirsAhead, out _);
                                if (mineAhead > theirsAhead + 1e-6 || (System.Math.Abs(mineAhead - theirsAhead) <= 1e-6 && i < j)) continue;
                            }

                            if (a.CarWait > GiveUpWaitSeconds) continue;
                        }
                    }
                    else
                    {
                        // v0.45.65: only someone walking across holds a vehicle up; nobody standing still blocks the road for ever.
                        if (o.Schedule != null && !o.Schedule.Moves) continue;
                        var p = GridPoint(o.Feet);
                        d = TrafficRule.FreeDistanceToPedestrian(body, p.x, p.y, LaneOf(a));
                    }

                    if (d < free)
                    {
                        free = d;
                        forPedestrian = !o.IsCar;
                    }
                }

                float was = a.Speed;
                a.Speed = (float)TrafficRule.NextSpeed(a.Speed, TrafficRule.AllowedSpeed(driveSpeed, free), dt);
                if (a.Speed <= 1e-4f)
                {
                    if (was > 1e-4f)
                    {
                        TrafficStops++;
                        if (forPedestrian) PedestrianStops++;
                    }

                    a.CarWait += dt;
                    if (a.CarWait > LongestCarWait) LongestCarWait = a.CarWait;
                }
                else a.CarWait = 0f;
            }
        }

        /// <summary>
        /// v0.45.6: someone in front of every building their picture overlaps is drawn over those buildings (sorting order 1);
        /// next to a building they are behind, or in the open, the normal sort by screen height applies (see <see cref="IsoDepth"/>).
        /// </summary>
        private void SortAgainstBuildings()
        {
            if (grid == null) return;
            _footprints.Clear();
            if (_town != null)
                foreach (var b in _town.Buildings)
                    _footprints.Add(DepthShape.WithHeight(new GridRect(b.Origin.X, b.Origin.Y, b.Size.X, b.Size.Y), ArtHeight(b.DefinitionId)));
            foreach (var a in _agents)
            {
                // The holder (a sorting group) sorts by its own position: move it down to the sorting height, and the picture
                // back up by the same amount, so it is drawn exactly where the walker stands.
                // v0.45.16: inside a building's footprint (under the mountain's bridge, in its tunnel) they are sorted behind
                // the picture (see IsoDepth.SortUp): seen through the bridge's opening, hidden by the rock.
                float lift = a.Held || (a.Leader != null && a.Leader.Held) ? 0f : SortLiftAt(a.Feet); // v0.45.61: carried: no lift
                var drop = new Vector3(0f, lift, 0f);
                a.Renderer.transform.parent.position = a.Feet - drop;
                a.Renderer.transform.localPosition = a.ArtLocal + drop;
            }

            if (alsoSort != null)
                foreach (var r in alsoSort)
                    if (r != null) r.sortingOrder = OrderAt(r.transform.position);
        }

        /// <summary>How high a building's picture rises above its front corner, in grid "x + y" units (cached per building type).</summary>
        private float ArtHeight(string definitionId)
        {
            if (_artHeights.TryGetValue(definitionId, out var h)) return h;
            h = 4f; // no picture known: about one cell tall
            float perUnit = Mathf.Abs(grid.AxisX.y) > 1e-4f ? Mathf.Abs(grid.AxisX.y) : 0.25f; // world height of one "x + y" step
            if (_content != null && _content.TryGetBuilding(definitionId, out var def) && def.Sprite != null)
                h = Mathf.Max(0f, def.Sprite.bounds.max.y) / perUnit;
            _artHeights[definitionId] = h;
            return h;
        }

        /// <summary>
        /// How far (world units, downwards) a walker standing at <paramref name="world"/> is sorted below their feet: enough to come
        /// in front of every building they stand in front of (see <see cref="IsoDepth.SortUp"/>). 0 in the open.
        /// </summary>
        public float SortLiftAt(Vector3 world)
        {
            var g = GridPoint(world);
            double up = IsoDepth.SortUp(g.x, g.y, _footprints);
            float perUnit = Mathf.Abs(grid.AxisX.y) > 1e-4f ? Mathf.Abs(grid.AxisX.y) : 0.25f;
            return Mathf.Max(0f, (float)(g.x + g.y - up) * perUnit);
        }

        /// <summary>The drawing order for a walker whose feet are at <paramref name="world"/>.</summary>
        public int OrderAt(Vector3 world)
        {
            var g = GridPoint(world);
            return IsoDepth.OrderAmong(g.x, g.y, _footprints);
        }

        /// <summary>A world point as continuous grid coordinates (cell (3, 4) spans 3..4 by 4..5).</summary>
        public Vector2 GridPoint(Vector3 world)
        {
            Vector2 o = grid.FootprintAnchorWorld(new GridCoord(0, 0)), ax = grid.AxisX, ay = grid.AxisY;
            Vector2 d = (Vector2)world - o;
            float det = ax.x * ay.y - ax.y * ay.x;
            if (Mathf.Abs(det) < 1e-6f) return Vector2.zero;
            return new Vector2((d.x * ay.y - d.y * ay.x) / det, (ax.x * d.y - ax.y * d.x) / det);
        }

        /// <summary>Every walker and vehicle: where they stand (grid) and whether they are lifted in front of buildings (tests).</summary>
        public IEnumerable<(Vector2 grid, bool lifted)> AgentLift()
        {
            foreach (var a in _agents) yield return (GridPoint(a.Feet), a.Feet.y - a.Renderer.transform.parent.position.y > 0.0005f);
        }

        /// <summary>Every walker and vehicle: where they stand and how far below that they are sorted (in thousandths of a unit; tests).</summary>
        public IEnumerable<(Vector2 grid, int order, bool isCar)> AgentOrders()
        {
            foreach (var a in _agents)
                yield return (GridPoint(a.Feet), Mathf.RoundToInt((a.Feet.y - a.Renderer.transform.parent.position.y) * 1000f), a.IsCar);
        }

        private void Place(Agent a)
        {
            Vector2 from = grid.CellCenterWorld(a.From), to = grid.CellCenterWorld(a.To);
            int dx = a.To.X - a.From.X, dy = a.To.Y - a.From.Y;
            // Right-hand side of the direction of travel (in grid space), turned into a world offset.
            Vector2 right = (dx != 0 ? grid.AxisY * -dx : grid.AxisX * dy);
            // v0.45.34: each walker on their own line along the pavement (a pair side by side; alone: sidewalkOffset).
            float offset = a.IsCar ? LaneOf(a) : (a.Walker != null && a.PathOffset > 0f ? a.PathOffset : sidewalkOffset) * a.Side;
            Vector2 side = right * offset;
            if (a.Walker != null)
            {
                // v0.45.26: round a corner smoothly (the pavement side glides to the new street instead of jumping across).
                a.SideOffset = a.SideReady ? Vector2.MoveTowards(a.SideOffset, side, a.SideGlide) : side;
                a.SideReady = true;
                side = a.SideOffset;
            }

            // v0.45.32: unclamped: a walker may be a little past a cell's centre (waiting for a turn's start point) or, after
            // a turn, a little before the new street's first centre.
            Vector2 p = Vector2.LerpUnclamped(from, to, a.T) + side;
            a.Feet = new Vector3(p.x, p.y, 0f);
            a.ArtLocal = Vector3.zero;
            a.Renderer.transform.parent.position = a.Feet;

            if (a.IsCar)
            {
                // Along X: as drawn; along Y: mirrored. Towards the viewer (−X / −Y): front; away: back.
                bool alongY = dx == 0;
                bool towardViewer = dx < 0 || dy < 0;
                var front = a.Vehicle != null ? a.Vehicle.front : carFront;
                var back = a.Vehicle != null ? a.Vehicle.back : carBack;
                a.Renderer.sprite = towardViewer || back == null ? front : back;
                a.Renderer.flipX = alongY;
                // Centre the vehicle's footprint on the lane point (the sprite's pivot is its bottom corner).
                float length = a.Vehicle != null ? a.Vehicle.length : CarLength, width = a.Vehicle != null ? a.Vehicle.width : CarWidth;
                Vector2 centre = grid.AxisX * (length * 0.5f) + grid.AxisY * (width * 0.5f);
                if (alongY) centre = new Vector2(-centre.x, centre.y);
                a.ArtLocal = new Vector3(-centre.x, -centre.y, 0f);
            }

            a.Renderer.transform.localPosition = a.ArtLocal;
        }

        // ------------------------------------------------------------------------------------------------------------
        // v0.45.32: root-motion turns. At a junction or bend the walker plays Turn 90 Left/Right, at a dead end Walk Stop
        // then Start Turn 180 Left. Each clip moves the walker by exactly what the render measured (no foot sliding); it
        // starts at the one point from which it ends on the new street's pavement line (WalkManeuver.StartT), and the walk
        // is lined up with the clip's first frame on the way there by playing it a few percent faster or slower.

        private static bool HasManeuvers(WalkerType w)
        {
            if (w.front == null || w.back == null) return false;
            foreach (var n in ManeuverClips)
                if (!w.front.TryGetClip(n, out var f) || !f.HasRootMotion || !w.back.TryGetClip(n, out var b) || !b.HasRootMotion)
                    return false;
            return true;
        }

        /// <summary>The next cell after <paramref name="cur"/> coming from <paramref name="prev"/> (no U-turn unless a dead end).</summary>
        private GridCoord PickNext(GridCoord prev, GridCoord cur)
        {
            var options = Neighbours(cur);
            if (options.Count > 1) options.Remove(prev);
            return options.Count > 0 ? options[_random.Next(options.Count)] : prev;
        }

        /// <summary>Keeps two cells of route planned beyond To, so every turn is known well before its start point.</summary>
        private void EnsureRoute(Agent a)
        {
            while (a.Route.Count < 2)
            {
                int n = a.Route.Count;
                var prev = n == 0 ? a.From : n == 1 ? a.To : a.Route[n - 2];
                var cur = n == 0 ? a.To : a.Route[n - 1];
                a.Route.Add(PickNext(prev, cur));
            }
        }

        /// <summary>The sheet and mirroring a walker shows walking from <paramref name="from"/> to <paramref name="to"/> (as <see cref="AnimateWalker"/>).</summary>
        private (CharacterAnimation sheet, bool flip) SheetFor(WalkerType w, GridCoord from, GridCoord to)
        {
            bool towardViewer = to.X - from.X < 0 || to.Y - from.Y < 0;
            var sheet = towardViewer || w.back == null ? w.front : w.back;
            bool flip = grid.CellCenterWorld(to).x - grid.CellCenterWorld(from).x > 0f;
            return (sheet, flip);
        }

        /// <summary>
        /// The clip for a turn, seen in a sheet that may be mirrored: a mirrored left turn is a right turn on screen.
        /// The renders turn to the walker's own left or right; flipX swaps them.
        /// </summary>
        private static string ClipFor(WalkTurn turn, bool flip) =>
            turn == WalkTurn.Back ? "walk_stop" : (turn == WalkTurn.Left) != flip ? "turn_left" : "turn_right";

        /// <summary>A world vector in grid cells (along the grid's X and Y axes).</summary>
        private Vector2 GridVector(Vector2 world)
        {
            Vector2 ax = grid.AxisX, ay = grid.AxisY;
            float det = ax.x * ay.y - ax.y * ay.x;
            if (Mathf.Abs(det) < 1e-6f) return Vector2.zero;
            return new Vector2((world.x * ay.y - world.y * ay.x) / det, (ax.x * world.y - ax.y * world.x) / det);
        }

        private Vector2 WorldVector(Vector2 cells) => grid.AxisX * cells.x + grid.AxisY * cells.y;

        /// <summary>A clip's root offset <paramref name="frames"/> frames in, in world units (mirrored with the picture).</summary>
        private static Vector2 RootWorld(Agent a, CharacterAnimation sheet, CharacterAnimation.Clip clip, bool flip, float frames)
        {
            var r = clip.RootAt(frames);
            var s = clip.firstFrame < sheet.Frames.Count ? sheet.Frames[clip.firstFrame] : null;
            float ppu = s != null && s.pixelsPerUnit > 0f ? s.pixelsPerUnit : 100f;
            return new Vector2(flip ? -r.x : r.x, r.y) * (a.Walker.scale / ppu);
        }

        /// <summary>
        /// Where (T along from-to) the clip for the turn at <paramref name="to"/> starts, or +infinity when they go straight
        /// on. Also gives the turn, the clip and the sheet and mirroring it plays in.
        /// </summary>
        private float TurnStart(Agent a, GridCoord from, GridCoord to, GridCoord next, out WalkTurn turn, out CharacterAnimation.Clip clip,
            out CharacterAnimation sheet, out bool flip)
        {
            turn = WalkManeuver.Classify(from, to, next);
            (sheet, flip) = SheetFor(a.Walker, from, to);
            clip = null;
            if (turn == WalkTurn.Straight || !sheet.TryGetClip(ClipFor(turn, flip), out clip)) return float.PositiveInfinity;
            int dx = to.X - from.X, dy = to.Y - from.Y;
            var move = GridVector(RootWorld(a, sheet, clip, flip, clip.frameCount));
            float forward = move.x * dx + move.y * dy;
            return (float)WalkManeuver.StartT(turn, dx, dy, sidewalkOffset * a.Side, forward);
        }

        /// <summary>The turn at To still to come (+infinity when none, or when it is being skipped).</summary>
        private float PendingStart(Agent a, out WalkTurn turn, out CharacterAnimation.Clip clip, out CharacterAnimation sheet, out bool flip)
        {
            if (a.Route.Count == 0 || a.SkipTurnAtTo)
            {
                turn = WalkTurn.Straight;
                clip = null;
                sheet = null;
                flip = false;
                return float.PositiveInfinity;
            }

            return TurnStart(a, a.From, a.To, a.Route[0], out turn, out clip, out sheet, out flip);
        }

        /// <summary>Cells still to walk to the next turn's start point (+infinity when none is planned) and that clip's entry frame.</summary>
        private float NextManeuver(Agent a, out int entryFrame, out bool found)
        {
            entryFrame = -1;
            found = false;
            if (CrossingPending(a, out _) && a.T <= WalkManeuver.CrossingWaitT && a.Walker.front.TryGetClip("walk", out var walkClip))
            {
                // v0.45.33: the kerb wait comes first: arrive there on the walk frame its stop clip starts from.
                entryFrame = a.Walker.front.StopFrame >= 0 ? a.Walker.front.StopFrame - walkClip.firstFrame : -1;
                found = true;
                return (float)WalkManeuver.CrossingWaitT - a.T;
            }

            float start = PendingStart(a, out var turn, out var clip, out _, out _);
            if (!float.IsInfinity(start))
            {
                entryFrame = clip.enterWalkFrame;
                found = true;
                return start - a.T;
            }

            if (turn != WalkTurn.Straight || a.Route.Count < 2) return float.PositiveInfinity; // skipping the one at To
            start = TurnStart(a, a.To, a.Route[0], a.Route[1], out _, out clip, out _, out _);
            if (float.IsInfinity(start)) return float.PositiveInfinity;
            entryFrame = clip.enterWalkFrame;
            found = true;
            return 1f - a.T + start;
        }

        /// <summary>v0.45.64: rolled for each new crossing: some people stop at the kerb first, some cross straight away.</summary>
        private bool SkipsKerbWait(Agent a) => _random.NextDouble() >= a.Walker.crossingWaitChance;

        /// <summary>
        /// v0.45.33: true when going through To means crossing a road and they still have to stand at the kerb first
        /// (and have a crossing activity), with that activity.
        /// </summary>
        private bool CrossingPending(Agent a, out WalkerActivity activity)
        {
            activity = null;
            var w = a.Walker;
            if (a.WaitedAtTo || a.Schedule == null || a.Route.Count == 0 || string.IsNullOrEmpty(w.crossingActivity)) return false;
            activity = FindActivity(w, w.crossingActivity);
            if (activity == null || a.Schedule.Find(activity.id) == null) return false;
            int dx = a.To.X - a.From.X, dy = a.To.Y - a.From.Y;
            var turn = WalkManeuver.Classify(a.From, a.To, a.Route[0]);
            WalkManeuver.Right(dx, dy, out int rx, out int ry);
            int s = a.Side >= 0f ? 1 : -1;
            bool sideArm = IsRoad(new GridCoord(a.To.X + rx * s, a.To.Y + ry * s));
            bool aheadArm = IsRoad(new GridCoord(a.To.X + dx, a.To.Y + dy));
            return WalkManeuver.CrossesRoad(turn, sidewalkOffset * a.Side, sideArm, aheadArm);
        }

        /// <summary>The walk playback rate that reaches the next clip's first frame exactly at its start point.</summary>
        private float PlanRate(Agent a)
        {
            if (!a.Walker.front.TryGetClip("walk", out var walk) || walk.frameCount <= 0) return 1f;
            float cells = NextManeuver(a, out int entry, out bool found);
            float strideWorld = a.Walker.front.RunStrideWorld * a.Walker.scale;
            if (!found || strideWorld <= 0f) return 1f;
            double framesToGo = cells * grid.AxisX.magnitude / strideWorld;
            return (float)WalkManeuver.PhaseRate(a.Clock * a.Fps, entry, walk.frameCount, framesToGo);
        }

        /// <summary>Walking for a walker with root-motion turns: along the route, into a clip at its start point.</summary>
        private void WalkWithManeuvers(Agent a, float dt)
        {
            EnsureRoute(a);
            float ds = dt * a.Speed;
            float before = a.T;
            a.T += ds;
            if (CrossingPending(a, out var waitAct) && a.T >= (float)WalkManeuver.CrossingWaitT)
            {
                // v0.45.33: stand at the kerb a moment before crossing (the activity's stop / loop / start clips), then cross.
                a.WaitedAtTo = true;
                if (before <= (float)WalkManeuver.CrossingWaitT + 1e-4f)
                {
                    a.T = (float)WalkManeuver.CrossingWaitT;
                    Place(a);
                    var (sheet, flip) = SheetFor(a.Walker, a.From, a.To);
                    a.StopSheet = sheet;
                    a.StopFlip = flip;
                    a.ClockRate = 1f;
                    var w = a.Walker;
                    a.Schedule.StopFor(a.Schedule.Find(waitAct.id), w.crossingWaitSeconds.x, w.crossingWaitSeconds.y);
                    a.Doing = waitAct;
                    CountMove(a, "crossing_wait");
                    AnimateWalker(a, 0f);
                    return;
                }
                // (already past the kerb when the crossing became known, e.g. straight out of a turn: no wait)
            }

            while (true)
            {
                float start = PendingStart(a, out var turn, out var clip, out var sheet, out bool flip);
                if (!float.IsInfinity(start) && a.T >= start)
                {
                    bool passed = before > start + 1e-4f; // already beyond it when the turn became known (two turns close together)
                    float frac = ds > 1e-6f ? Mathf.Clamp01((start - before) / ds) : 1f;
                    double phase = (a.Clock + dt * frac * a.ClockRate) * a.Fps;
                    int cycle = a.Walker.front.TryGetClip("walk", out var walk) ? walk.frameCount : 0;
                    bool inStep = WalkManeuver.PhaseError(phase, clip.enterWalkFrame, cycle) <= WalkManeuver.MaxEntryError;
                    if (turn == WalkTurn.Back || (!passed && inStep))
                    {
                        // A dead end always stops and turns back; from where they are if the start point is already behind them.
                        if (!passed) a.T = start;
                        WorstEntryError = Mathf.Max(WorstEntryError, (float)WalkManeuver.PhaseError(phase, clip.enterWalkFrame, cycle));
                        Place(a);
                        BeginMove(a, turn, ClipFor(turn, flip), sheet, flip, passed ? 0f : dt * (1f - frac));
                        return;
                    }

                    a.SkipTurnAtTo = true; // round this corner the old way (the pavement offset glides)
                    TurnsSkipped++;
                    continue;
                }

                if (a.T < 1f || !float.IsInfinity(start)) break; // (waiting for a start point just past the centre)
                a.T -= 1f;
                before -= 1f;
                a.From = a.To;
                a.To = a.Route[0];
                a.Route.RemoveAt(0);
                a.SkipTurnAtTo = false;
                a.WaitedAtTo = SkipsKerbWait(a);
                EnsureRoute(a);
            }

            a.ClockRate = PlanRate(a);
            Place(a);
            AnimateWalker(a, dt);
        }

        private void BeginMove(Agent a, WalkTurn turn, string clipName, CharacterAnimation sheet, bool flip, float elapsed)
        {
            a.Move = clipName;
            a.MoveSheet = sheet;
            a.MoveFlip = flip;
            a.MoveClock = 0f;
            a.MoveOrigin = a.Feet;
            a.MoveTurn = turn;
            a.ClockRate = 1f;
            a.Turns++;
            CountMove(a, clipName);
            StepMove(a, elapsed);
        }

        /// <summary>Plays the root-motion clip: the picture and the feet both follow the render frame by frame.</summary>
        private void StepMove(Agent a, float dt)
        {
            a.MoveClock += dt;
            var sheet = a.MoveSheet;
            if (sheet == null || !sheet.TryGetClip(a.Move, out var clip) || clip.frameCount <= 0)
            {
                a.Move = null;
                return;
            }

            float frames = a.MoveClock * a.Fps;
            if (frames >= clip.frameCount)
            {
                var end = a.MoveOrigin + (Vector3)RootWorld(a, sheet, clip, a.MoveFlip, clip.frameCount);
                float over = (frames - clip.frameCount) / a.Fps;
                if (a.Move == "walk_stop" && sheet.TryGetClip("turn_back", out _))
                {
                    // Dead end: standing, then Start Turn 180 Left back into the walk, from where the stop ended.
                    a.Feet = end;
                    a.Move = "turn_back";
                    a.MoveOrigin = end;
                    a.MoveClock = 0f;
                    CountMove(a, "turn_back");
                    StepMove(a, over);
                    return;
                }

                EndMove(a, end, clip.exitWalkFrame, over);
                return;
            }

            a.Feet = a.MoveOrigin + (Vector3)RootWorld(a, sheet, clip, a.MoveFlip, frames);
            a.ArtLocal = Vector3.zero;
            a.Renderer.transform.parent.position = a.Feet;
            a.Renderer.transform.localPosition = Vector3.zero;
            int f = clip.firstFrame + Mathf.Min(clip.frameCount - 1, (int)frames);
            if (f >= 0 && f < sheet.Frames.Count && a.Renderer.sprite != sheet.Frames[f]) a.Renderer.sprite = sheet.Frames[f];
            a.Renderer.flipX = a.MoveFlip;
        }

        /// <summary>The clip is over: on along the new street from exactly where it left them, on the walk frame that follows it.</summary>
        private void EndMove(Agent a, Vector3 end, int exitWalkFrame, float overSeconds)
        {
            var turn = a.MoveTurn;
            a.Move = null;
            a.SkipTurnAtTo = false;
            EnsureRoute(a);
            if (turn == WalkTurn.Back) a.Side = -a.Side; // the right-hand side flips with the direction: same pavement
            a.From = a.To;
            a.To = a.Route[0];
            a.Route.RemoveAt(0);
            a.WaitedAtTo = SkipsKerbWait(a);
            EnsureRoute(a);
            Vector2 from = grid.CellCenterWorld(a.From);
            Vector2 dir = new Vector2(a.To.X - a.From.X, a.To.Y - a.From.Y);
            var g = GridVector((Vector2)end - from);
            a.T = Vector2.Dot(g, dir);
            // Whatever is left across the street is the pavement offset now (a few centimetres from the planned line at most).
            a.SideOffset = WorldVector(g - dir * a.T);
            a.SideReady = true;
            a.Clock = Mathf.Max(0, exitWalkFrame) / a.Fps;
            a.ClockRate = 1f;
            a.Feet = end;
            WalkWithManeuvers(a, overSeconds);
        }

        // ------------------------------------------------------------------------------------------------------------
        // v0.45.61 (developer mode): pick a walker up with the mouse or a finger, carry them and drop them on another road.
        // Driven by DevNpcMover; the cars and the street dog are not picked up. A pair (the talking couple) is carried together.

        /// <summary>Extra reach (world units) around a walker's picture when picking them up (small when zoomed out).</summary>
        private const float PickPadding = 0.08f;

        private Agent _held;

        /// <summary>v0.45.61: the id of the walker being carried, or null.</summary>
        public string HeldWalker => _held != null ? _held.Walker.id : null;

        /// <summary>
        /// v0.45.61: picks up the walker whose picture is under <paramref name="world"/> (the one in front when several
        /// overlap; a companion picks up his leader, and both are carried). False when nobody is there.
        /// </summary>
        public bool TryPickUp(Vector3 world)
        {
            if (_held != null) Drop(world);
            Agent best = null;
            foreach (var a in _agents)
            {
                if (a.Walker == null || a.Renderer == null || !a.Renderer.enabled || a.Renderer.sprite == null) continue;
                var b = a.Renderer.bounds;
                b.Expand(new Vector3(PickPadding * 2f, PickPadding * 2f, 0f));
                if (world.x < b.min.x || world.x > b.max.x || world.y < b.min.y || world.y > b.max.y) continue;
                if (best == null || a.Feet.y < best.Feet.y) best = a; // lower on screen = in front
            }

            if (best == null) return false;
            var leader = best.Leader ?? best;
            leader.Held = true;
            leader.HeldOffset = leader.Feet - new Vector3(world.x, world.y, 0f);
            if (leader.Partner != null) leader.Partner.HeldOffset = leader.Partner.Feet - leader.Feet;
            _held = leader;
            SetCarriedLook(leader, true);
            if (leader.Partner != null) SetCarriedLook(leader.Partner, true);
            Carry(world);
            return true;
        }

        /// <summary>v0.45.61: moves the carried walker (and their companion) with the pointer.</summary>
        public void Carry(Vector3 world)
        {
            var a = _held;
            if (a == null) return;
            a.Feet = new Vector3(world.x, world.y, 0f) + a.HeldOffset;
            a.ArtLocal = Vector3.zero;
            a.Renderer.transform.parent.position = a.Feet;
            a.Renderer.transform.localPosition = Vector3.zero;
            var p = a.Partner;
            if (p == null) return;
            p.Feet = a.Feet + p.HeldOffset;
            p.ArtLocal = Vector3.zero;
            p.Renderer.transform.parent.position = p.Feet;
            p.Renderer.transform.localPosition = Vector3.zero;
        }

        /// <summary>
        /// v0.45.61: lets go of the carried walker over <paramref name="world"/>: they land on the nearest road cell, on the
        /// pavement on that side (<see cref="WalkerDrop"/>), and walk on from there. A walker who was stopped (talking,
        /// texting) carries on with it where they land. Returns the cell they landed on (null when nobody was carried).
        /// </summary>
        public GridCoord? Drop(Vector3 world)
        {
            var a = _held;
            if (a == null) return null;
            _held = null;
            a.Held = false;
            SetCarriedLook(a, false);
            if (a.Partner != null) SetCarriedLook(a.Partner, false);

            var g = GridPoint(new Vector3(world.x, world.y, 0f) + a.HeldOffset);
            if (!WalkerDrop.TryNearestRoad(_roadCells, g.x, g.y, out var cell)) cell = a.From;
            var spot = WalkerDrop.Place(cell, Neighbours(cell), g.x, g.y);
            a.From = spot.From;
            a.To = spot.To;
            a.T = a.Maneuvers ? 0f : (float)spot.T; // root-motion turns plan from a cell's centre
            a.Side = spot.Side;
            a.TurnLeft = 0f;
            a.Move = null;
            a.Route.Clear();
            a.SkipTurnAtTo = false;
            a.WaitedAtTo = false;
            a.ClockRate = 1f;
            a.SideReady = false; // straight onto the pavement line, no glide
            if (a.Maneuvers) EnsureRoute(a);
            Place(a);
            AnimateWalker(a, 0f);
            var p = a.Partner;
            if (p != null)
            {
                p.From = a.From;
                p.To = a.To;
                p.T = a.T;
                p.Side = a.Side;
                p.SideReady = false;
                Place(p);
                AnimateWalker(p, 0f);
            }

            SortAgainstBuildings();
            return cell;
        }

        /// <summary>Carried walkers are drawn over everything (buildings, the mountain) until they are dropped.</summary>
        private static void SetCarriedLook(Agent a, bool carried)
        {
            var group = a.Renderer.transform.parent.GetComponent<UnityEngine.Rendering.SortingGroup>();
            if (group == null) return;
            group.sortingLayerName = carried ? SortingLayers.Effects : SortingLayers.Objects;
            group.sortingOrder = carried ? 30000 : 0;
        }

        /// <summary>
        /// v0.45.61 (developer mode): the pictures of everyone on foot (the rendered walkers and the street dog), for the red
        /// "X-ray" marks that show them through buildings and the mountain.
        /// </summary>
        public IEnumerable<SpriteRenderer> PedestrianRenderers()
        {
            foreach (var a in _agents)
                if (a.Walker != null && a.Renderer != null) yield return a.Renderer;
            if (alsoSort != null)
                foreach (var r in alsoSort)
                    if (r != null) yield return r;
        }

        private static void AddSortingGroup(GameObject holder)
        {
            var group = holder.AddComponent<UnityEngine.Rendering.SortingGroup>();
            group.sortingLayerName = SortingLayers.Objects;
        }

        /// <summary>Editor previews: the walkers and a few cars spread along the roads.</summary>
        public void PreviewPopulate(int previewCars, int seed = 3)
        {
            _random = new System.Random(seed);
            BuildGraph();
            for (int i = 0; i < previewCars; i++) SpawnCar();
            SpawnWalkers();
        }

        /// <summary>v0.45.26: the world point of the first rendered walker (previews), or null.</summary>
        public Vector3? WalkerPosition()
        {
            foreach (var a in _agents) if (a.Walker != null) return a.Feet;
            return null;
        }
    }
}
