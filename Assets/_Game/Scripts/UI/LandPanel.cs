using System.Collections.Generic;
using TMPro;
using TownBuilder.Domain;
using UnityEngine;
using UnityEngine.UI;

namespace TownBuilder
{
    /// <summary>
    /// The Expansion Conditions window (v0.44.4), opened by tapping land for sale: one card per requirement the plot has (coins,
    /// axe, shovel, saw, population; a zero requirement has no card), each with have/need, a tick when met or the amount in red,
    /// and BUY for missing tools (gems, confirmed first). EXPAND buys the plot in one step (all checked again) and starts the
    /// clearing. The window's width follows the number of cards; the cards stay centred. Population can't be bought.
    /// </summary>
    public sealed class LandPanel : MonoBehaviour
    {
        [SerializeField] private GameObject panelRoot;
        [SerializeField] private RectTransform frame;
        [SerializeField] private TMP_Text titleText;
        [SerializeField] private TMP_Text infoText;
        [SerializeField] private RectTransform cardsRow;
        [SerializeField] private ExpansionCardView cardTemplate;
        [SerializeField] private Button expandButton;
        [SerializeField] private TMP_Text expandLabel;
        [SerializeField] private Button closeButton;
        [SerializeField] private Sprite coinIcon;
        [SerializeField] private Sprite populationIcon;
        [Header("Layout")]
        [SerializeField] private float cardWidth = 210f;
        [SerializeField] private float cardSpacing = 24f;
        [SerializeField] private float sidePadding = 70f;
        [SerializeField] private float minWidth = 760f;

        private readonly List<ExpansionCardView> _cards = new List<ExpansionCardView>();
        private LandController _land;
        private ConfirmDialog _confirm;
        private PlotCoord _plot;
        private bool _open;
        private float _nextRefresh;

        public bool IsOpen => _open;
        public PlotCoord Plot => _plot;

        // Tests.
        public IReadOnlyList<ExpansionCardView> Cards => _cards.FindAll(c => c.gameObject.activeSelf);
        public float FrameWidth => frame.sizeDelta.x;
        public bool ExpandInteractable => expandButton.interactable;
        public string Info => infoText.text;
        public void ClickExpand() => expandButton.onClick.Invoke();

        public void Initialize(LandController land, ConfirmDialog confirm = null)
        {
            _land = land;
            _confirm = confirm;
            cardTemplate.gameObject.SetActive(false);
            expandButton.onClick.AddListener(() =>
            {
                if (_land.TryBuy(_plot)) Hide();
                else Refresh();
            });
            closeButton.onClick.AddListener(Hide);
            _land.Modified += () => { if (_open) Refresh(); };
            Hide();
        }

        public void ShowFor(PlotCoord plot)
        {
            _plot = plot;
            _open = true;
            panelRoot.SetActive(true);
            Refresh();
        }

        public void Hide()
        {
            _open = false;
            panelRoot.SetActive(false);
        }

        private void Update()
        {
            // Coins and the barn change while the window is open (rewards, sales): keep it current without per-frame work.
            if (!_open || Time.unscaledTime < _nextRefresh) return;
            _nextRefresh = Time.unscaledTime + 0.5f;
            Refresh();
        }

        public void Refresh()
        {
            if (_land == null) return;
            var r = _land.RequirementFor(_plot);
            titleText.text = "EXPANSION CONDITIONS";

            var lines = new List<(string key, Sprite icon, long have, long need, bool ok, string buy, System.Action onBuy)>();
            lines.Add(("coins", coinIcon, CoinsHave(), r.Coins, _land.HasCoins(r.Coins), null, null));
            foreach (var (id, amount) in r.Tools())
            {
                if (amount <= 0) continue;
                var tool = _land.Tool(id);
                int have = _land.Have(id);
                long gems = _land.GemCostForMissing(_plot, id);
                string toolId = id;
                lines.Add((id, tool != null ? tool.Icon : null, have, amount, have >= amount, gems > 0 ? $"BUY  {gems}" : "BUY",
                    gems > 0 ? () => AskToBuy(toolId) : (System.Action)null));
            }

            bool peopleOk = _land.HasPopulation(_plot);
            if (r.Population > 0) lines.Add(("population", populationIcon, _land.Population, r.Population, peopleOk, null, null));

            while (_cards.Count < lines.Count) _cards.Add(Instantiate(cardTemplate, cardsRow));
            for (int i = 0; i < _cards.Count; i++)
            {
                bool used = i < lines.Count;
                _cards[i].gameObject.SetActive(used);
                if (!used) continue;
                var l = lines[i];
                _cards[i].Show(l.key, l.icon, l.have, l.need, l.ok, l.buy, l.onBuy);
            }

            // The window grows with the number of cards (centred).
            int n = lines.Count;
            float width = Mathf.Max(minWidth, 2f * sidePadding + n * cardWidth + (n - 1) * cardSpacing);
            frame.sizeDelta = new Vector2(width, frame.sizeDelta.y);

            bool levelOk = _land.IsLevelReached(_plot);
            bool all = levelOk && peopleOk && _land.CanAfford(_plot);
            expandButton.interactable = all;
            expandLabel.text = levelOk ? "EXPAND" : $"LEVEL {_land.Table.UnlockLevel}";
            var cells = _land.Land.PlotCells(_plot);
            infoText.text = !levelOk ? $"Land opens at level {_land.Table.UnlockLevel}."
                : !peopleOk ? "Not enough people yet: build more houses to grow your town."
                : $"{cells.X} × {cells.Y} tiles of new land, cleared by workers after you expand.";
            infoText.color = !levelOk || !peopleOk ? new Color(0.78f, 0.24f, 0.16f) : new Color(0.45f, 0.3f, 0.18f);
        }

        private long CoinsHave() => _land.Coins;

        private void AskToBuy(string toolId)
        {
            var tool = _land.Tool(toolId);
            int missing = _land.Missing(_plot, toolId);
            long gems = _land.GemCostForMissing(_plot, toolId);
            if (tool == null || missing <= 0 || gems <= 0) return;
            string what = missing == 1 ? $"1 {tool.DisplayName}" : $"{missing} × {tool.DisplayName}";
            if (_confirm == null)
            {
                BuyNow(toolId);
                return;
            }

            _confirm.Show($"Buy {what} for {gems} gems?", $"Buy  {gems} gems", () => BuyNow(toolId));
        }

        /// <summary>Buys the missing tools of one kind (after the confirmation; tests call it directly).</summary>
        public void BuyNow(string toolId)
        {
            _land.BuyMissingTools(_plot, toolId);
            Refresh();
        }
    }
}
