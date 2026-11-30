using System.Collections.Generic;
using TMPro;
using TownBuilder.Domain;
using UnityEngine;
using UnityEngine.UI;

namespace TownBuilder
{
    /// <summary>
    /// A countdown bar above every plot being cleared (v0.43.8): a dark rounded track, a blue fill growing with the real progress
    /// (elapsed time over the original duration), a golden clock on the left and white outlined time ("1D 12H", "10H 22M",
    /// "32M 15S", "59S"). Each plot has its own bar and its own timer; bars that would overlap on screen are nudged apart.
    /// Lives on a full-screen RectTransform at the back of the HUD canvas, like the floating labels. The text changes only
    /// when the shown value changes; the fill eases smoothly.
    /// v0.45.2: when the time is up the bar gives way to a bobbing white bubble with a "!" that waits for a tap; tapping it (or
    /// the plot) hands the land over.
    /// </summary>
    public sealed class ClearingTimerLayer : MonoBehaviour
    {
        [SerializeField] private LandController landController;
        [SerializeField] private LandClearingSites sites;
        [SerializeField] private Camera worldCamera;
        [SerializeField] private Sprite barSprite;
        [SerializeField] private Sprite clockSprite;
        [SerializeField] private TMP_FontAsset font;
        [SerializeField] private Material fontMaterial;
        [SerializeField] private Vector2 barSize = new Vector2(250f, 54f);
        [SerializeField] private float clockSize = 78f;
        [SerializeField] private Vector2 bubbleSize = new Vector2(92f, 100f);

        private sealed class Timer
        {
            public PlotCoord Plot;
            public RectTransform Root;
            public RectTransform FillMask;
            public TMP_Text Text;
            public GameObject Bar;
            public RectTransform Bubble;
            public bool Ready;
            public string Shown;
            public float Fill = -1f;
        }

        private readonly Dictionary<PlotCoord, Timer> _timers = new Dictionary<PlotCoord, Timer>();
        private readonly Stack<Timer> _pool = new Stack<Timer>();
        private readonly List<Timer> _order = new List<Timer>();
        private RectTransform _rect;
        private Canvas _canvas;

        public int Count => _timers.Count;

        /// <summary>The text shown for a plot (tests), or null.</summary>
        public string TextFor(PlotCoord plot) => _timers.TryGetValue(plot, out var t) ? t.Text.text : null;

        /// <summary>The fill shown for a plot, 0..1 (tests), or -1.</summary>
        public float FillFor(PlotCoord plot) => _timers.TryGetValue(plot, out var t) ? t.Fill : -1f;

        /// <summary>True when a plot shows the "!" bubble (time up, waiting for a tap) (tests).</summary>
        public bool ShowsReady(PlotCoord plot) => _timers.TryGetValue(plot, out var t) && t.Ready && t.Bubble.gameObject.activeSelf;

        /// <summary>Taps a plot's bubble (tests).</summary>
        public void TapBubble(PlotCoord plot)
        {
            if (_timers.TryGetValue(plot, out var t)) t.Bubble.GetComponent<Button>().onClick.Invoke();
        }

        private float _clock;

        private void LateUpdate() => Refresh(Time.unscaledDeltaTime);

        /// <summary>Matches the bars to the plots being cleared and lays them out (LateUpdate; previews call it directly).</summary>
        public void Refresh(float dt)
        {
            var land = landController != null ? landController.Land : null;
            if (land == null) return;
            if (_rect == null) _rect = (RectTransform)transform;
            if (_canvas == null) _canvas = GetComponentInParent<Canvas>();

            // Add / remove bars.
            var gone = new List<PlotCoord>();
            foreach (var plot in _timers.Keys)
                if (!land.IsClearing(plot)) gone.Add(plot);
            foreach (var plot in gone)
            {
                var t = _timers[plot];
                t.Root.gameObject.SetActive(false);
                _timers.Remove(plot);
                _pool.Push(t);
            }

            foreach (var c in land.Clearings)
                if (!_timers.ContainsKey(c.Plot)) _timers[c.Plot] = Take(c.Plot);

            var cam = worldCamera != null ? worldCamera : Camera.main;
            if (cam == null) return;
            var uiCamera = _canvas != null && _canvas.renderMode != RenderMode.ScreenSpaceOverlay ? _canvas.worldCamera : null;
            long now = landController.NowUnixMs;
            _clock += dt;
            _order.Clear();
            foreach (var c in land.Clearings)
            {
                var t = _timers[c.Plot];
                var world = sites != null ? sites.PlotTop(c.Plot) : Vector3.zero;
                Vector2 screen = cam.WorldToScreenPoint(world);
                RectTransformUtility.ScreenPointToLocalPointInRectangle(_rect, screen, uiCamera, out var local);
                t.Root.anchoredPosition = local;

                bool ready = c.IsDue(now);
                if (ready != t.Ready)
                {
                    t.Ready = ready;
                    t.Bar.SetActive(!ready);
                    t.Bubble.gameObject.SetActive(ready);
                }

                if (ready)
                {
                    // Bobs up and down and breathes a little, so it catches the eye.
                    float phase = _clock * 3.2f + c.Plot.X * 0.7f + c.Plot.Y * 1.3f;
                    t.Bubble.anchoredPosition = new Vector2(0f, 26f + Mathf.Sin(phase) * 9f);
                    float pulse = 1f + Mathf.Sin(phase * 2f) * 0.035f;
                    t.Bubble.localScale = new Vector3(pulse, pulse, 1f);
                    _order.Add(t);
                    continue;
                }

                string text = ClearingRules.Format(c.RemainingMs(now));
                if (t.Shown != text)
                {
                    t.Shown = text;
                    t.Text.text = text;
                }

                float target = (float)c.Progress(now);
                // Eases towards the real progress (smooth, and catches up at once after a jump such as loading).
                t.Fill = t.Fill < 0f || dt <= 0f ? target : Mathf.Lerp(t.Fill, target, 1f - Mathf.Exp(-dt * 6f));
                t.FillMask.sizeDelta = new Vector2(barSize.x * Mathf.Clamp01(t.Fill), barSize.y);
                _order.Add(t);
            }

            Separate();
        }

