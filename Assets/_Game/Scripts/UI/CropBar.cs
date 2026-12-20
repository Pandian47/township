using System;
using System.Collections.Generic;
using TownBuilder.Domain;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

namespace TownBuilder
{
    /// <summary>
    /// The crop picker for an empty field (v0.42.0): a dark rounded bar along the bottom with a row of big crop icons you can scroll
    /// (white chevrons at both ends), and a cream info card above the icon you press or hover: name, price (or "Free"), how many are
    /// in the barn and how long the crop takes to grow. v0.45.36: crops are planted only by dragging: pick an icon up and move it
    /// over the fields, and every empty field the finger passes over is planted (a tap just shows the card). Built in code (no
    /// scene objects), owned by <see cref="FieldPanel"/>. Pictures come from <see cref="CueSprites"/>.
    /// </summary>
    public sealed class CropBar : MonoBehaviour
    {
        public const float Width = 1500f;
        public const float Height = 190f;
        private const float Inset = 104f;
        private const float CardWidth = 470f;
        private const float CardHeight = 280f;
        private static readonly Color Ink = new Color(0.45f, 0.2f, 0.1f);

        private TMP_FontAsset _font;
        private Sprite _coin;
        private Sprite _barn;
        private Material _grayscale;

        private RectTransform _bar;
        private RectTransform _viewport;
        private RectTransform _content;
        private ScrollRect _scroll;
        private Image _leftChevron;
        private Image _rightChevron;

        private RectTransform _card;
        private RectTransform _tail;
        private TMP_Text _title;
        private TMP_Text _priceLabel;
        private Image _priceCoin;
        private TMP_Text _priceValue;
        private TMP_Text _stock;
        private TMP_Text _time;

        private readonly List<CropButtonView> _buttons = new List<CropButtonView>();
        private FarmingController _farming;
        private Wallet _wallet;
        private Inventory _inventory;
        private CropButtonView _cardFor;

        // Drag to sow: a copy of the icon follows the finger, and each field the finger passes over is planted.
        private const float GhostSize = 210f;
        private const float GhostLift = 120f;
        private RectTransform _ghost;
        private Image _ghostImage;
        private CropButtonView _dragView;
        private bool _scrollDrag;
        private Vector2 _lastFinger;

        /// <summary>
        /// Raised for each point along the finger's path while a crop is dragged (outside the bar): the crop and a screen position.
        /// The owner plants the empty field there. Points are at most <see cref="SowingStroke.DefaultSpacing"/> pixels apart, so a
        /// fast swipe does not jump over a field.
        /// </summary>
        public event Action<CropDefinition, Vector2> Sowing;

        /// <summary>Raised when a dragged crop is let go (or the drag is cancelled): the stroke is over.</summary>
        public event Action<CropDefinition> SowingEnded;

        /// <summary>Asked while dragging: can the crop be dropped at this screen position (an empty field under it)? Tints the copy.</summary>
        public Func<Vector2, bool> CanDropAt { get; set; }

        public bool IsDraggingCrop => _ghost != null;
        public CropDefinition DraggedCrop => _dragView != null ? _dragView.Crop : null;
        public bool CanScroll => _content != null && _content.rect.width > _viewport.rect.width + 1f;

        public IReadOnlyList<CropButtonView> Buttons => _buttons;
        public bool CardVisible => _card != null && _card.gameObject.activeSelf;
        public string CardTitle => _title != null ? _title.text : string.Empty;
        public string CardPrice => _priceValue != null && _priceValue.gameObject.activeSelf ? _priceValue.text : _priceLabel.text;
        public string CardStock => _stock != null ? _stock.text : string.Empty;
        public string CardTime => _time != null ? _time.text : string.Empty;
        public float ContentWidth => _content != null ? _content.rect.width : 0f;
        public float ViewportWidth => _viewport != null ? _viewport.rect.width : 0f;

