using System;
using UnityEngine;
using UnityEngine.UI;
using TMPro;

namespace TownBuilder
{
    /// <summary>One stored item in the Barn window: its picture and how many there are. Tapping it opens the sell card.</summary>
    public sealed class BarnItemView : MonoBehaviour
    {
        [SerializeField] private Image icon;
        [SerializeField] private TMP_Text amountText;
        [SerializeField] private Button button;

        private string _itemId;
        private Action<string> _onTap;

        public string ItemId => _itemId;
        public int Amount { get; private set; }
        public string AmountLabel => amountText.text;
        public Sprite Icon => icon.sprite;

        private void Awake() => button.onClick.AddListener(() => _onTap?.Invoke(_itemId));

        public void Show(string itemId, ItemDefinition item, int amount, Action<string> onTap)
        {
            _itemId = itemId;
            _onTap = onTap;
            Amount = amount;
            icon.sprite = item != null ? item.Icon : null;
            icon.enabled = icon.sprite != null;
            icon.preserveAspect = true;
            amountText.text = amount.ToString("N0");
        }

        /// <summary>Tests: presses the item like a finger would.</summary>
        public void Tap() => button.onClick.Invoke();
    }
}
