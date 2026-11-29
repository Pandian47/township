using System;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

namespace TownBuilder
{
    /// <summary>One requirement card in the Expansion Conditions window (v0.44.4): icon, have/need, a tick when met, BUY when it can be bought.</summary>
    public sealed class ExpansionCardView : MonoBehaviour
    {
        [SerializeField] private Image icon;
        [SerializeField] private TMP_Text amountText;
        [SerializeField] private GameObject check;
        [SerializeField] private Button buyButton;
        [SerializeField] private TMP_Text buyLabel;

        private Action _onBuy;

        public string Key { get; private set; }
        public bool Satisfied { get; private set; }
        public bool CanBuy => buyButton.gameObject.activeSelf;
        public string AmountLabel => amountText.text;

        private void Awake() => buyButton.onClick.AddListener(() => _onBuy?.Invoke());

        public void Show(string key, Sprite picture, long have, long need, bool satisfied, string buyText, Action onBuy)
        {
            Key = key;
            Satisfied = satisfied;
            icon.sprite = picture;
            icon.enabled = picture != null;
            icon.preserveAspect = true;
            string haveText = have.ToString("N0");
            amountText.text = satisfied ? $"{haveText}/{need:N0}" : $"<color=#D8402E>{haveText}</color>/{need:N0}";
            check.SetActive(satisfied);
            _onBuy = onBuy;
            buyButton.gameObject.SetActive(!satisfied && onBuy != null);
            if (buyLabel != null && buyText != null) buyLabel.text = buyText;
        }

        /// <summary>Tests: presses BUY.</summary>
        public void ClickBuy() => _onBuy?.Invoke();
    }
}