        /// <summary>Distance from the bottom of the safe area to the bar (v0.45.36: along the bottom edge of the screen).</summary>
        public const float BottomMargin = 14f;

        public static CropBar Create(RectTransform parent, TMP_FontAsset font, Sprite coinIcon, Sprite barnIcon, Material grayscale)
        {
            var go = new GameObject("CropBar", typeof(RectTransform));
            go.layer = parent.gameObject.layer;
            var bar = go.AddComponent<CropBar>();
            bar._font = font != null ? font : TMP_Settings.defaultFontAsset;
            bar._coin = coinIcon;
            bar._barn = barnIcon;
            bar._grayscale = grayscale;
            bar.Build((RectTransform)go.transform, parent);
            return bar;
        }

        public void Bind(IEnumerable<CropDefinition> crops, FarmingController farming, Wallet wallet, Inventory inventory)
        {
            _farming = farming;
            _wallet = wallet;
            _inventory = inventory;
            foreach (var crop in crops)
                _buttons.Add(CropButtonView.Create(_content, this, crop, _grayscale, ShowCard, button => HideCard(button)));
            Refresh();
            SetShown(false);
        }

        public void SetShown(bool shown)
        {
            gameObject.SetActive(shown);
            if (!shown)
            {
                HideCard(null);
                CancelDrag();
            }
        }

        private void CancelDrag()
        {
            var crop = _ghost != null && _dragView != null ? _dragView.Crop : null;
            if (_ghost != null) Destroy(_ghost.gameObject);
            _ghost = null;
            _ghostImage = null;
            if (_dragView != null) _dragView.SetDragging(false);
            _dragView = null;
            _scrollDrag = false;
            if (crop != null) SowingEnded?.Invoke(crop);
        }

        /// <summary>
        /// Updates which crops are locked or unaffordable (and the stock on an open card). v0.45.36: locked crops of the next level
        /// are shown in grey (no lock); crops of later levels are hidden.
        /// </summary>
        public void Refresh()
        {
            if (_farming == null) return;
            var locked = new List<int>();
            foreach (var b in _buttons)
                if (!_farming.IsUnlocked(b.Crop)) locked.Add(b.Crop.UnlockLevel);
            int? next = UnlockPreview.NextLevel(locked);
            foreach (var b in _buttons)
            {
                bool unlocked = _farming.IsUnlocked(b.Crop);
                b.Refresh(unlocked, _wallet.CanAffordCoins(b.Crop.SeedCoinCost));
                b.gameObject.SetActive(UnlockPreview.IsShown(unlocked, b.Crop.UnlockLevel, next));
            }

            if (_cardFor != null && CardVisible) _stock.text = _inventory != null ? _inventory.Count(_cardFor.Crop.Id).ToString() : "0";
        }

        // ------------------------------------------------------------------ Drag and drop

        /// <summary>
        /// A drag that starts on an icon either scrolls the row (mostly sideways, when the row is wider than the bar) or picks the
        /// crop up (any other direction): a copy of the icon follows the finger until it is let go, sowing the fields on its way.
        /// A locked or unaffordable crop can't be picked up.
        /// </summary>
        public void BeginDrag(CropButtonView view, UnityEngine.EventSystems.PointerEventData e)
        {
            var moved = e.position - e.pressPosition;
            _scrollDrag = CanScroll && Mathf.Abs(moved.x) > Mathf.Abs(moved.y) * 1.3f;
            if (_scrollDrag)
            {
                _scroll.OnBeginDrag(e);
                return;
            }

            if (!view.Interactable) return;
            _dragView = view;
            HideCard(null);
            view.SetDragging(true);

            var canvas = GetComponentInParent<Canvas>();
            var ghostParent = canvas != null ? (RectTransform)canvas.rootCanvas.transform : _bar;
            var go = new GameObject("DraggedCrop", typeof(RectTransform));
            go.layer = gameObject.layer;
            _ghost = (RectTransform)go.transform;
            _ghost.SetParent(ghostParent, false);
            _ghost.SetAsLastSibling();
            _ghost.sizeDelta = new Vector2(GhostSize, GhostSize);
            _ghostImage = go.AddComponent<Image>();
            _ghostImage.sprite = view.Crop.Icon;
            _ghostImage.preserveAspect = true;
            _ghostImage.raycastTarget = false;
            MoveGhost(e.position);
            _lastFinger = e.pressPosition;
            SowAlong(e.position);
        }

