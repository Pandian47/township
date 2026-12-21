using System;
using TownBuilder.Domain;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.UI;

namespace TownBuilder
{
    /// <summary>
    /// v0.45.37: shown along the bottom while a ripe field or fruit tree is selected: a big sickle on a small dark bar. Drag it over the fields
    /// and everything ripe under the finger is harvested (the same gesture as planting with the <see cref="CropBar"/>). The drag can
    /// start anywhere on the bar. Built in code (no scene objects), owned by <see cref="FieldPanel"/>, which does the harvesting.
    /// </summary>
    public sealed class HarvestBar : MonoBehaviour, IBeginDragHandler, IDragHandler, IEndDragHandler
    {
        public const float Width = 520f;
        public const float Height = 190f;
        private const float IconSize = 180f;
        private const float GhostSize = 210f;
        private const float GhostLift = 120f;

        private RectTransform _bar;
        private Image _icon;
        private RectTransform _ghost;
        private Image _ghostImage;
        private Vector2 _lastFinger;

        /// <summary>
        /// Raised for each point along the finger's path while the sickle is dragged (outside the bar), at most
        /// <see cref="SowingStroke.DefaultSpacing"/> pixels apart, so a fast swipe does not jump over a field.
        /// </summary>
        public event Action<Vector2> Harvesting;

        /// <summary>Raised when the sickle is let go (or the drag is cancelled): the stroke is over.</summary>
        public event Action HarvestingEnded;

        /// <summary>Asked while dragging: is something ripe at this screen position? Tints the sickle.</summary>
        public Func<Vector2, bool> CanHarvestAt { get; set; }

        public bool IsDragging => _ghost != null;

        public static HarvestBar Create(RectTransform parent)
        {
            var rect = NewRect("HarvestBar", parent);
            var bar = rect.gameObject.AddComponent<HarvestBar>();
            bar.Build(rect);
            return bar;
        }

        public void SetShown(bool shown)
        {
            gameObject.SetActive(shown);
            if (!shown) FinishDrag();
        }

        // ------------------------------------------------------------------ Drag

        public void OnBeginDrag(PointerEventData e)
        {
            if (_ghost != null) return; // a second finger does not take the sickle
            var canvas = GetComponentInParent<Canvas>();
            _ghost = NewRect("DraggedSickle", canvas != null ? (RectTransform)canvas.rootCanvas.transform : _bar);
            _ghost.SetAsLastSibling();
            _ghost.sizeDelta = new Vector2(GhostSize, GhostSize);
            _ghostImage = _ghost.gameObject.AddComponent<Image>();
            _ghostImage.sprite = CueSprites.Sickle;
            _ghostImage.preserveAspect = true;
            _ghostImage.raycastTarget = false;
            _icon.color = new Color(1f, 1f, 1f, 0.2f); // picked up: its place on the bar looks empty
            _lastFinger = e.pressPosition;
            MoveTo(e.position);
        }

        public void OnDrag(PointerEventData e)
        {
            if (_ghost != null) MoveTo(e.position);
        }

        public void OnEndDrag(PointerEventData e)
        {
            if (_ghost == null) return;
            MoveTo(e.position);
            FinishDrag();
        }

        private void FinishDrag()
        {
            if (_ghost == null) return;
            Destroy(_ghost.gameObject);
            _ghost = null;
            _ghostImage = null;
            _icon.color = Color.white;
            HarvestingEnded?.Invoke();
        }

        /// <summary>Moves the sickle and walks the finger's path since the last position in small steps.</summary>
        private void MoveTo(Vector2 finger)
        {
            var uiCamera = UiCamera();
            // The sickle rides a little above the finger so the finger does not hide it.
            RectTransformUtility.ScreenPointToLocalPointInRectangle((RectTransform)_ghost.parent, finger + new Vector2(0f, GhostLift), uiCamera, out var local);
            _ghost.anchoredPosition = local;

            bool ripe = CanHarvestAt == null || CanHarvestAt(finger); // asked before harvesting: afterwards nothing is ripe there
            _ghostImage.color = new Color(1f, 1f, 1f, ripe ? 1f : 0.7f);

            var from = _lastFinger;
            _lastFinger = finger;
            int steps = SowingStroke.StepsBetween(from.x, from.y, finger.x, finger.y);
            for (int i = 1; i <= steps && _ghost != null; i++)
            {
                var point = Vector2.Lerp(from, finger, (float)i / steps);
                if (RectTransformUtility.RectangleContainsScreenPoint(_bar, point, uiCamera)) continue; // fields hidden behind the bar
                Harvesting?.Invoke(point);
            }
        }

        private Camera UiCamera()
        {
            var canvas = GetComponentInParent<Canvas>();
            return canvas != null && canvas.rootCanvas.renderMode != RenderMode.ScreenSpaceOverlay ? canvas.rootCanvas.worldCamera : null;
        }

        // ------------------------------------------------------------------ Building the pieces

        private void Build(RectTransform rect)
        {
            _bar = rect;
            rect.anchorMin = rect.anchorMax = rect.pivot = new Vector2(0.5f, 0f);
            rect.anchoredPosition = new Vector2(0f, CropBar.BottomMargin);
            rect.sizeDelta = new Vector2(Width, Height);
            var bg = gameObject.AddComponent<Image>(); // also catches the finger
            bg.sprite = CueSprites.Pill;
            bg.type = Image.Type.Sliced;
            bg.color = new Color(1f, 1f, 1f, 0.92f);

            var iconRect = NewRect("Sickle", rect);
            iconRect.anchorMin = iconRect.anchorMax = new Vector2(0.5f, 0.5f);
            iconRect.sizeDelta = new Vector2(IconSize, IconSize);
            _icon = iconRect.gameObject.AddComponent<Image>();
            _icon.sprite = CueSprites.Sickle;
            _icon.preserveAspect = true;
            _icon.raycastTarget = false;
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
