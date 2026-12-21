using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Rendering;

namespace TownBuilder
{
    /// <summary>Visual representation of a building (or of the placement preview). Holds no game state of its own.</summary>
    [RequireComponent(typeof(SpriteRenderer))]
    public sealed class BuildingView : MonoBehaviour
    {
        [SerializeField] private SpriteRenderer spriteRenderer;

        private readonly Vector2[] _silhouette = new Vector2[6];

        /// <summary>How high a picked-up building rises (world units).</summary>
        public const float LiftHeight = 0.14f;
        private const int LiftedSortingOrder = 1000;

        // Lift / put-down motion, measured from the reference recording: a quick jump past the final height that settles back
        // (and a small crouch-and-stretch pop on top), and a quick drop that dips into the ground and rebounds when it lands.
        // Times in seconds, values as a share of LiftHeight; ease 0 = out, 1 = smooth, 2 = in.
        private static readonly float[] RaiseTimes = { 0f, 0.10f, 0.26f, 0.42f };
        private static readonly float[] RaiseTo = { 0f, 0.75f, 1.12f, 1f };
        private static readonly int[] RaiseEase = { 1, 0, 1, 1 };
        private static readonly float[] LowerTimes = { 0f, 0.12f, 0.26f, 0.42f };
        private static readonly float[] LowerTo = { 1f, -0.3f, -0.12f, 0f };
        private static readonly int[] LowerEase = { 1, 1, 1, 1 };
        /// <summary>Longest frame the motion counts for: the Editor hitches when the first lift builds its pictures.</summary>
        public const float MaxFrameSeconds = 1f / 30f;
        private const float LandingTime = 0.11f;

        private Vector3 _anchor;
        private float _lift;
        private bool _lifted;
        private float _motionAge = -1f;
        private bool _landed;
        private readonly float[] _from = new float[4];
        private int _baseSortingOrder;
        private bool _orderRaised;
        private Sprite _topSprite;
        private float _topY;
        private readonly List<(SpriteRenderer renderer, int order)> _raisedChildren = new List<(SpriteRenderer, int)>();

        /// <summary>The building's place on the ground (its position without the lift).</summary>
        public Vector3 Anchor => _anchor;

        /// <summary>True while the building is picked up (edit mode).</summary>
        public bool Lifted => _lifted;

        public string InstanceId { get; private set; }
        public BuildingDefinition Definition { get; private set; }
        public SpriteRenderer SpriteRenderer => spriteRenderer;

        /// <summary>Shown in its rotated facing (v0.40.0).</summary>
        public bool Flipped { get; private set; }

        /// <summary>True when the rotated facing is the normal picture mirrored (no own right-facing picture).</summary>
        public bool Mirrored => Flipped && (Definition == null || Definition.FlippedSprite == null);

        /// <summary>
        /// The picture for the current facing (frame 0 when animated), fitted to the footprint when it is much too
        /// large (<see cref="SpriteFit"/>, v0.40.2).
        /// </summary>
        public Sprite FacingSprite => Definition == null ? null
            : Fitted(Flipped && Definition.FlippedSprite != null ? Definition.FlippedSprite : Definition.Sprite);

        /// <summary>Any picture of this building (seasonal ones too) as it should be drawn on its plot.</summary>
        public Sprite Fitted(Sprite sprite) => Definition == null ? sprite : SpriteFit.ForFootprint(sprite, Definition.FootprintSize);

        /// <summary>
        /// Where a point measured 0-1 on the NORMAL picture (from its bottom-left) is now, relative to the building's anchor
        /// (unscaled): effects such as chimney smoke, grain and Z letters use it, so they follow the rotated facing too.
        /// A right-facing picture is assumed to be roughly the mirror image of the normal one.
        /// </summary>
        public Vector3 PointLocal(Vector2 point)
        {
            var sprite = spriteRenderer.sprite;
            if (sprite == null) return Vector3.zero;
            float ppu = sprite.pixelsPerUnit;
            var rect = sprite.rect;
            float y = (point.y * rect.height - sprite.pivot.y) / ppu;
            if (Mirrored) return new Vector3(-(point.x * rect.width - sprite.pivot.x) / ppu, y, 0f);
            float px = Flipped ? 1f - point.x : point.x;
            return new Vector3((px * rect.width - sprite.pivot.x) / ppu, y, 0f);
        }

        private void Awake()
        {
            if (spriteRenderer == null) spriteRenderer = GetComponent<SpriteRenderer>();
        }

        public void Setup(string instanceId, BuildingDefinition definition)
        {
            if (spriteRenderer == null) spriteRenderer = GetComponent<SpriteRenderer>();
            InstanceId = instanceId;
            Definition = definition;
            Flipped = false;
            spriteRenderer.flipX = false;
            spriteRenderer.sprite = FacingSprite;
            spriteRenderer.sortingLayerName = SortingLayers.Objects;
            spriteRenderer.spriteSortPoint = SpriteSortPoint.Pivot;
            spriteRenderer.color = Color.white;

            string shortId = string.IsNullOrEmpty(instanceId) ? "?" : instanceId.Substring(0, Mathf.Min(6, instanceId.Length));
            gameObject.name = $"{definition.Id}_{shortId}";
        }

        public void SetAnchor(Vector3 worldAnchor)
        {
            _anchor = new Vector3(worldAnchor.x, worldAnchor.y, 0f);
            ApplyLift();
        }