        public void Drag(UnityEngine.EventSystems.PointerEventData e)
        {
            if (_scrollDrag) { _scroll.OnDrag(e); return; }
            if (_ghost == null) return;
            MoveGhost(e.position);
            SowAlong(e.position);
            if (_ghostImage == null) return; // the stroke ended while sowing
            bool ok = CanDropAt == null || CanDropAt(e.position);
            _ghostImage.color = new Color(1f, 1f, 1f, ok ? 1f : 0.55f);
        }

        /// <summary>Walks the finger's path since the last position in small steps and asks the owner to plant at each point.</summary>
        private void SowAlong(Vector2 finger)
        {
            var crop = _dragView != null ? _dragView.Crop : null;
            if (crop == null) return;
            var from = _lastFinger;
            _lastFinger = finger;
            int steps = SowingStroke.StepsBetween(from.x, from.y, finger.x, finger.y);
            for (int i = 1; i <= steps && _ghost != null; i++)
            {
                var point = Vector2.Lerp(from, finger, (float)i / steps);
                if (IsOverBar(point)) continue; // fields hidden behind the bar are not planted
                Sowing?.Invoke(crop, point);
            }
        }

        private bool IsOverBar(Vector2 screen)
        {
            var canvas = GetComponentInParent<Canvas>();
            var uiCamera = canvas != null && canvas.rootCanvas.renderMode != RenderMode.ScreenSpaceOverlay ? canvas.rootCanvas.worldCamera : null;
            return RectTransformUtility.RectangleContainsScreenPoint(_bar, screen, uiCamera) ||
                   (CardVisible && RectTransformUtility.RectangleContainsScreenPoint(_card, screen, uiCamera));
        }

        public void EndDrag(UnityEngine.EventSystems.PointerEventData e)
        {
            if (_scrollDrag)
            {
                _scroll.OnEndDrag(e);
                _scrollDrag = false;
                return;
            }

            if (_ghost == null) return;
            SowAlong(e.position);
            CancelDrag(); // also raises SowingEnded
        }

        private void MoveGhost(Vector2 screenPosition)
        {
            var canvas = GetComponentInParent<Canvas>();
            var uiCamera = canvas != null && canvas.rootCanvas.renderMode != RenderMode.ScreenSpaceOverlay ? canvas.rootCanvas.worldCamera : null;
            var parent = (RectTransform)_ghost.parent;
            // The copy rides a little above the finger so the finger does not hide it.
            RectTransformUtility.ScreenPointToLocalPointInRectangle(parent, screenPosition + new Vector2(0f, GhostLift), uiCamera, out var local);
            _ghost.anchoredPosition = local;
        }

        // ------------------------------------------------------------------ Info card

