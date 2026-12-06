using System.Collections.Generic;
using TownBuilder.Domain;
using UnityEngine;
using UnityEngine.Tilemaps;

namespace TownBuilder
{
    /// <summary>
    /// Townspeople and cars moving along the roads. Purely cosmetic: they walk a graph built from the road tilemap
    /// (cell to neighbouring road cell, avoiding U-turns unless at a dead end), people on the side of the road and cars
    /// in the right-hand lane. More cottages = more people (up to a limit).
    /// </summary>
    public sealed class StreetLife : MonoBehaviour
    {
        [SerializeField] private IsoGrid grid;
        [SerializeField] private Tilemap roadTilemap;
        [Tooltip("v0.45.15: cells with no road drawn that still join the roads (the tunnel through the mountain): walked and driven through, nobody starts there.")]
        [SerializeField] private Vector2Int[] passageCells = new Vector2Int[0];
        [Tooltip("Townsfolk sprites (front view, pivot at the feet). One is picked per person; flipped for direction.")]
        [SerializeField] private Sprite[] peopleSprites = new Sprite[0];
        [Tooltip("True when the townsfolk art faces/walks to the left (it's mirrored when they walk right).")]
        [SerializeField] private bool peopleFaceLeft = true;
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

        [Header("Animated family (v0.44.7)")]
        [Tooltip("The family walking towards the viewer (clips: walk, talk).")]
        [SerializeField] private CharacterAnimation familyFront;
        [Tooltip("The family walking away (clips: walk, talk).")]
        [SerializeField] private CharacterAnimation familyBack;
        [SerializeField, Min(0)] private int families = 1;
        [Tooltip("Walk animation frames per second (the legs).")]
        [SerializeField, Min(1f)] private float familyFps = 5f;
        [Tooltip("How fast the family walks, in cells per second (a calm stroll; townsfolk walk at Walk Speed).")]
        [SerializeField, Min(0.05f)] private float familyWalkSpeed = 0.15f;
        [Tooltip("Talk animation frames per second while they stop for a chat.")]
        [SerializeField, Min(1f)] private float familyTalkFps = 6f;
        [SerializeField, Min(0.1f)] private float familyScale = 1f;
        [Tooltip("True when the front pictures walk towards the lower left (mirrored for the lower right).")]
        [SerializeField] private bool familyFrontFacesLeft = true;
        [Tooltip("True when the back pictures walk towards the upper left (mirrored for the upper right).")]
        [SerializeField] private bool familyBackFacesLeft = true;
        /// <summary>
        /// v0.45.26: a walker rendered from a 3D character (Tools/blender/mixamo_walker_sprites.py, imported with
        /// Greenly > Art > Import Rendered Walkers). Front and back sheets with a looping "walk" and a one-off "turn" (180 degrees).
        /// The walking speed comes from the stride measured in the render, so the feet stay planted on the road.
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
        [SerializeField] private int basePeople = 3;
        [SerializeField] private int maxPeople = 10;
        [SerializeField] private int cars = 4;
        [SerializeField] private float walkSpeed = 0.55f;  // cells per second
        [SerializeField] private float driveSpeed = 0.9f; // v0.44.8: slower (was 1.9 cells per second)
        [Tooltip("Sideways offset from the road centre, in cells: people on the edge, cars in the right-hand lane.")]
        [SerializeField] private float sidewalkOffset = 0.36f;
        [SerializeField] private float laneOffset = 0.2f; // v0.44.8: the smaller vehicles keep to their half of the road

        // Fallback car (no vehicle types): footprint 1.3 long (X) × 0.7 wide (Y) cells.
        private const float CarLength = 1.3f, CarWidth = 0.7f;

        private sealed class Agent
        {
            public bool IsCar;
            public VehicleType Vehicle;
            public bool IsFamily;
            public float Clock;
            public int ShownFrame = -1;
            public SpriteRenderer Renderer;
            public GridCoord From, To;
            public float T;
            public float Pause;
            public float Side; // +1 / -1: which side of the road a person walks on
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
        private float _nextCensus;
        private readonly List<DepthShape> _footprints = new List<DepthShape>();
        private readonly Dictionary<string, float> _artHeights = new Dictionary<string, float>();

