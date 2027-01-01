using System.Collections.Generic;
using UnityEngine;

namespace TownBuilder
{
    /// <summary>
    /// Developer mode (v0.45.61): "NPC X-ray". Everyone on foot (the rendered walkers and the street dog) gets a flat red copy
    /// of their picture and a red ring at their feet, drawn over everything, so they can be followed behind buildings and
    /// through the mountain like an infrared camera. Switched by <see cref="DevPanel"/>, off when the town opens. Cosmetic:
    /// only follows the pictures, changes nothing.
    /// </summary>
    public sealed class DevNpcXray : MonoBehaviour
    {
        /// <summary>Above the grid lines (Effects, 0) and carried walkers (30000).</summary>
        public const int SortingOrder = 31000;

        private static readonly Color Silhouette = new Color(1f, 0.1f, 0.08f, 0.55f);
        private static readonly Color Ring = new Color(1f, 0.1f, 0.08f, 0.95f);
        private const float RingWidth = 0.34f; // world units across (half as tall: lies on the ground)

        private sealed class Mark
        {
            public SpriteRenderer Source;
            public SpriteRenderer Ghost;
            public SpriteRenderer Ring;
        }

        private readonly List<Mark> _marks = new List<Mark>();
        private readonly HashSet<SpriteRenderer> _seen = new HashSet<SpriteRenderer>();
        private StreetLife _street;
        private Material _silhouette;
        private Sprite _ring;
        private Texture2D _ringTexture;

        public bool IsShown => gameObject.activeSelf;

        /// <summary>How many people are marked now (tests).</summary>
        public int MarkCount
        {
            get
            {
                int n = 0;
                foreach (var m in _marks) if (m.Ghost.enabled) n++;
                return n;
            }
        }

        public static DevNpcXray Create(StreetLife street)
        {
            var xray = new GameObject("DevNpcXray").AddComponent<DevNpcXray>();
            xray._street = street;
            // A flat colour from the picture's outline (the text shader uses only the texture's alpha); tinted copy if missing.
            var shader = Shader.Find("GUI/Text Shader");
            xray._silhouette = shader != null ? new Material(shader) : new Material(Shader.Find("Sprites/Default"));
            xray.gameObject.SetActive(false);
            return xray;
        }

        public void SetShown(bool shown)
        {
            gameObject.SetActive(shown);
            if (shown) LateUpdate();
        }

        private void LateUpdate()
        {
            if (_street == null) return;
            _seen.Clear();
            foreach (var r in _street.PedestrianRenderers())
            {
                if (!_seen.Add(r)) continue;
                var m = _marks.Find(x => x.Source == r) ?? AddMark(r);
                Follow(m);
            }

            foreach (var m in _marks)
                if (!_seen.Contains(m.Source)) Hide(m); // gone (deleted, never drawn)
        }

        private Mark AddMark(SpriteRenderer source)
        {
            var ghost = new GameObject("Xray_" + (source.transform.parent != null ? source.transform.parent.name : source.name)).AddComponent<SpriteRenderer>();
            ghost.transform.SetParent(transform, false);
            ghost.sharedMaterial = _silhouette;
            ghost.color = Silhouette;
            ghost.sortingLayerName = SortingLayers.Effects;
            ghost.sortingOrder = SortingOrder;
            var ring = new GameObject("Ring").AddComponent<SpriteRenderer>();
            ring.transform.SetParent(transform, false);
            ring.sprite = RingSprite();
            ring.color = Ring;
            ring.sortingLayerName = SortingLayers.Effects;
            ring.sortingOrder = SortingOrder - 1;
            var m = new Mark { Source = source, Ghost = ghost, Ring = ring };
            _marks.Add(m);
            return m;
        }

        private static void Follow(Mark m)
        {
            var src = m.Source;
            bool on = src != null && src.enabled && src.gameObject.activeInHierarchy && src.sprite != null;
            m.Ghost.enabled = m.Ring.enabled = on;
            if (!on) return;
            var t = src.transform;
            m.Ghost.sprite = src.sprite;
            m.Ghost.flipX = src.flipX;
            m.Ghost.flipY = src.flipY;
            m.Ghost.transform.SetPositionAndRotation(t.position, t.rotation);
            m.Ghost.transform.localScale = t.lossyScale;
            // The ring at the feet: the walkers' pivot is at their feet; the dog's too (bottom of the picture).
            m.Ring.transform.position = t.position;
        }

        private static void Hide(Mark m)
        {
            if (m.Ghost != null) m.Ghost.enabled = false;
            if (m.Ring != null) m.Ring.enabled = false;
        }

        /// <summary>A thin red ellipse lying on the ground, drawn once.</summary>
        private Sprite RingSprite()
        {
            if (_ring != null) return _ring;
            const int w = 64, h = 32;
            _ringTexture = new Texture2D(w, h, TextureFormat.RGBA32, false) { filterMode = FilterMode.Bilinear, wrapMode = TextureWrapMode.Clamp };
            var pixels = new Color32[w * h];
            for (int y = 0; y < h; y++)
            for (int x = 0; x < w; x++)
            {
                float dx = (x + 0.5f - w * 0.5f) / (w * 0.5f), dy = (y + 0.5f - h * 0.5f) / (h * 0.5f);
                float d = Mathf.Sqrt(dx * dx + dy * dy); // 1 on the ellipse
                float a = Mathf.Clamp01(1f - Mathf.Abs(d - 0.82f) / 0.14f);
                pixels[y * w + x] = new Color32(255, 255, 255, (byte)(a * 255f));
            }

            _ringTexture.SetPixels32(pixels);
            _ringTexture.Apply(false, true);
            _ring = Sprite.Create(_ringTexture, new Rect(0, 0, w, h), new Vector2(0.5f, 0.5f), w / RingWidth);
            return _ring;
        }

        private void OnDestroy()
        {
            Destroy(_silhouette);
            if (_ring != null) Destroy(_ring);
            if (_ringTexture != null) Destroy(_ringTexture);
        }
    }
}