        public void ShowCard(CropButtonView button)
        {
            if (button == null) return;
            _cardFor = button;
            var crop = button.Crop;
            _title.text = crop.DisplayName;

            // Price row: "Price [coin] 3", "Price Free" or "Unlocks at level 4".
            if (!button.IsUnlocked)
            {
                _priceLabel.text = $"Unlocks at level {crop.UnlockLevel}";
                _priceCoin.gameObject.SetActive(false);
                _priceValue.gameObject.SetActive(false);
            }
            else if (crop.SeedCoinCost <= 0)
            {
                _priceLabel.text = "Price";
                _priceCoin.gameObject.SetActive(false);
                _priceValue.gameObject.SetActive(true);
                _priceValue.text = "Free";
            }
            else
            {
                _priceLabel.text = "Price";
                _priceCoin.gameObject.SetActive(_coin != null);
                _priceValue.gameObject.SetActive(true);
                _priceValue.text = crop.SeedCoinCost.ToString();
            }

            LayoutRow(_priceLabel, _priceCoin, _priceValue);
            _stock.text = _inventory != null ? _inventory.Count(crop.Id).ToString() : "0";
            _time.text = FieldPanel.FormatShort(crop.GrowDurationMs);

            float x = _bar.InverseTransformPoint(button.transform.position).x;
            float limit = Width * 0.5f - CardWidth * 0.5f;
            float cardX = Mathf.Clamp(x, -limit, limit);
            _card.anchoredPosition = new Vector2(cardX, 6f);
            _tail.anchoredPosition = new Vector2(x - cardX, 2f);
            _card.gameObject.SetActive(true);
            _card.SetAsLastSibling();
        }

        public void HideCard(CropButtonView button)
        {
            if (button != null && button != _cardFor) return; // another icon took the card already
            _cardFor = null;
            if (_card != null) _card.gameObject.SetActive(false);
        }

        // Centres [label][coin][value] on one line at the label's height.
        private void LayoutRow(TMP_Text label, Image coin, TMP_Text value)
        {
            const float gap = 12f;
            const float coinSize = 54f;
            float labelWidth = label.preferredWidth;
            float coinWidth = coin.gameObject.activeSelf ? coinSize + gap : 0f;
            float valueWidth = value.gameObject.activeSelf ? value.preferredWidth + gap : 0f;
            float total = labelWidth + coinWidth + valueWidth;
            float x = -total * 0.5f;
            float y = 14f;
            Place((RectTransform)label.transform, x + labelWidth * 0.5f, y, labelWidth + 4f, 60f);
            x += labelWidth + gap;
            if (coin.gameObject.activeSelf)
            {
                Place((RectTransform)coin.transform, x + coinSize * 0.5f - gap * 0.5f, y, coinSize, coinSize);
                x += coinSize + gap;
            }

            if (value.gameObject.activeSelf)
            {
                float w = value.preferredWidth;
                Place((RectTransform)value.transform, x - gap * 0.5f + w * 0.5f, y, w + 4f, 60f);
            }
        }

        private static void Place(RectTransform rect, float x, float y, float w, float h)
        {
            rect.anchoredPosition = new Vector2(x, y);
            rect.sizeDelta = new Vector2(w, h);
        }

        // ------------------------------------------------------------------ Scrolling

        private void Scroll(int direction)
        {
            float range = _content.rect.width - _viewport.rect.width;
            if (range <= 1f) return;
            float step = _viewport.rect.width * 0.8f / range;
            _scroll.horizontalNormalizedPosition = Mathf.Clamp01(_scroll.horizontalNormalizedPosition + direction * step);
        }

        private void Update()
        {
            bool scrolls = _content.rect.width > _viewport.rect.width + 1f;
            // A short row sits in the middle of the bar; a long one is scrolled.
            if (!scrolls) _content.anchoredPosition = new Vector2((_viewport.rect.width - _content.rect.width) * 0.5f, 0f);
            float p = _scroll.horizontalNormalizedPosition;
            SetAlpha(_leftChevron, scrolls && p > 0.01f ? 1f : 0.25f);
            SetAlpha(_rightChevron, scrolls && p < 0.99f ? 1f : 0.25f);
        }

        private static void SetAlpha(Image image, float alpha) => image.color = new Color(1f, 1f, 1f, alpha);

        // ------------------------------------------------------------------ Building the pieces