        public int People => _agents.FindAll(a => !a.IsCar && !a.IsFamily && a.Walker == null).Count;

        /// <summary>v0.45.26: rendered walkers (the catwalk boy) on the roads.</summary>
        public int Walkers => _agents.FindAll(a => a.Walker != null).Count;

        /// <summary>v0.45.26: each rendered walker: its type, picture, where it stands, whether it is turning, how often it turned (tests, previews).</summary>
        public IEnumerable<(string id, Sprite sprite, bool flipX, Vector3 feet, bool turning, int turns, float speed, StrollState state, int stops)> WalkerStates()
        {
            foreach (var a in _agents)
                if (a.Walker != null)
                    yield return (a.Walker.id, a.Renderer.sprite, a.Renderer.flipX, a.Feet, a.TurnLeft > 0f, a.Turns, a.Speed,
                        a.Schedule != null ? a.Schedule.State : StrollState.Walking, a.Schedule != null ? a.Schedule.Stops : 0);
        }

        /// <summary>v0.44.7: animated families walking the streets.</summary>
        public int Families => _agents.FindAll(a => a.IsFamily).Count;

        /// <summary>The picture each family shows now (tests).</summary>
        public IEnumerable<Sprite> FamilySprites()
        {
            foreach (var a in _agents) if (a.IsFamily) yield return a.Renderer.sprite;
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
            for (int i = 0; i < cars; i++) Spawn(true);
            for (int i = 0; i < families; i++) SpawnFamily();
            SpawnWalkers();
            Census();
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
                if (!lost || _roadCells.Count == 0) continue;
                var c = _roadCells[_random.Next(_roadCells.Count)];
                a.From = a.To = c;
                a.T = 0f;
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

        private void Census()
        {
            _nextCensus = Time.unscaledTime + 2f;
            int homes = 0;
            if (_town != null && _content != null)
                foreach (var b in _town.Buildings)
                    if (_content.TryGetBuilding(b.DefinitionId, out var def) && def.Category == BuildingCategory.Residential) homes++;
            int wanted = Mathf.Min(maxPeople, basePeople + homes);
            while (People < wanted && Spawn(false)) { }
        }

        private bool Spawn(bool car)
        {
            if (_roadCells.Count == 0) return false;
            var vehicle = car ? PickVehicle() : null;
            var sprite = car ? (vehicle != null ? vehicle.front : carFront) : peopleSprites.Length > 0 ? peopleSprites[_random.Next(peopleSprites.Length)] : null;
            if (sprite == null) return false;

            var start = _roadCells[_random.Next(_roadCells.Count)];
            var next = Neighbours(start);
            if (next.Count == 0) return false;

            var holder = new GameObject(car ? "Car" : "Townsperson");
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
                IsCar = car, Vehicle = vehicle, Renderer = sr, From = start, To = next[_random.Next(next.Count)],
                T = (float)_random.NextDouble(), Side = _random.Next(2) == 0 ? 1f : -1f,
            };
            _agents.Add(agent);
            Place(agent);
            return true;
        }

