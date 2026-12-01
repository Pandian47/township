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
        }

        private readonly List<GridCoord> _roadCells = new List<GridCoord>();
        private readonly HashSet<GridCoord> _road = new HashSet<GridCoord>();
        private readonly List<Agent> _agents = new List<Agent>();
        private Town _town;
        private GameContent _content;
        private System.Random _random = new System.Random();
        private float _nextCensus;
        private readonly List<DepthShape> _footprints = new List<DepthShape>();
        private readonly Dictionary<string, float> _artHeights = new Dictionary<string, float>();

        public int People => _agents.FindAll(a => !a.IsCar && !a.IsFamily).Count;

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
                a.T += dt * (a.IsCar ? driveSpeed : a.IsFamily ? familyWalkSpeed : walkSpeed);
                while (a.T >= 1f)
                {
                    a.T -= 1f;
                    var options = Neighbours(a.To);
                    if (options.Count > 1) options.Remove(a.From); // no U-turn unless it's a dead end
                    var next = options.Count > 0 ? options[_random.Next(options.Count)] : a.From;
                    a.From = a.To;
                    a.To = next;
                    if (!a.IsCar && _random.NextDouble() < (a.IsFamily ? 0.12 : 0.08))
                        a.Pause = a.IsFamily ? 2.5f + (float)_random.NextDouble() * 2.5f : 1f + (float)_random.NextDouble() * 2f; // stop for a chat
                }

                Place(a);
                Animate(a, dt);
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
                // v0.45.15: inside a building's footprint (the mountain's tunnel): hidden until they come out the other side.
                var g = GridPoint(a.Feet);
                bool inside = false;
                foreach (var f in _footprints)
                    if (IsoDepth.Inside(g.x, g.y, f.Footprint)) { inside = true; break; }
                if (a.Renderer.enabled == inside) a.Renderer.enabled = !inside;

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

        /// <summary>Every walker and vehicle: where they stand (grid) and whether they are shown (tests).</summary>
        public IEnumerable<(Vector2 grid, bool shown)> AgentVisibility()
        {
            foreach (var a in _agents) yield return (GridPoint(a.Feet), a.Renderer.enabled);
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
            Vector2 p = Vector2.Lerp(from, to, a.T) + right * offset;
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
            else if (!a.IsFamily)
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
        }
    }
}