        private void Build(RectTransform rect, RectTransform parent)
        {
            rect.SetParent(parent, false);
            rect.anchorMin = rect.anchorMax = new Vector2(0.5f, 0f);
            rect.pivot = new Vector2(0.5f, 0f);
            rect.anchoredPosition = new Vector2(0f, BottomMargin);
            rect.sizeDelta = new Vector2(Width, Height);
            _bar = rect;

            var bg = gameObject.AddComponent<Image>();
            bg.sprite = CueSprites.Pill;
            bg.type = Image.Type.Sliced;
            bg.color = new Color(1f, 1f, 1f, 0.92f);

            // The scrolling row of icons between the two chevrons.
            _viewport = NewRect("Viewport", rect);
            _viewport.anchorMin = Vector2.zero;
            _viewport.anchorMax = Vector2.one;
            _viewport.offsetMin = new Vector2(Inset, 8f);
            _viewport.offsetMax = new Vector2(-Inset, -8f);
            _viewport.gameObject.AddComponent<RectMask2D>();

            _content = NewRect("Content", _viewport);
            _content.anchorMin = new Vector2(0f, 0f);
            _content.anchorMax = new Vector2(0f, 1f);
            _content.pivot = new Vector2(0f, 0.5f);
            _content.anchoredPosition = Vector2.zero;
            var row = _content.gameObject.AddComponent<HorizontalLayoutGroup>();
            row.spacing = 16f;
            row.padding = new RectOffset(8, 8, 0, 0);
            row.childAlignment = TextAnchor.MiddleLeft;
            row.childControlWidth = true;
            row.childControlHeight = true;
            row.childForceExpandWidth = false;
            row.childForceExpandHeight = false;
            _content.gameObject.AddComponent<ContentSizeFitter>().horizontalFit = ContentSizeFitter.FitMode.PreferredSize;

            _scroll = gameObject.AddComponent<ScrollRect>();
            _scroll.viewport = _viewport;
            _scroll.content = _content;
            _scroll.horizontal = true;
            _scroll.vertical = false;
            _scroll.movementType = ScrollRect.MovementType.Clamped;
            _scroll.scrollSensitivity = 0f;

            _leftChevron = MakeChevron("Left", rect, true);
            _rightChevron = MakeChevron("Right", rect, false);
            BuildCard(rect);
            _card.gameObject.SetActive(false);
        }

        private Image MakeChevron(string side, RectTransform bar, bool left)
        {
            var rect = NewRect("Chevron" + side, bar);
            rect.anchorMin = new Vector2(left ? 0f : 1f, 0f);
            rect.anchorMax = new Vector2(left ? 0f : 1f, 1f);
            rect.pivot = new Vector2(left ? 0f : 1f, 0.5f);
            rect.sizeDelta = new Vector2(Inset, 0f);
            rect.anchoredPosition = Vector2.zero;
            var hit = rect.gameObject.AddComponent<Image>();
            hit.color = new Color(0f, 0f, 0f, 0f);
            var button = rect.gameObject.AddComponent<Button>();
            button.targetGraphic = hit;
            button.transition = Selectable.Transition.None;
            int direction = left ? -1 : 1;
            button.onClick.AddListener(() => Scroll(direction));

            var iconRect = NewRect("Icon", rect);
            iconRect.anchorMin = iconRect.anchorMax = new Vector2(0.5f, 0.5f);
            iconRect.sizeDelta = new Vector2(46f, 80f);
            iconRect.localScale = new Vector3(left ? 1f : -1f, 1f, 1f);
            var icon = iconRect.gameObject.AddComponent<Image>();
            icon.sprite = CueSprites.Chevron;
            icon.preserveAspect = true;
            icon.raycastTarget = false;
            return icon;
        }

