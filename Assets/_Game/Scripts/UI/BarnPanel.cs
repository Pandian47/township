using System.Collections.Generic;
using System.Linq;
using UnityEngine;
using UnityEngine.UI;
using TMPro;

namespace TownBuilder
{
    /// <summary>
    /// Barn window (v0.42.0): a scrolling grid of every stored item (picture + amount, the most plentiful first), the capacity in the
    /// bottom bar with the Upgrade button, and a small sell card that opens when an item is tapped (Sell 1 / Sell all).
    /// Item cells are cloned from a hidden template and rebuilt whenever the inventory changes while open.
    /// v0.45.55: the same window is the Silo window (title "Silo", field crops only, silo space, no Upgrade button) when opened
    /// with <c>Open(silo: true)</c> (tapping the Silo); the Barn window then shows everything else.
    /// </summary>
    public sealed class BarnPanel : MonoBehaviour
    {
        [SerializeField] private GameObject panelRoot;
        [SerializeField] private TMP_Text titleText;
        [SerializeField] private TMP_Text capacityText;
        [SerializeField] private TMP_Text upgradeNote;
        [SerializeField] private ScrollRect scroll;
        [SerializeField] private Transform itemsParent;
        [SerializeField] private BarnItemView itemTemplate;
        [SerializeField] private TMP_Text emptyText;
        [SerializeField] private Button expandButton;
        [SerializeField] private Button closeButton;

        [Header("Sell card")]
        [SerializeField] private GameObject detailRoot;
        [SerializeField] private Button detailBackdrop;
        [SerializeField] private Button detailClose;
        [SerializeField] private Image detailIcon;
        [SerializeField] private TMP_Text detailName;
        [SerializeField] private TMP_Text detailInfo;
        [SerializeField] private Button detailSellOne;
        [SerializeField] private Button detailSellAll;
        [SerializeField] private TMP_Text detailSellAllLabel;

        private readonly List<BarnItemView> _items = new List<BarnItemView>();
        private StorageService _storage;
        private GameContent _content;
        private string _detailItemId;
        private bool _silo;

        /// <summary>Open as the Silo window (field crops).</summary>
        public bool IsSilo => _silo;
        public string Title => titleText != null ? titleText.text : "";

        public bool IsOpen => panelRoot.activeSelf;

        /// <summary>The window was closed (X button, back button, or code).</summary>
        public event System.Action Closed;

        /// <summary>The item whose sell card is open (null = none).</summary>
        public string DetailItemId => _detailItemId;

        public bool IsDetailOpen => _detailItemId != null;

        public void Initialize(StorageService storage, GameContent content)
        {
            _storage = storage;
            _content = content;
            itemTemplate.gameObject.SetActive(false);
            if (titleText == null) titleText = transform.Find("Root/Window/Title/Text")?.GetComponent<TMP_Text>();
            expandButton.onClick.AddListener(() => _storage.TryExpand());
            closeButton.onClick.AddListener(Close);
            detailBackdrop.onClick.AddListener(CloseDetail);
            detailClose.onClick.AddListener(CloseDetail);
            detailSellOne.onClick.AddListener(() => { if (_detailItemId != null) _storage.Sell(_detailItemId, 1); });
            detailSellAll.onClick.AddListener(() => { if (_detailItemId != null) _storage.SellAll(_detailItemId); });
            _storage.Inventory.Changed += OnInventoryChanged;
            detailRoot.SetActive(false);
            Close();
        }

        private void OnDestroy()
        {
            if (_storage != null) _storage.Inventory.Changed -= OnInventoryChanged;
        }

        public void Open(bool silo = false)
        {
            _silo = silo;
            if (titleText != null) titleText.text = silo ? "Silo" : "Barn";
            if (emptyText != null)
                emptyText.text = silo ? "Your silo is empty.\nHarvest crops to fill it." : "Your barn is empty.\nMake goods to fill it.";
            panelRoot.SetActive(true);
            _detailItemId = null;
            detailRoot.SetActive(false);
            Rebuild();
            if (scroll != null) scroll.verticalNormalizedPosition = 1f;
        }