        /// <summary>v0.44.7: a family (man, woman and dog) walking the roads with their sprite-sheet animations.</summary>
        private bool SpawnFamily()
        {
            if (familyFront == null || familyFront.Frames.Count == 0 || _roadCells.Count == 0) return false;
            var start = _roadCells[_random.Next(_roadCells.Count)];
            var next = Neighbours(start);
            if (next.Count == 0) return false;
            var holder = new GameObject("Family");
            holder.transform.SetParent(transform, false);
            AddSortingGroup(holder);
            var art = new GameObject("Sprite");
            art.transform.SetParent(holder.transform, false);
            art.transform.localScale = new Vector3(familyScale, familyScale, 1f);
            var sr = art.AddComponent<SpriteRenderer>();
            sr.sprite = familyFront.Frames[0];
            sr.sortingLayerName = SortingLayers.Objects;
            sr.spriteSortPoint = SpriteSortPoint.Pivot;
            var agent = new Agent
            {
                IsFamily = true, Renderer = sr, From = start, To = next[_random.Next(next.Count)],
                T = (float)_random.NextDouble(), Side = _random.Next(2) == 0 ? 1f : -1f, Clock = (float)_random.NextDouble() * 3f,
            };
            _agents.Add(agent);
            Place(agent);
            Animate(agent, 0f);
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
            // Natural spacing: a start cell at least 5 cells from the family and the other walkers (best of a few tries).
            GridCoord start = _roadCells[_random.Next(_roadCells.Count)];
            for (int tries = 0; tries < 12 && TooClose(start); tries++) start = _roadCells[_random.Next(_roadCells.Count)];
            // v0.45.28: a fixed start cell for the first of this type, when it is on the road.
            var fixedCell = new GridCoord(w.spawnCell.x, w.spawnCell.y);
            if (_road.Contains(fixedCell) && !_agents.Exists(o => o.Walker == w)) start = fixedCell;
            var next = Neighbours(start);
            if (next.Count == 0) return false;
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
            _agents.Add(agent);
            Place(agent);
            AnimateWalker(agent, 0f);
            return true;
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
                    if (act == null || !w.front.TryGetClip(act.clip, out _)) continue;
                    float enter = w.front.TryGetClip(act.enterClip, out var e) ? e.frameCount / fps : 0f;
                    float exit = w.front.TryGetClip(act.exitClip, out var x) ? x.frameCount / fps : 0f;
                    list.Add(new StrollActivity(act.id, act.seconds.x, act.seconds.y, act.weight, enter, exit));
                }

            return new StrollSchedule(w.walkSeconds.x, w.walkSeconds.y, list, new System.Random(_random.Next()));
        }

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
            foreach (var o in _agents)
                if (o != a && !o.IsCar && (o.Feet - a.Feet).sqrMagnitude < StopClearance * StopClearance) return false;
            return true;
        }

        private bool TooClose(GridCoord cell)
        {
            foreach (var a in _agents)
                if ((a.IsFamily || a.Walker != null) && Mathf.Abs(a.To.X - cell.X) + Mathf.Abs(a.To.Y - cell.Y) < 5)
                    return true;
            return false;
        }

        /// <summary>
        /// v0.45.26: the walk loops without restarting at each road cell (one clock); front or back sheet and mirroring by the
        /// direction of travel, like the family. While turning back at a dead end the turn clip plays once, from the sheet and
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

            a.Clock += dt;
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
            if (!sheet.TryGetClip(name, out var clip) || clip.frameCount <= 0) return;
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

        /// <summary>Walk frames while moving, talk frames while stopped for a chat; front or back by the direction of travel.</summary>
        private void Animate(Agent a, float dt)
        {
            if (!a.IsFamily) return;
            a.Clock += dt;
            int dx = a.To.X - a.From.X, dy = a.To.Y - a.From.Y;
            bool towardViewer = dx < 0 || dy < 0;
            var anim = towardViewer || familyBack == null ? familyFront : familyBack;
            bool chatting = a.Pause > 0f;
            string clipName = chatting ? "talk" : "walk";
            if (!anim.TryGetClip(clipName, out var clip) && !anim.TryGetClip("walk", out clip)) return;
            float fps = chatting ? familyTalkFps : familyFps;
            int n = Mathf.Max(1, clip.frameCount);
            // Talking plays forwards then backwards (no jump back to the start); walking loops.
            int k = (int)(a.Clock * fps);
            int i = chatting ? (n == 1 ? 0 : Mathf.Abs((k % (2 * n - 2)) - (n - 1))) : k % n;
            int frame = clip.firstFrame + (chatting ? n - 1 - i : i);
            var sprite = frame >= 0 && frame < anim.Frames.Count ? anim.Frames[frame] : null;
            if (sprite != null && a.Renderer.sprite != sprite) a.Renderer.sprite = sprite;
            // Facing: the art walks to the left; mirror it when the street goes to the right on screen.
            Vector2 from = grid.CellCenterWorld(a.From), to = grid.CellCenterWorld(a.To);
            float screenDx = (to - from).x;
            bool facesLeft = towardViewer ? familyFrontFacesLeft : familyBackFacesLeft;
            if (Mathf.Abs(screenDx) > 0.001f) a.Renderer.flipX = facesLeft ? screenDx > 0f : screenDx < 0f;
        }