        private void BuildCard(RectTransform bar)
        {
            _card = NewRect("Card", bar);
            _card.anchorMin = _card.anchorMax = new Vector2(0.5f, 1f);
            _card.pivot = new Vector2(0.5f, 0f);
            _card.sizeDelta = new Vector2(CardWidth, CardHeight);
            var bg = _card.gameObject.AddComponent<Image>();
            bg.sprite = CueSprites.Card;
            bg.type = Image.Type.Sliced;
            bg.raycastTarget = false;

            _tail = NewRect("Tail", _card);
            _tail.anchorMin = _tail.anchorMax = new Vector2(0.5f, 0f);
            _tail.pivot = new Vector2(0.5f, 1f);
            _tail.sizeDelta = new Vector2(48f, 28f);
            var tail = _tail.gameObject.AddComponent<Image>();
            tail.sprite = CueSprites.CardTail;
            tail.raycastTarget = false;

            _title = MakeText("Title", _card, 46, TextAlignmentOptions.Center);
            Place((RectTransform)_title.transform, 0f, 98f, CardWidth - 40f, 60f);

            var line = NewRect("Divider", _card);
            line.anchorMin = line.anchorMax = new Vector2(0.5f, 0.5f);
            Place(line, 0f, 56f, CardWidth - 80f, 3f);
            var lineImage = line.gameObject.AddComponent<Image>();
            lineImage.color = new Color(0.86f, 0.75f, 0.58f, 0.85f);
            lineImage.raycastTarget = false;

            _priceLabel = MakeText("PriceLabel", _card, 40, TextAlignmentOptions.Center);
            var coinRect = NewRect("Coin", _card);
            coinRect.anchorMin = coinRect.anchorMax = new Vector2(0.5f, 0.5f);
            _priceCoin = coinRect.gameObject.AddComponent<Image>();
            _priceCoin.sprite = _coin;
            _priceCoin.preserveAspect = true;
            _priceCoin.raycastTarget = false;
            _priceValue = MakeText("PriceValue", _card, 42, TextAlignmentOptions.Center);

            _stock = MakeStat("Stock", _card, -100f, _barn, null);
            _time = MakeStat("Time", _card, 100f, null, CueSprites.Clock);
        }

        private TMP_Text MakeStat(string name, RectTransform card, float x, Sprite spriteA, Sprite spriteB)
        {
            var pill = NewRect(name + "Pill", card);
            pill.anchorMin = pill.anchorMax = new Vector2(0.5f, 0.5f);
            Place(pill, x, -60f, 184f, 64f);
            var bg = pill.gameObject.AddComponent<Image>();
            bg.sprite = CueSprites.StatPill;
            bg.type = Image.Type.Sliced;
            bg.raycastTarget = false;

            var iconRect = NewRect("Icon", pill);
            iconRect.anchorMin = iconRect.anchorMax = new Vector2(0.5f, 0.5f);
            Place(iconRect, -56f, 0f, 50f, 50f);
            var icon = iconRect.gameObject.AddComponent<Image>();
            icon.sprite = spriteA != null ? spriteA : spriteB;
            icon.preserveAspect = true;
            icon.raycastTarget = false;

            var text = MakeText("Text", pill, 38, TextAlignmentOptions.Center);
            Place((RectTransform)text.transform, 22f, 0f, 108f, 60f);
            return text;
        }

        private TMP_Text MakeText(string name, RectTransform parent, int size, TextAlignmentOptions align)
        {
            var rect = NewRect(name, parent);
            rect.anchorMin = rect.anchorMax = new Vector2(0.5f, 0.5f);
            var text = rect.gameObject.AddComponent<TextMeshProUGUI>();
            if (_font != null) text.font = _font;
            text.fontSize = size;
            text.fontStyle = FontStyles.Bold;
            text.characterSpacing = -4f;
            text.alignment = align;
            text.color = Ink;
            text.raycastTarget = false;
            text.textWrappingMode = TextWrappingModes.NoWrap;
            text.overflowMode = TextOverflowModes.Overflow;
            text.richText = false;
            return text;
        }

        private static RectTransform NewRect(string name, RectTransform parent)
        {
            var go = new GameObject(name, typeof(RectTransform));
            go.layer = parent.gameObject.layer;
            var rect = (RectTransform)go.transform;
            rect.SetParent(parent, false);
            return rect;
        }
    }
}
