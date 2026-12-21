using System;
using System.Collections.Generic;
using TMPro;
using TownBuilder.Domain;
using UnityEngine;
using UnityEngine.UI;

namespace TownBuilder
{
    /// <summary>
    /// Developer mode (v0.45.45): with a field or fruit tree selected, the DEV button opens this small bar instead of the big panel.
    /// Pick a crop (fields only) and a growth level, and the field shows it straight away. It moves the crop's real planting time,
    /// so timing, wind and the sickle are the game's own. Built in code, owned by <see cref="DevPanel"/>.
    /// </summary>
    public sealed class DevLevelBar : MonoBehaviour
    {
        private const float Width = 760f;
        private const float Pad = 16f;
        private const float RowHeight = 84f;
        private static readonly Color Idle = new Color(0.35f, 0.37f, 0.42f);
        private static readonly Color Active = new Color(0.55f, 0.2f, 0.6f);

        private readonly List<(Button button, CropDefinition crop)> _crops = new List<(Button, CropDefinition)>();
        private readonly List<Button> _levels = new List<Button>();
        private TownSceneController _scene;
        private GameContent _content;
        private TMP_FontAsset _font;
        private RectTransform _cropRow;
        private RectTransform _levelRow;
        private TMP_Text _title;
        private Func<string> _selected;
        private Action _allTools;
        private string _plotId;
        private CropDefinition _crop;

        public bool IsShown => gameObject.activeSelf;
        public IReadOnlyList<Button> LevelButtons => _levels;

        public static DevLevelBar Create(RectTransform parent, TMP_FontAsset font, TownSceneController scene, GameContent content,
            Func<string> selectedPlot, Action allTools)
        {
            var rect = NewRect("DevLevelBar", parent);
            var bar = rect.gameObject.AddComponent<DevLevelBar>();
            bar._scene = scene;
            bar._content = content;
            bar._font = font;
            bar._selected = selectedPlot;
            bar._allTools = allTools;
            bar.Build(rect);
            rect.gameObject.SetActive(false);
            return bar;
        }

        public void ShowFor(string plotId)
        {
            _plotId = plotId;
            gameObject.SetActive(true);
            transform.SetAsLastSibling();
            bool tree = _scene.Farming.IsTree(plotId, out var def);
            _crop = tree ? def.Fruit : CropOn(plotId) ?? (_crop != null && !_crop.GrowsOnTree ? _crop : _crops[0].crop);
            _cropRow.gameObject.SetActive(!tree);
            BuildLevels();
            Refresh();
        }

        public void Hide()
        {
            _plotId = null;
            gameObject.SetActive(false);
        }

        /// <summary>Puts the chosen crop on the field at this level (0 = just planted, the last one = ready to harvest).</summary>
        public void ShowLevel(int level)
        {
            if (_plotId == null || _crop == null) return;
            _scene.Farming.DevShowLevel(_plotId, _crop, level);
            Refresh();
        }

        public void PickCrop(CropDefinition crop)
        {
            _crop = crop;
            BuildLevels();
            ShowLevel(0);
        }

        private void Update()
        {
            string selected = _selected?.Invoke();
            if (selected == null) Hide();
            else if (selected != _plotId) ShowFor(selected); // another field was tapped
            else Refresh();
        }

        private CropDefinition CropOn(string plotId) =>
            _scene.Farming.Plots.TryGetCrop(plotId, out var state) && _content.TryGetCrop(state.CropId, out var crop) ? crop : null;

        private void Refresh()
        {
            int level = -1;
            var planted = CropOn(_plotId);
            if (planted != null && planted == _crop && _scene.Farming.Plots.TryGetCrop(_plotId, out var state))
                level = _crop.LevelAt(state.Progress(_scene.Farming.NowUnixMs));
            string name = _crop != null ? _crop.DisplayName : "";
            _title.text = level < 0 ? $"{name}: pick a level"
                : level == _crop.LevelCount - 1 ? $"{name}: level {level + 1} of {_crop.LevelCount}, ready"
                : $"{name}: level {level + 1} of {_crop.LevelCount}";
            for (int i = 0; i < _levels.Count; i++) _levels[i].image.color = i == level ? Active : Idle;
            foreach (var (button, crop) in _crops) button.image.color = crop == _crop ? Active : Idle;
        }

        // ------------------------------------------------------------------ Building the pieces

