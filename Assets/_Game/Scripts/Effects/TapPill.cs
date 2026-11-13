using TMPro;
using UnityEngine;
using UnityEngine.UI;

namespace TownBuilder
{
    /// <summary>
    /// The dark name pill that appears under a building when it is tapped ("Cottage   Happiness 12", v0.42.0): it pops in, stays a
    /// moment and fades, following its building while the camera moves. One instance, created by <see cref="TownEffects"/> under the
    /// floating text layer (so panels draw over it).
    /// </summary>
    public sealed class TapPill : MonoBehaviour
    {
        private const float Duration = 1.7f;
        private const float Height = 78f;
        private const float PadX = 30f;
        private const float Gap = 22f;

        private RectTransform _layer;
        private Camera _camera;
        private RectTransform _root;
        private CanvasGroup _group;
        private TMP_Text _name;
        private TMP_Text _value;
        private Vector3 _world;
        private float _age = -1f;

        public bool IsShown => _age >= 0f;
        public string Title => _name != null ? _name.text : string.Empty;
        public string Value => _value != null ? _value.text : string.Empty;

        public void Initialize(RectTransform layer, Camera worldCamera, TMP_FontAsset font, Material fontMaterial)
        {
            _layer = layer;
            _camera = worldCamera;

            var go = new GameObject("TapPill", typeof(RectTransform));
            go.layer = layer.gameObject.layer;
            _root = (RectTransform)go.transform;
            _root.SetParent(layer, false);
            _root.anchorMin = _root.anchorMax = new Vector2(0.5f, 0.5f);
            _root.pivot = new Vector2(0.5f, 1f);
            _group = go.AddComponent<CanvasGroup>();
            _group.blocksRaycasts = false;
            _group.interactable = false;

            var bg = go.AddComponent<Image>();
            bg.sprite = CueSprites.Pill;
            bg.type = Image.Type.Sliced;
            bg.raycastTarget = false;

            _name = CreateText("Name", font, fontMaterial, Color.white);
            _value = CreateText("Value", font, fontMaterial, new Color(0.72f, 1f, 0.35f));
            go.SetActive(false);
        }

        private TMP_Text CreateText(string label, TMP_FontAsset font, Material material, Color color)
        {
            var go = new GameObject(label, typeof(RectTransform));
            go.layer = _root.gameObject.layer;
            var rect = (RectTransform)go.transform;
            rect.SetParent(_root, false);
            rect.anchorMin = rect.anchorMax = new Vector2(0.5f, 0.5f);
            var text = go.AddComponent<TextMeshProUGUI>();
            if (font != null) text.font = font;
            text.fontSize = 40;
            text.fontStyle = FontStyles.Bold;
            text.characterSpacing = -4f;
            text.color = color;
            text.alignment = TextAlignmentOptions.Center;
            text.textWrappingMode = TextWrappingModes.NoWrap;
            text.overflowMode = TextOverflowModes.Overflow;
            text.richText = false;
            text.raycastTarget = false;
            if (material != null) text.fontSharedMaterial = material;
            return text;
        }

        /// <summary>Shows the pill under <paramref name="world"/> (the building's footprint corner). An empty value shows the name only.</summary>
        public void Show(Vector3 world, string title, string value)
        {
            if (_root == null) return;
            _world = world;
            _name.text = title;
            _value.text = value ?? string.Empty;
            _value.gameObject.SetActive(!string.IsNullOrEmpty(_value.text));

            float nameWidth = _name.preferredWidth;
            float valueWidth = _value.gameObject.activeSelf ? _value.preferredWidth : 0f;
            float total = nameWidth + (valueWidth > 0f ? Gap + valueWidth : 0f) + PadX * 2f;
            _root.sizeDelta = new Vector2(total, Height);
            var nameRect = (RectTransform)_name.transform;
            nameRect.sizeDelta = new Vector2(nameWidth + 4f, Height);
            nameRect.anchoredPosition = new Vector2(-total * 0.5f + PadX + nameWidth * 0.5f, 0f);
            var valueRect = (RectTransform)_value.transform;
            valueRect.sizeDelta = new Vector2(valueWidth + 4f, Height);
            valueRect.anchoredPosition = new Vector2(total * 0.5f - PadX - valueWidth * 0.5f, 0f);

            _age = 0f;
            _root.gameObject.SetActive(true);
            _root.SetAsLastSibling();
            Layout();
        }

        public void Hide()
        {
            _age = -1f;
            if (_root != null) _root.gameObject.SetActive(false);
        }

        private void Update()
        {
            if (_age < 0f) return;
            _age += Time.unscaledDeltaTime;
            if (_age >= Duration) { Hide(); return; }
            Layout();
        }

        private void Layout()
        {
            var cam = _camera != null ? _camera : Camera.main;
            if (cam == null || _layer == null) return;

            var canvas = _layer.GetComponentInParent<Canvas>();
            var uiCamera = canvas != null && canvas.rootCanvas.renderMode != RenderMode.ScreenSpaceOverlay ? canvas.rootCanvas.worldCamera : null;
            RectTransformUtility.ScreenPointToLocalPointInRectangle(_layer, cam.WorldToScreenPoint(_world), uiCamera, out var local);
            _root.anchoredPosition = local + new Vector2(0f, -6f);

            float scale = _age < 0.14f ? Mathf.Lerp(0.6f, 1.08f, _age / 0.14f) : Mathf.Lerp(1.08f, 1f, Mathf.Clamp01((_age - 0.14f) / 0.12f));
            _root.localScale = Vector3.one * (MotionPreferences.ReduceMotion ? 1f : scale);
            float k = _age / Duration;
            _group.alpha = Mathf.Min(1f, _age * 10f) * (k < 0.7f ? 1f : 1f - (k - 0.7f) / 0.3f);
        }
    }
}