        /// <summary>Bars that overlap on screen: the higher one moves up until they don't.</summary>
        private void Separate()
        {
            _order.Sort((a, b) => a.Root.anchoredPosition.y.CompareTo(b.Root.anchoredPosition.y));
            float w = barSize.x + clockSize * 0.5f + 12f, h = Mathf.Max(barSize.y, clockSize) + 6f;
            for (int i = 1; i < _order.Count; i++)
            for (int j = 0; j < i; j++)
            {
                var a = _order[j].Root.anchoredPosition;
                var b = _order[i].Root.anchoredPosition;
                if (Mathf.Abs(a.x - b.x) < w && b.y - a.y < h)
                    _order[i].Root.anchoredPosition = new Vector2(b.x, a.y + h);
            }
        }

        private Timer Take(PlotCoord plot)
        {
            var t = _pool.Count > 0 ? _pool.Pop() : Create();
            t.Plot = plot;
            t.Shown = null;
            t.Fill = -1f;
            t.Ready = false;
            t.Bar.SetActive(true);
            t.Bubble.gameObject.SetActive(false);
            t.Root.gameObject.SetActive(true);
            t.Root.name = $"ClearingTimer_{plot.Id}";
            return t;
        }

        private Timer Create()
        {
            var root = new GameObject("ClearingTimer", typeof(RectTransform)).GetComponent<RectTransform>();
            root.SetParent(transform, false);
            root.sizeDelta = barSize;
            var barGo = new GameObject("Bar", typeof(RectTransform));
            var barRoot = (RectTransform)barGo.transform;
            barRoot.SetParent(root, false);
            Stretch(barRoot);

            // Track (dark, see-through), fill (blue, revealed left to right by a mask so the round ends stay round).
            var track = Img("Track", barRoot, barSprite, new Color(0.08f, 0.12f, 0.2f, 0.72f));
            Stretch(track.rectTransform);
            var maskGo = new GameObject("FillMask", typeof(RectTransform), typeof(RectMask2D));
            var mask = maskGo.GetComponent<RectTransform>();
            mask.SetParent(barRoot, false);
            mask.anchorMin = mask.anchorMax = mask.pivot = new Vector2(0f, 0.5f);
            mask.anchoredPosition = Vector2.zero;
            mask.sizeDelta = new Vector2(0f, barSize.y);
            var fill = Img("Fill", mask, barSprite, new Color(0.2f, 0.62f, 1f, 1f));
            var fr = fill.rectTransform;
            fr.anchorMin = fr.anchorMax = fr.pivot = new Vector2(0f, 0.5f);
            fr.sizeDelta = barSize;
            var shine = Img("Shine", fr, barSprite, new Color(1f, 1f, 1f, 0.22f));
            var sr = shine.rectTransform;
            sr.anchorMin = new Vector2(0f, 0.55f);
            sr.anchorMax = new Vector2(1f, 0.92f);
            sr.offsetMin = new Vector2(10f, 0f);
            sr.offsetMax = new Vector2(-10f, 0f);

            // Clock on the left, overlapping the bar.
            var clock = Img("Clock", barRoot, clockSprite, Color.white);
            clock.preserveAspect = true;
            var cr = clock.rectTransform;
            cr.anchorMin = cr.anchorMax = new Vector2(0f, 0.5f);
            cr.sizeDelta = new Vector2(clockSize, clockSize);
            cr.anchoredPosition = new Vector2(0f, 0f);

            // Time: white, bold, dark outline.
            var textGo = new GameObject("Time", typeof(RectTransform));
            var tr = textGo.GetComponent<RectTransform>();
            tr.SetParent(barRoot, false);
            tr.anchorMin = Vector2.zero;
            tr.anchorMax = Vector2.one;
            tr.offsetMin = new Vector2(clockSize * 0.5f + 4f, 0f);
            tr.offsetMax = new Vector2(-8f, 0f);
            var text = textGo.AddComponent<TextMeshProUGUI>();
            text.font = font != null ? font : TMP_Settings.defaultFontAsset;
            if (fontMaterial != null) text.fontSharedMaterial = fontMaterial;
            text.fontSize = 34f;
            text.fontStyle = FontStyles.Bold;
            text.alignment = TextAlignmentOptions.Center;
            text.color = Color.white;
            text.raycastTarget = false;
            text.textWrappingMode = TextWrappingModes.NoWrap;

            var bubble = CreateBubble(root);
            bubble.GetComponent<Button>().onClick.AddListener(() =>
            {
                foreach (var pair in _timers)
                    if (pair.Value.Bubble == bubble) { landController.Collect(pair.Key); break; }
            });
            return new Timer { Root = root, FillMask = mask, Text = text, Bar = barGo, Bubble = bubble };
        }

