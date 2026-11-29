using TownBuilder.Domain;
using UnityEngine;
using UnityEngine.Tilemaps;

namespace TownBuilder
{
    /// <summary>
    /// The street dog (v0.43.1): runs up and down a stretch of street, sitting down and turning round at each end.
    /// The rules (when to sit, stand up, speed up, slow down, which frame) are <see cref="StreetRunner"/>; this component finds the
    /// street on the road tilemap, turns the runner's distance into a world position along it, and shows the runner's frame through
    /// the dog's <see cref="SpriteSheetAnimator"/> (which keeps the frame rate, playback speed and scale settings).
    ///
    /// Speed matches the legs: the importer measured how far the ground slides under the paws per run frame (the stride), so by
    /// default the dog runs exactly stride × frame rate × playback speed, and if a speed is set here instead, the run's frame rate
    /// follows it. The dog art is a side view, so the stride is matched along the screen's horizontal (a street on the isometric
    /// grid also climbs or falls on screen; that part is the ground moving with the camera's slant, not paws sliding).
    /// Cosmetic only: it does not occupy cells, and buildings, roads and saves are unaffected.
    /// </summary>
    [RequireComponent(typeof(SpriteSheetAnimator))]
    public sealed class StreetDog : MonoBehaviour
    {
        [SerializeField] private IsoGrid grid;
        [SerializeField] private Tilemap roadTilemap;
        [Tooltip("Road cell the dog starts on; it runs along this street (the road's row or column through this cell).")]
        [SerializeField] private Vector2Int homeCell = new Vector2Int(19, 16);
        [Tooltip("Sideways from the street's centre line, in cells (negative = the near edge, towards the camera).")]
        [SerializeField] private float sideOffsetCells = -0.42f;
        [Tooltip("How far along the street it may run each way from its start cell (it also stops where the road ends).")]
        [SerializeField, Min(1)] private int maxCellsEachWay = 8;
        [Tooltip("Running speed in world units per second along the street. 0 = matched to the legs (recommended): " +
                 "stride × frame rate × playback speed of the animator.")]
        [SerializeField, Min(0f)] private float runSpeed;
        [Tooltip("Seconds it sits at each end before running back.")]
        [SerializeField, Min(0f)] private float sitSeconds = 2.5f;
        [Tooltip("Share of the running speed it slows to before stopping (the legs slow with it).")]
        [SerializeField, Range(0.2f, 1f)] private float slowDownTo = 0.5f;

        private SpriteSheetAnimator _animator;
        private StreetRunner _runner;
        private Vector3 _from, _to; // street ends (world): position 0 and PathLength

        public StreetRunner Runner => _runner;
        public SpriteSheetAnimator Animator => _animator != null ? _animator : _animator = GetComponent<SpriteSheetAnimator>();
        public Vector3 StreetStart => _from;
        public Vector3 StreetEnd => _to;

        /// <summary>The running speed in use (world units per second along the street).</summary>
        public float RunSpeed { get; private set; }

        /// <summary>Distance per run frame along the street (world units) that keeps the paws planted.</summary>
        public float StridePerFrame { get; private set; }

        /// <summary>True when the dog is drawn facing left (the run art faces left; it is mirrored to face right).</summary>
        public bool FacingLeft => !Animator.Renderer.flipX;

        public void Configure(IsoGrid isoGrid, Tilemap roads, Vector2Int home, float side, int cellsEachWay, float speed, float sit)
        {
            grid = isoGrid;
            roadTilemap = roads;
            homeCell = home;
            sideOffsetCells = side;
            maxCellsEachWay = Mathf.Max(1, cellsEachWay);
            runSpeed = Mathf.Max(0f, speed);
            sitSeconds = Mathf.Max(0f, sit);
            _runner = null;
        }

        private void Start() => Build();

        private void Update()
        {
            if (_runner == null) return;
            Step(Animator.UsesUnscaledTime ? Time.unscaledDeltaTime : Time.deltaTime);
        }

        /// <summary>Advances by <paramref name="seconds"/> (Update, tests, editor previews).</summary>
        public void Step(float seconds)
        {
            if (_runner == null && !Build()) return;
            _runner.Step(seconds);
            Apply();
        }