        /// <summary>
        /// Picks the building up (rises a little and draws in front of everything) or puts it back down (v0.42.0).
        /// Only the picture moves: <see cref="Anchor"/>, the footprint and hit tests stay on the ground. Instant with Reduce motion.
        /// </summary>
        public void SetLifted(bool lifted)
        {
            if (lifted == _lifted && _motionAge < 0f) return;
            _lifted = lifted;
            if (MotionPreferences.ReduceMotion || !isActiveAndEnabled)
            {
                _lift = lifted ? LiftHeight : 0f;
                _motionAge = -1f;
                ApplyLift();
                return;
            }

            _motionAge = 0f;
            _landed = false;
            _from[0] = _lift / LiftHeight; // carries on from wherever it is
            if (lifted) PopAnimator.Play(transform, PopAnimator.Style.Squash, 0.06f, 0.35f); // crouch, then stretch up
            ApplyLift();
        }

        private void Update()
        {
            if (_motionAge < 0f) return;
            _motionAge += Mathf.Min(Time.unscaledDeltaTime, MaxFrameSeconds); // a slow frame must not swallow the whole bump
            float ratio;
            if (_lifted)
            {
                ratio = Evaluate(_motionAge, RaiseTimes, RaiseTo, RaiseEase, _from[0]);
                if (_motionAge >= RaiseTimes[RaiseTimes.Length - 1]) { ratio = 1f; _motionAge = -1f; }
            }
            else
            {
                ratio = Evaluate(_motionAge, LowerTimes, LowerTo, LowerEase, _from[0]);
                if (!_landed && _motionAge >= LandingTime)
                {
                    _landed = true;
                    PopAnimator.Play(transform, PopAnimator.Style.Squash, 0.07f, 0.35f); // lands: squash and settle
                }

                if (_motionAge >= LowerTimes[LowerTimes.Length - 1]) { ratio = 0f; _motionAge = -1f; }
            }

            _lift = ratio * LiftHeight;
            ApplyLift();
        }

        private static float Evaluate(float t, float[] times, float[] to, int[] ease, float start)
        {
            float previous = start;
            for (int i = 1; i < times.Length; i++)
            {
                if (t <= times[i])
                {
                    float u = Mathf.Clamp01((t - times[i - 1]) / (times[i] - times[i - 1]));
                    float e = ease[i] == 0 ? 1f - (1f - u) * (1f - u) : ease[i] == 2 ? u * u : u * u * (3f - 2f * u);
                    return Mathf.Lerp(previous, to[i], e);
                }

                previous = to[i];
            }

            return to[to.Length - 1];
        }

        private void ApplyLift()
        {
            transform.position = new Vector3(_anchor.x, _anchor.y + _lift, 0f);
            bool raise = _motionAge >= 0f || _lift > 0.0001f || _lifted;
            if (raise && !_orderRaised)
            {
                _baseSortingOrder = spriteRenderer.sortingOrder;
                spriteRenderer.sortingOrder = LiftedSortingOrder;
                RaiseChildren(LiftedSortingOrder - _baseSortingOrder);
                _orderRaised = true;
            }
            else if (!raise && _orderRaised)
            {
                spriteRenderer.sortingOrder = _baseSortingOrder;
                foreach (var (child, order) in _raisedChildren)
                    if (child != null) child.sortingOrder = order;
                _raisedChildren.Clear();
                _orderRaised = false;
            }
        }

        /// <summary>
        /// v0.45.51: pictures drawn on the building (a field's crops) are lifted with it, keeping their place just in front of it,
        /// so a carried field still shows its crops on top of the soil.
        /// </summary>
        private void RaiseChildren(int by)
        {
            _raisedChildren.Clear();
            foreach (var child in GetComponentsInChildren<SpriteRenderer>(true))
            {
                if (child == spriteRenderer || child.sortingLayerID != spriteRenderer.sortingLayerID) continue;
                _raisedChildren.Add((child, child.sortingOrder));
                child.sortingOrder += by;
            }
        }

        /// <summary>
        /// Shows the normal or rotated facing: the building's own right-facing picture if it has one, otherwise the
        /// normal picture mirrored around its pivot (the footprint's bottom corner, so it stays on its cells).
        /// </summary>
        public void SetFacing(bool flipped)
        {
            Flipped = flipped;
            spriteRenderer.sprite = FacingSprite;
            spriteRenderer.flipX = Mirrored;
        }

        public void SetTint(Color color) => spriteRenderer.color = color;

        /// <summary>
        /// v0.45.52: how far the picture's visible pixels reach above its pivot (world units). The picture's full rectangle has
        /// empty space above a flat field, which made a field catch taps meant for the field behind it.
        /// </summary>
        private float VisibleTop()
        {
            var sprite = spriteRenderer.sprite;
            if (sprite != _topSprite)
            {
                _topSprite = sprite;
                _topY = SpriteFit.VisibleUnits(sprite).yMax;
            }

            return _topY * Mathf.Abs(transform.lossyScale.y);
        }

        /// <summary>Hit test against the building's isometric silhouette (footprint diamond extruded to the sprite top).</summary>
        public bool HitTest(Vector2 worldPoint, Vector2 axisX, Vector2 axisY)
        {
            if (Definition == null || spriteRenderer.sprite == null) return false;
            var size = Domain.PlacedBuilding.SizeFor(Definition.FootprintSize, Flipped);
            IsoMath.BuildingSilhouette(_anchor, axisX, axisY, size.X, size.Y, _anchor.y + VisibleTop(), _silhouette);
            return IsoMath.ConvexContains(_silhouette, worldPoint);
        }
    }
}