        /// <summary>The "ready" bubble: a dark rim, a white body with a small tail pointing down at the site, and a bold yellow "!".</summary>
        private RectTransform CreateBubble(RectTransform root)
        {
            var go = new GameObject("ReadyBubble", typeof(RectTransform));
            var rt = (RectTransform)go.transform;
            rt.SetParent(root, false);
            rt.anchorMin = rt.anchorMax = new Vector2(0.5f, 0.5f);
            rt.pivot = new Vector2(0.5f, 0f);
            rt.sizeDelta = bubbleSize;

            var tailRim = Img("TailRim", rt, null, new Color(0.36f, 0.24f, 0.14f));
            var tr = tailRim.rectTransform;
            tr.anchorMin = tr.anchorMax = new Vector2(0.5f, 0f);
            tr.sizeDelta = new Vector2(30f, 30f);
            tr.anchoredPosition = new Vector2(0f, 2f);
            tr.localRotation = Quaternion.Euler(0f, 0f, 45f);

            var rim = Img("Rim", rt, barSprite, new Color(0.36f, 0.24f, 0.14f));
            Stretch(rim.rectTransform);
            rim.raycastTarget = true;
            var body = Img("Body", rt, barSprite, new Color(1f, 0.99f, 0.95f));
            Stretch(body.rectTransform);
            body.rectTransform.offsetMin = new Vector2(6f, 6f);
            body.rectTransform.offsetMax = new Vector2(-6f, -6f);
            var tail = Img("Tail", rt, null, new Color(1f, 0.99f, 0.95f));
            var tl = tail.rectTransform;
            tl.anchorMin = tl.anchorMax = new Vector2(0.5f, 0f);
            tl.sizeDelta = new Vector2(20f, 20f);
            tl.anchoredPosition = new Vector2(0f, 7f);
            tl.localRotation = Quaternion.Euler(0f, 0f, 45f);

            var markGo = new GameObject("Mark", typeof(RectTransform));
            var mr = (RectTransform)markGo.transform;
            mr.SetParent(rt, false);
            Stretch(mr);
            mr.offsetMin = new Vector2(0f, 4f);
            var mark = markGo.AddComponent<TextMeshProUGUI>();
            mark.font = font != null ? font : TMP_Settings.defaultFontAsset;
            if (fontMaterial != null) mark.fontSharedMaterial = fontMaterial;
            mark.text = "!";
            mark.fontSize = 76f;
            mark.fontStyle = FontStyles.Bold;
            mark.alignment = TextAlignmentOptions.Center;
            mark.color = new Color(1f, 0.8f, 0.1f);
            mark.raycastTarget = false;

            var button = go.AddComponent<Button>();
            button.targetGraphic = rim;
            button.transition = Selectable.Transition.None;
            go.SetActive(false);
            return rt;
        }

        private static Image Img(string name, Transform parent, Sprite sprite, Color color)
        {
            var go = new GameObject(name, typeof(RectTransform), typeof(Image));
            go.transform.SetParent(parent, false);
            var img = go.GetComponent<Image>();
            img.sprite = sprite;
            img.type = sprite != null && sprite.border != Vector4.zero ? Image.Type.Sliced : Image.Type.Simple;
            img.color = color;
            img.raycastTarget = false;
            return img;
        }

        private static void Stretch(RectTransform r)
        {
            r.anchorMin = Vector2.zero;
            r.anchorMax = Vector2.one;
            r.offsetMin = r.offsetMax = Vector2.zero;
        }

#if UNITY_EDITOR
        public void EditorConfigure(LandController land, LandClearingSites siteView, Camera cam, Sprite bar, Sprite clock, TMP_FontAsset textFont, Material outline)
        {
            landController = land;
            sites = siteView;
            worldCamera = cam;
            barSprite = bar;
            clockSprite = clock;
            font = textFont;
            fontMaterial = outline;
        }
#endif
    }
}