        public void Close()
        {
            bool wasOpen = panelRoot.activeSelf;
            _detailItemId = null;
            detailRoot.SetActive(false);
            panelRoot.SetActive(false);
            if (wasOpen) Closed?.Invoke();
        }

        /// <summary>Opens the sell card of an item the barn holds.</summary>
        public void OpenDetail(string itemId)
        {
            if (_storage.Inventory.Count(itemId) <= 0) return;
            _detailItemId = itemId;
            detailRoot.SetActive(true);
            Rebuild();
        }

        public void CloseDetail()
        {
            _detailItemId = null;
            detailRoot.SetActive(false);
        }

        // Tests.
        public IReadOnlyList<BarnItemView> VisibleItems => _items.Where(i => i.gameObject.activeSelf).ToList();
        public string CapacityLabel => capacityText.text;
        public bool UpgradeInteractable => expandButton.interactable;
        public void ClickUpgrade() => expandButton.onClick.Invoke();
        public void ClickSellOne() => detailSellOne.onClick.Invoke();
        public void ClickSellAll() => detailSellAll.onClick.Invoke();
        public string DetailText => detailRoot.activeSelf ? detailName.text + " | " + detailInfo.text : "";

        private void OnInventoryChanged()
        {
            if (IsOpen) Rebuild();
        }

        private void Rebuild()
        {
            var inventory = _storage.Inventory;
            capacityText.text = _silo
                ? $"Capacity: {inventory.SiloTotal}/<color=#7AC52A>{inventory.SiloCapacity}</color>"
                : $"Capacity: {inventory.Total}/<color=#7AC52A>{inventory.Capacity}</color>";

            var entries = inventory.Items
                .Where(p => p.Value > 0 && inventory.InSilo(p.Key) == _silo)
                .OrderByDescending(p => p.Value)
                .ThenBy(p => _content.ItemName(p.Key))
                .ToList();

            while (_items.Count < entries.Count)
            {
                var view = Instantiate(itemTemplate, itemsParent);
                _items.Add(view);
            }

            for (int i = 0; i < _items.Count; i++)
            {
                bool used = i < entries.Count;
                _items[i].gameObject.SetActive(used);
                if (!used) continue;

                var (itemId, amount) = (entries[i].Key, entries[i].Value);
                _content.TryGetItem(itemId, out var item);
                _items[i].Show(itemId, item, amount, OpenDetail);
            }

            emptyText.gameObject.SetActive(entries.Count == 0);

            var upgrades = _storage.Upgrades;
            expandButton.gameObject.SetActive(!_silo);
            if (_silo)
                upgradeNote.text = "Field crops are kept here";
            else if (upgrades.IsMaxed)
            {
                upgradeNote.text = "Fully upgraded";
                expandButton.interactable = false;
            }
            else
            {
                upgradeNote.text = $"Upgrade: +{upgrades.CapacityPerLevel} space for {upgrades.NextCost:N0} coins";
                expandButton.interactable = _storage.CanAffordExpansion;
            }

            RefreshDetail();
        }

        private void RefreshDetail()
        {
            if (_detailItemId == null) return;
            int amount = _storage.Inventory.Count(_detailItemId);
            if (amount <= 0)
            {
                CloseDetail(); // sold the last one
                return;
            }

            _content.TryGetItem(_detailItemId, out var item);
            detailIcon.sprite = item != null ? item.Icon : null;
            detailIcon.enabled = detailIcon.sprite != null;
            detailIcon.preserveAspect = true;
            detailName.text = item != null ? item.DisplayName : _detailItemId;

            bool sellable = item != null && item.CanBeSold;
            detailInfo.text = sellable ? $"x{amount}  ·  {item.SellPrice} coins each" : $"x{amount}  ·  can't be sold";
            detailSellOne.interactable = sellable;
            detailSellAll.interactable = sellable;
            detailSellAllLabel.text = sellable ? $"Sell all\n+{(long)item.SellPrice * amount:N0}" : "Sell all";
        }
    }
}