        /// <summary>Finds the street and starts the dog sitting on its start cell. False if there is no street or no measured stride.</summary>
        public bool Build()
        {
            var anim = Animator.AnimationAsset;
            if (grid == null || grid.UnityGrid == null || anim == null || anim.RunStrideWorld <= 0f) return false;
            if (!anim.TryGetClip("sit", out var sit) || !anim.TryGetClip("stand_up", out var stand) ||
                !anim.TryGetClip("run_start", out var start) || !anim.TryGetClip("run", out var run)) return false;

            // The street: the road's row (along grid X) or column (along grid Y) through the home cell, up to maxCellsEachWay each way.
            bool alongX = IsRoad(homeCell + Vector2Int.right) || IsRoad(homeCell + Vector2Int.left)
                          || !(IsRoad(homeCell + Vector2Int.up) || IsRoad(homeCell + Vector2Int.down));
            var step = alongX ? Vector2Int.right : Vector2Int.up;
            int back = 0, ahead = 0;
            while (back < maxCellsEachWay && IsRoad(homeCell - step * (back + 1))) back++;
            while (ahead < maxCellsEachWay && IsRoad(homeCell + step * (ahead + 1))) ahead++;
            Vector2 side = (alongX ? grid.AxisY : grid.AxisX) * sideOffsetCells;
            _from = World(homeCell - step * back, side);
            _to = World(homeCell + step * ahead, side);
            float length = Vector3.Distance(_from, _to);
            var home = World(homeCell, side);

            // Stride along the street: the art's stride is a horizontal distance on screen; the street runs at a slant.
            float slant = Mathf.Abs((_to - _from).normalized.x);
            float strideX = anim.RunStrideWorld * Animator.Scale;
            StridePerFrame = strideX / Mathf.Max(0.2f, slant);
            float fps = Animator.FramesPerSecond * Mathf.Max(0.01f, Animator.PlaybackSpeed);
            RunSpeed = runSpeed > 0f ? runSpeed : StridePerFrame * fps;

            int stopFrame = anim.StopFrame >= run.firstFrame && anim.StopFrame < run.firstFrame + run.frameCount ? anim.StopFrame : run.firstFrame;
            double startPos = length > 0f ? Vector3.Distance(_from, home) : 0;
            _runner = new StreetRunner(new RunnerSettings
            {
                PathLength = length,
                StartPosition = startPos,
                // Head for the farther end first.
                StartDirection = startPos >= length - startPos ? -1 : 1,
                FramesPerSecond = fps,
                StridePerFrame = StridePerFrame,
                RunSpeed = RunSpeed,
                SitSeconds = sitSeconds,
                SlowFactor = slowDownTo,
                Sit = Clip(sit), StandUp = Clip(stand), RunStart = Clip(start), Run = Clip(run),
                StopFrame = stopFrame,
            });
            Animator.DrivenExternally = true;
            Apply();
            return true;
        }

        private void Apply()
        {
            float t = _runner.Settings.PathLength > 0 ? (float)(_runner.Position / _runner.Settings.PathLength) : 0f;
            transform.position = Vector3.Lerp(_from, _to, t); // sorting follows: the Objects layer sorts by this point (the feet)
            Animator.ShowFrame(_runner.Frame);
            // Face the way it is going (or, sitting, the way it will go next). The run art faces left on screen.
            float screenDx = (_to.x - _from.x) * _runner.Direction;
            Animator.SetMirrored(screenDx > 0f);
        }

        private bool IsRoad(Vector2Int c) => roadTilemap != null && roadTilemap.HasTile(new Vector3Int(c.x, c.y, 0));

        private Vector3 World(Vector2Int cell, Vector2 side)
        {
            Vector2 p = (Vector2)grid.CellCenterWorld(new GridCoord(cell.x, cell.y)) + side;
            return new Vector3(p.x, p.y, 0f);
        }

        private static FrameClip Clip(CharacterAnimation.Clip c) => new FrameClip(c.name, c.firstFrame, c.frameCount, c.loop);
    }
}