        private void Build(RectTransform rect)
        {
            // Left side, above the crop bar, the sickle and the panel with the time left: the selected field stays visible.
            rect.anchorMin = rect.anchorMax = rect.pivot = Vector2.zero;
            rect.anchoredPosition = new Vector2(30f, 474f);
            rect.sizeDelta = new Vector2(Width, 0f);
            var bg = gameObject.AddComponent<Image>(); // also keeps taps off the town behind it
            bg.sprite = CueSprites.Pill;
            bg.type = Image.Type.Sliced;
            var column = gameObject.AddComponent<VerticalLayoutGroup>();
            column.padding = new RectOffset((int)Pad * 2, (int)Pad * 2, (int)Pad, (int)Pad);
            column.spacing = 10f;
            column.childControlWidth = column.childControlHeight = true;
            column.childForceExpandHeight = false;
            gameObject.AddComponent<ContentSizeFitter>().verticalFit = ContentSizeFitter.FitMode.PreferredSize;

            var top = Row("Top", rect, 56f);
            _title = Label("Title", top, "", 30, TextAlignmentOptions.Left);
            _title.gameObject.AddComponent<LayoutElement>().flexibleWidth = 1f;
            MakeButton("AllTools", top, "All tools", 150f).onClick.AddListener(() => { Hide(); _allTools?.Invoke(); });
            MakeButton("CloseLevels", top, "X", 60f).onClick.AddListener(Hide);

            _cropRow = Row("Crops", rect, RowHeight);
            foreach (var crop in _content.Crops)
            {
                if (crop == null || crop.GrowsOnTree) continue;
                var picked = crop;
                var button = MakeButton("Crop_" + crop.Id, _cropRow, null, 0f);
                button.onClick.AddListener(() => PickCrop(picked));
                var icon = NewRect("Icon", (RectTransform)button.transform);
                icon.anchorMin = Vector2.zero;
                icon.anchorMax = Vector2.one;
                icon.offsetMin = new Vector2(6f, 6f);
                icon.offsetMax = new Vector2(-6f, -6f);
                var image = icon.gameObject.AddComponent<Image>();
                image.sprite = crop.Icon;
                image.preserveAspect = true;
                image.raycastTarget = false;
                _crops.Add((button, crop));
            }

            _levelRow = Row("Levels", rect, RowHeight);
        }

        /// <summary>One button per picture of the crop: 1, 2, 3 ... The last one is the ripe crop.</summary>
        private void BuildLevels()
        {
            int count = _crop != null ? _crop.LevelCount : 0;
            while (_levels.Count > count)
            {
                Destroy(_levels[_levels.Count - 1].gameObject);
                _levels.RemoveAt(_levels.Count - 1);
            }

            while (_levels.Count < count)
            {
                int level = _levels.Count;
                var button = MakeButton("Level_" + (level + 1), _levelRow, (level + 1).ToString(), 0f);
                button.onClick.AddListener(() => ShowLevel(level));
                _levels.Add(button);
            }
        }

        private static RectTransform Row(string name, RectTransform parent, float height)
        {
            var rect = NewRect(name, parent);
            var row = rect.gameObject.AddComponent<HorizontalLayoutGroup>();
            row.spacing = 10f;
            row.childControlWidth = row.childControlHeight = true;
            row.childForceExpandWidth = false;
            rect.gameObject.AddComponent<LayoutElement>().preferredHeight = height;
            return rect;
        }

        /// <summary>A flat button; width 0 = share the row equally.</summary>
        private Button MakeButton(string name, RectTransform parent, string label, float width)
        {
            var rect = NewRect(name, parent);
            var image = rect.gameObject.AddComponent<Image>();
            image.sprite = CueSprites.Card;
            image.type = Image.Type.Sliced;
            image.color = Idle;
            var button = rect.gameObject.AddComponent<Button>();
            button.targetGraphic = image;
            var size = rect.gameObject.AddComponent<LayoutElement>();
            size.preferredWidth = width;
            size.flexibleWidth = width > 0f ? 0f : 1f;
            if (label != null)
            {
                var text = Label("Text", rect, label, 32, TextAlignmentOptions.Center);
                text.rectTransform.anchorMin = Vector2.zero;
                text.rectTransform.anchorMax = Vector2.one;
                text.rectTransform.offsetMin = text.rectTransform.offsetMax = Vector2.zero;
            }

            return button;
        }

        private TMP_Text Label(string name, RectTransform parent, string value, int size, TextAlignmentOptions align)
        {
            var text = NewRect(name, parent).gameObject.AddComponent<TextMeshProUGUI>();
            if (_font != null) text.font = _font;
            text.fontSize = size;
            text.alignment = align;
            text.color = Color.white;
            text.raycastTarget = false;
            text.textWrappingMode = TextWrappingModes.NoWrap;
            text.text = value;
            return text;
        }

        private static RectTransform NewRect(string name, RectTransform parent)
        {
            var go = new GameObject(name, typeof(RectTransform)) { layer = parent.gameObject.layer };
            var rect = (RectTransform)go.transform;
            rect.SetParent(parent, false);
            return rect;
        }
    }
}
