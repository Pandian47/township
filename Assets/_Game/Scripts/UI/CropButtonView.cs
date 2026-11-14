using System;
using TMPro;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.UI;

namespace TownBuilder
{
    /// <summary>
    /// One crop in the <see cref="CropBar"/> (v0.42.0): a big icon on the dark bar. Pressing or hovering it shows the info card
    /// above it (name, price, barn stock, grow time); a tap plants the crop. Locked crops are dimmed with a lock and their level;
    /// crops that cost more coins than the player has are dimmed too. Built in code by <see cref="Create"/>.
    /// </summary>
    public sealed class CropButtonView : MonoBehaviour, IPointerEnterHandler, IPointerExitHandler, IPointerDownHandler, IPointerUpHandler,
        IBeginDragHandler, IDragHandler, IEndDragHandler
    {
        public const float Size = 150f;
        private const float RaisedScale = 1.12f;

        private Button _button;
        private Image _icon;
        private Image _lock;
        private TMP_Text _levelLabel;
        private Action<CropButtonView> _show;
        private Action<CropButtonView> _hide;
        private CropBar _bar;

        public CropDefinition Crop { get; private set; }
        public bool IsUnlocked { get; private set; } = true;
        public bool CanAfford { get; private set; } = true;
        public bool Interactable => _button != null && _button.interactable;

        /// <summary>Taps the button (tests and the tutorial use it too).</summary>
        public void Click() => _button.onClick.Invoke();

        public static CropButtonView Create(Transform parent, CropBar bar, CropDefinition crop, TMP_FontAsset font, Sprite lockSprite,
            Action<CropDefinition> onClicked, Action<CropButtonView> onShow, Action<CropButtonView> onHide)
        {
            var go = new GameObject("Crop_" + crop.Id, typeof(RectTransform));
            go.layer = parent.gameObject.layer;
            var rect = (RectTransform)go.transform;
            rect.SetParent(parent, false);
            rect.sizeDelta = new Vector2(Size, Size);
            var layout = go.AddComponent<LayoutElement>();
            layout.preferredWidth = Size;
            layout.preferredHeight = Size;

            var hit = go.AddComponent<Image>(); // invisible, only there to catch the finger
            hit.color = new Color(0f, 0f, 0f, 0f);
            var view = go.AddComponent<CropButtonView>();
            view.Crop = crop;
            view._bar = bar;
            view._show = onShow;
            view._hide = onHide;
            view._button = go.AddComponent<Button>();
            view._button.targetGraphic = hit;
            view._button.transition = Selectable.Transition.None;
            view._button.onClick.AddListener(() => onClicked?.Invoke(crop));

            var iconGo = new GameObject("Icon", typeof(RectTransform));
            iconGo.layer = go.layer;
            var iconRect = (RectTransform)iconGo.transform;
            iconRect.SetParent(rect, false);
            iconRect.anchorMin = iconRect.anchorMax = new Vector2(0.5f, 0.5f);
            iconRect.sizeDelta = new Vector2(Size - 14f, Size - 14f);
            view._icon = iconGo.AddComponent<Image>();
            view._icon.sprite = crop.Icon;
            view._icon.preserveAspect = true;
            view._icon.raycastTarget = false;

            var lockGo = new GameObject("Lock", typeof(RectTransform));
            lockGo.layer = go.layer;
            var lockRect = (RectTransform)lockGo.transform;
            lockRect.SetParent(rect, false);
            lockRect.anchorMin = lockRect.anchorMax = new Vector2(0.5f, 0.5f);
            lockRect.sizeDelta = new Vector2(58f, 58f);
            lockRect.anchoredPosition = new Vector2(0f, 8f);
            view._lock = lockGo.AddComponent<Image>();
            view._lock.sprite = lockSprite;
            view._lock.preserveAspect = true;
            view._lock.raycastTarget = false;

            var labelGo = new GameObject("Level", typeof(RectTransform));
            labelGo.layer = go.layer;
            var labelRect = (RectTransform)labelGo.transform;
            labelRect.SetParent(rect, false);
            labelRect.anchorMin = new Vector2(0f, 0f);
            labelRect.anchorMax = new Vector2(1f, 0f);
            labelRect.pivot = new Vector2(0.5f, 0f);
            labelRect.sizeDelta = new Vector2(0f, 38f);
            labelRect.anchoredPosition = new Vector2(0f, 4f);
            view._levelLabel = labelGo.AddComponent<TextMeshProUGUI>();
            if (font != null) view._levelLabel.font = font;
            view._levelLabel.fontSize = 30;
            view._levelLabel.fontStyle = FontStyles.Bold;
            view._levelLabel.alignment = TextAlignmentOptions.Center;
            view._levelLabel.color = Color.white;
            view._levelLabel.raycastTarget = false;
            view._levelLabel.textWrappingMode = TextWrappingModes.NoWrap;

            view.Refresh(true, true);
            return view;
        }

        public void Refresh(bool unlocked, bool affordable)
        {
            IsUnlocked = unlocked;
            CanAfford = affordable;
            _button.interactable = unlocked && affordable;
            _icon.color = unlocked ? (affordable ? Color.white : new Color(1f, 1f, 1f, 0.45f)) : new Color(0.25f, 0.25f, 0.25f, 0.85f);
            _lock.enabled = !unlocked && _lock.sprite != null;
            _levelLabel.text = unlocked ? string.Empty : $"Lv {Crop.UnlockLevel}";
        }

        /// <summary>The icon is shown faint while its copy is being dragged away (the slot looks empty, like picking it up).</summary>
        public void SetDragging(bool dragging)
        {
            if (_icon == null) return;
            var c = _icon.color;
            _icon.color = new Color(c.r, c.g, c.b, dragging ? 0.2f : (!IsUnlocked ? 0.85f : (CanAfford ? 1f : 0.45f)));
        }

        public void OnBeginDrag(PointerEventData eventData) => _bar.BeginDrag(this, eventData);
        public void OnDrag(PointerEventData eventData) => _bar.Drag(eventData);
        public void OnEndDrag(PointerEventData eventData) => _bar.EndDrag(eventData);

        public void OnPointerEnter(PointerEventData eventData) => Raise(true);
        public void OnPointerDown(PointerEventData eventData) => Raise(true);
        public void OnPointerExit(PointerEventData eventData) => Raise(false);
        public void OnPointerUp(PointerEventData eventData) => Raise(false);

        private void Raise(bool shown)
        {
            transform.localScale = Vector3.one * (shown && !MotionPreferences.ReduceMotion ? RaisedScale : 1f);
            if (shown) _show?.Invoke(this);
            else _hide?.Invoke(this);
        }

        private void OnDisable() => transform.localScale = Vector3.one;
    }
}
