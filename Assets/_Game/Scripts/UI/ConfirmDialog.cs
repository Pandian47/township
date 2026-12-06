using System;
using UnityEngine;
using UnityEngine.UI;
using TMPro;

namespace TownBuilder
{
    /// <summary>Reusable yes/no dialog. The root blocks input to the world while open.</summary>
    public sealed class ConfirmDialog : MonoBehaviour
    {
        [SerializeField] private GameObject dialogRoot;
        [SerializeField] private TMP_Text messageText;
        [SerializeField] private Button confirmButton;
        [SerializeField] private TMP_Text confirmLabel;
        [SerializeField] private Button cancelButton;

        private Action _onConfirm;
        private Action _onCancel;
        private TMP_Text _cancelLabel;
        private string _defaultCancelText;

        public bool IsOpen => dialogRoot.activeSelf;
        public string Message => messageText.text;
        public Button ConfirmButton => confirmButton;
        public Button CancelButton => cancelButton;

        private void Awake()
        {
            _cancelLabel = cancelButton.GetComponentInChildren<TMP_Text>(true);
            _defaultCancelText = _cancelLabel != null ? _cancelLabel.text : null;
            confirmButton.onClick.AddListener(OnConfirm);
            cancelButton.onClick.AddListener(OnCancel);
            Hide();
        }

        public void Show(string message, string confirmText, Action onConfirm) =>
            ShowChoice(message, confirmText, onConfirm, null, null);

        /// <summary>
        /// Like <see cref="Show"/>, with a custom Cancel button (text and action). A null <paramref name="confirmText"/> hides
        /// the confirm button, leaving one button (used when the town's save can't be played).
        /// </summary>
        public void ShowChoice(string message, string confirmText, Action onConfirm, string cancelText, Action onCancel)
        {
            messageText.text = message;
            confirmButton.gameObject.SetActive(confirmText != null);
            if (confirmText != null) confirmLabel.text = confirmText;
            if (_cancelLabel != null) _cancelLabel.text = cancelText ?? _defaultCancelText;
            _onConfirm = onConfirm;
            _onCancel = onCancel;
            dialogRoot.SetActive(true);
        }

        public void Hide()
        {
            _onConfirm = null;
            _onCancel = null;
            dialogRoot.SetActive(false);
        }

        private void OnConfirm()
        {
            var action = _onConfirm;
            Hide();
            action?.Invoke();
        }

        private void OnCancel()
        {
            var action = _onCancel;
            Hide();
            action?.Invoke();
        }
    }
}
