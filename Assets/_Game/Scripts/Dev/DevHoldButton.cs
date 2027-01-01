using System;
using UnityEngine;
using UnityEngine.EventSystems;

namespace TownBuilder
{
    /// <summary>
    /// v0.45.53: a button that acts only when held down for <see cref="HoldSeconds"/> (the DEV toolbox's New town), so one tap
    /// by mistake can't delete the town. A bar fills while it is held; letting go early empties it and calls <see cref="Tapped"/>.
    /// </summary>
    public sealed class DevHoldButton : MonoBehaviour, IPointerDownHandler, IPointerUpHandler, IPointerExitHandler
    {
        public const float HoldSeconds = 1.5f;

        [Tooltip("Grows from the left edge while the button is held.")]
        [SerializeField] private RectTransform fill;

        private bool _held;
        private bool _done;

        /// <summary>Held long enough.</summary>
        public event Action Held;

        /// <summary>Let go before it was held long enough.</summary>
        public event Action Tapped;

        /// <summary>0 = not held, 1 = held long enough.</summary>
        public float Progress { get; private set; }

        public void OnPointerDown(PointerEventData eventData) => Press();
        public void OnPointerUp(PointerEventData eventData) => Release();
        public void OnPointerExit(PointerEventData eventData) { if (_held) Cancel(); }

        public void Press()
        {
            _held = true;
            _done = false;
            SetProgress(0f);
        }

        public void Release()
        {
            if (!_held) return;
            bool early = !_done;
            Cancel();
            if (early) Tapped?.Invoke();
        }

        /// <summary>Moves the hold forward (Update uses real time; tests step it by hand).</summary>
        public void Step(float seconds)
        {
            if (!_held || _done) return;
            SetProgress(Progress + seconds / HoldSeconds);
            if (Progress < 1f) return;
            _done = true;
            Held?.Invoke();
        }

        private void Update() => Step(Time.unscaledDeltaTime);

        private void OnDisable() => Cancel();

        private void Cancel()
        {
            _held = false;
            SetProgress(0f);
        }

        private void SetProgress(float value)
        {
            Progress = Mathf.Clamp01(value);
            if (fill != null) fill.anchorMax = new Vector2(Progress, fill.anchorMax.y);
        }
    }
}