        private void Update()
        {
            if (_agents.Count == 0 && _roadCells.Count == 0) return;
            if (Time.unscaledTime >= _nextCensus) Census();
            Step(Time.unscaledDeltaTime);
        }

        /// <summary>The world point of the first family (previews), or null.</summary>
        public Vector3? FamilyPosition()
        {
            foreach (var a in _agents) if (a.IsFamily) return a.Feet;
            return null;
        }

        /// <summary>Moves and animates everyone by <paramref name="dt"/> seconds (Update and editor previews).</summary>
        public void Step(float dt)
        {
            foreach (var a in _agents)
            {
                if (a.Pause > 0f)
                {
                    a.Pause -= dt;
                    Animate(a, dt);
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
                    }

                    if (!a.Schedule.Moves)
                    {
                        AnimateWalker(a, 0f);
                        continue;
                    }
                }

                a.SideGlide = dt * CornerGlideSpeed;
                a.T += dt * (a.IsCar ? driveSpeed : a.IsFamily ? familyWalkSpeed : a.Walker != null ? a.Speed : walkSpeed);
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
                    if (a.Walker != null) continue; // rendered walkers keep walking (no chat clip)
                    if (!a.IsCar && _random.NextDouble() < (a.IsFamily ? 0.12 : 0.08))
                        a.Pause = a.IsFamily ? 2.5f + (float)_random.NextDouble() * 2.5f : 1f + (float)_random.NextDouble() * 2f; // stop for a chat
                }

                Place(a);
                if (a.Walker != null) AnimateWalker(a, a.TurnLeft > 0f ? 0f : dt);
                else Animate(a, dt);
            }

            SortAgainstBuildings();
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
                float lift = SortLiftAt(a.Feet);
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
            float offset = a.IsCar ? laneOffset : sidewalkOffset * a.Side;
            Vector2 side = right * offset;
            if (a.Walker != null)
            {
                // v0.45.26: round a corner smoothly (the pavement side glides to the new street instead of jumping across).
                a.SideOffset = a.SideReady ? Vector2.MoveTowards(a.SideOffset, side, a.SideGlide) : side;
                a.SideReady = true;
                side = a.SideOffset;
            }

            Vector2 p = Vector2.Lerp(from, to, a.T) + side;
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
            else if (!a.IsFamily && a.Walker == null)
            {
                // Face the direction of travel: screen-left (−X or +Y moves left on screen) flips the sprite.
                float screenDx = (to - from).x;
                if (Mathf.Abs(screenDx) > 0.001f) a.Renderer.flipX = peopleFaceLeft ? screenDx > 0f : screenDx < 0f;
            }

            a.Renderer.transform.localPosition = a.ArtLocal;
        }

        private static void AddSortingGroup(GameObject holder)
        {
            var group = holder.AddComponent<UnityEngine.Rendering.SortingGroup>();
            group.sortingLayerName = SortingLayers.Objects;
        }

        /// <summary>Editor previews: a few people and a car spread along the roads.</summary>
        public void PreviewPopulate(int people, int previewCars, int seed = 3)
        {
            _random = new System.Random(seed);
            BuildGraph();
            for (int i = 0; i < previewCars; i++) Spawn(true);
            for (int i = 0; i < people; i++) Spawn(false);
            for (int i = 0; i < families; i++) SpawnFamily();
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
