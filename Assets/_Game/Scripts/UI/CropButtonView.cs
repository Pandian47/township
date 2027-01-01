using System;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.UI;

namespace TownBuilder
{
    /// <summary>
    /// One crop in the <see cref="CropBar"/> (v0.42.0): a big icon on the dark bar. Pressing or hovering it shows the info card
    /// above it (name, price, barn stock, grow time). v0.45.36: a tap no longer plants: the crop is dragged out over the fields
    /// (see <see cref="CropBar"/>). A locked crop (only the next level's are shown) is drawn in grey, without a lock; crops that cost
    /// more coins than the player has are dimmed. Neither can be picked up. Built in code by <see cref="Create"/>.
    /// </summary>
    public sealed class CropButtonView : MonoBehaviour, IPointerEnterHandler, IPointerExitHandler, IPointerDownHandler, IPointerUpHandler,
        IBeginDragHandler, IDragHandler, IEndDragHandler
    {
        public const float Size = 150f;
        private const float RaisedScale = 1.12f;

        private bool _interactable = true;
        private Image _icon;
        private Material _grayscale;
        private Action<CropButtonView> _show;
        private Action<CropButtonView> _hide;
        private CropBar _bar;

        public CropDefinition Crop { get; private set; }
        public bool IsUnlocked { get; private set; } = true;
        public bool CanAfford { get; private set; } = true;
        /// <summary>Can be picked up and planted (unlocked and affordable).</summary>
        public bool Interactable => _interactable;

        /// <summary>True while the icon is drawn in grey (a locked crop of the next level).</summary>
        public bool IsGrey => _icon != null && _icon.material == _grayscale && _grayscale != null;

        public static CropButtonView Create(Transform parent, CropBar bar, CropDefinition crop, Material grayscale,
            Action<CropButtonView> onShow, Action<CropButtonView> onHide)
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
            view._grayscale = grayscale;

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

            view.Refresh(true, true);
            return view;
        }

        public void Refresh(bool unlocked, bool affordable)
        {
            IsUnlocked = unlocked;
            CanAfford = affordable;
            _interactable = unlocked && affordable;
            // Locked: the picture in shades of grey (a dark tint where the grey material is missing). Unaffordable: faded.
            _icon.material = unlocked ? null : _grayscale;
            _icon.color = unlocked ? (affordable ? Color.white : new Color(1f, 1f, 1f, 0.45f))
                : (_grayscale != null ? Color.white : new Color(0.25f, 0.25f, 0.25f, 0.85f));
        }

        /// <summary>The icon is shown faint while its copy is being dragged away (the slot looks empty, like picking it up).</summary>
        public void SetDragging(bool dragging)
        {
            if (_icon == null) return;
            var c = _icon.color;
            _icon.color = new Color(c.r, c.g, c.b, dragging ? 0.2f : (!IsUnlocked ? c.a : (CanAfford ? 1f : 0.45f)));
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
