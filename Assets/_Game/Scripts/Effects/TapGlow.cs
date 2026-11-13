using System.Collections.Generic;
using UnityEngine;

namespace TownBuilder
{
    /// <summary>
    /// The soft white glow around a building's outline for a moment when it is tapped (v0.42.0). Same technique as
    /// <see cref="SelectionOutline"/>: offset copies of the building's sprites drawn as a flat colour, hidden inside the
    /// building's own shape by a SpriteMask, so only a rim shows; two rings (a bright inner one and a fainter outer one) make it
    /// look soft. The copies are children of the building's sprite, so the glow follows the bump. It rises in a few frames and
    /// fades out over about half a second. Skipped with Reduce motion.
    /// </summary>
    public sealed class TapGlow : MonoBehaviour
    {
        private const float Duration = 0.6f;
        private const float RiseFraction = 0.14f;
        private static readonly Color Colour = new Color(1f, 1f, 0.92f, 1f);

        private static readonly Vector2[] Directions =
        {
            new Vector2(1f, 0f), new Vector2(-1f, 0f), new Vector2(0f, 1f), new Vector2(0f, -1f),
            new Vector2(0.7071f, 0.7071f), new Vector2(-0.7071f, 0.7071f), new Vector2(0.7071f, -0.7071f), new Vector2(-0.7071f, -0.7071f),
        };

        // (distance from the edge in world units, strongest alpha) for the two rings.
        private static readonly (float distance, float alpha)[] Rings = { (0.05f, 0.55f), (0.11f, 0.26f) };

        private sealed class Glow
        {
            public BuildingView View;
            public float Age;
            public readonly List<GameObject> Parts = new List<GameObject>();
            public readonly List<(SpriteRenderer renderer, float alpha)> Rims = new List<(SpriteRenderer, float)>();
        }

        private readonly Dictionary<BuildingView, Glow> _active = new Dictionary<BuildingView, Glow>();
        private Material _silhouette;

        public int ActiveCount => _active.Count;

        /// <summary>Number of rim sprites currently drawn (tests).</summary>
        public int RimCount
        {
            get
            {
                int n = 0;
                foreach (var g in _active.Values) n += g.Rims.Count;
                return n;
            }
        }

        public void Initialize(Material silhouetteMaterial) => _silhouette = silhouetteMaterial;

        /// <summary>Starts (or restarts) the glow around <paramref name="view"/>.</summary>
        public void Play(BuildingView view)
        {
            if (view == null || view.SpriteRenderer == null || MotionPreferences.ReduceMotion) return;

            if (_active.TryGetValue(view, out var existing))
            {
                existing.Age = 0f; // tapped again: flash again
                return;
            }

            var glow = new Glow { View = view };
            foreach (var source in view.GetComponentsInChildren<SpriteRenderer>())
            {
                if (source.sprite == null || !source.enabled || source.sortingLayerID != view.SpriteRenderer.sortingLayerID) continue;

                var mask = new GameObject("GlowMask").AddComponent<SpriteMask>();
                mask.transform.SetParent(source.transform, false);
                mask.sprite = source.sprite;
                mask.alphaCutoff = 0.1f;
                glow.Parts.Add(mask.gameObject);

                var lossy = source.transform.lossyScale;
                foreach (var (distance, alpha) in Rings)
                {
                    foreach (var dir in Directions)
                    {
                        var rim = new GameObject("GlowRim").AddComponent<SpriteRenderer>();
                        rim.transform.SetParent(source.transform, false);
                        rim.transform.localPosition = new Vector3(dir.x * distance / Mathf.Max(0.0001f, lossy.x),
                            dir.y * distance / Mathf.Max(0.0001f, lossy.y), 0f);
                        rim.sprite = source.sprite;
                        rim.flipX = source.flipX;
                        rim.flipY = source.flipY;
                        if (_silhouette != null) rim.sharedMaterial = _silhouette;
                        rim.sortingLayerName = SortingLayers.Effects;
                        rim.maskInteraction = SpriteMaskInteraction.VisibleOutsideMask;
                        rim.color = new Color(Colour.r, Colour.g, Colour.b, 0f);
                        glow.Rims.Add((rim, alpha));
                        glow.Parts.Add(rim.gameObject);
                    }
                }
            }

            _active[view] = glow;
        }

        private void Update()
        {
            if (_active.Count == 0) return;
            float dt = Mathf.Min(Time.unscaledDeltaTime, BuildingView.MaxFrameSeconds);
            List<BuildingView> done = null;
            foreach (var pair in _active)
            {
                var g = pair.Value;
                g.Age += dt;
                float k = g.Age / Duration;
                if (g.View == null || k >= 1f) { (done ??= new List<BuildingView>()).Add(pair.Key); continue; }

                // Quick rise, then a smooth fade.
                float envelope = k < RiseFraction ? k / RiseFraction : 1f - Mathf.SmoothStep(0f, 1f, (k - RiseFraction) / (1f - RiseFraction));
                foreach (var (renderer, alpha) in g.Rims)
                    if (renderer != null) renderer.color = new Color(Colour.r, Colour.g, Colour.b, alpha * envelope);
            }

            if (done == null) return;
            foreach (var key in done)
            {
                foreach (var part in _active[key].Parts)
                    if (part != null) Destroy(part); // (children of a destroyed building are already gone)
                _active.Remove(key);
            }
        }
    }
}
