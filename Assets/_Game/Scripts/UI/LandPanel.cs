using TMPro;
using TownBuilder.Domain;
using UnityEngine;
using UnityEngine.UI;

namespace TownBuilder
{
    /// <summary>"Land for sale" panel: what the plot costs (coins + materials, have/need) and a Buy button.</summary>
    public sealed class LandPanel : MonoBehaviour
    {
        private static readonly Color Enough = new Color(0.2f, 0.55f, 0.25f);
        private static readonly Color NotEnough = new Color(0.8f, 0.25f, 0.2f);

        [SerializeField] private GameObject panelRoot;
        [SerializeField] private TMP_Text titleText;
        [SerializeField] private TMP_Text infoText;
        [Tooltip("Cost chips: the first one is coins, the rest materials.")]
        [SerializeField] private Image[] costIcons = new Image[0];
        [SerializeField] private TMP_Text[] costTexts = new TMP_Text[0];
        [SerializeField] private Button buyButton;
        [SerializeField] private TMP_Text buyLabel;
        [SerializeField] private Button closeButton;
        [SerializeField] private Sprite coinIcon;
        [SerializeField] private Sprite populationIcon;

        private LandController _land;
        private PlotCoord _plot;
        private bool _open;

        public bool IsOpen => _open;

        public void Initialize(LandController land)
        {
            _land = land;
            buyButton.onClick.AddListener(() =>
            {
                if (_land.TryBuy(_plot)) Hide();
                else Refresh();
            });
            closeButton.onClick.AddListener(Hide);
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

        /// <summary>The requirement lines shown (tests): "label have/need".</summary>
        public System.Collections.Generic.List<string> Lines { get; } = new System.Collections.Generic.List<string>();

        private void Refresh()
        {
            var r = _land.RequirementFor(_plot);
            var cells = _land.Land.PlotCells(_plot);
            titleText.text = "Land for sale";
            infoText.text = $"{cells.X} × {cells.Y} tiles to build on";

            // v0.44.3: coins, the tools it needs, then the minimum population (checked, never spent). Zero needs are left out.
            var lines = new System.Collections.Generic.List<(Sprite icon, string label, long have, long need)>
            {
                (coinIcon, "Coins", _land.HasCoins(r.Coins) ? r.Coins : -1, r.Coins),
            };
            foreach (var (id, amount) in r.Tools())
            {
                if (amount <= 0) continue;
                _land.Content.TryGetItem(id, out var item);
                lines.Add((item != null ? item.Icon : null, item != null ? item.DisplayName : id, _land.Have(id), amount));
            }

            if (r.Population > 0) lines.Add((populationIcon, "People", _land.Population, r.Population));

            Lines.Clear();
            for (int i = 0; i < costTexts.Length; i++)
            {
                bool used = i < lines.Count;
                costIcons[i].transform.parent.gameObject.SetActive(used); // the whole chip
                if (!used) continue;
                var (icon, label, have, need) = lines[i];
                bool enough = i == 0 ? have >= 0 : have >= need;
                costTexts[i].text = i == 0 ? $"{need:N0}" : $"{have:N0}/{need:N0}";
                costTexts[i].color = enough ? Enough : NotEnough;
                costIcons[i].sprite = icon;
                costIcons[i].enabled = icon != null;
                Lines.Add($"{label} {costTexts[i].text}");
            }

            bool levelOk = _land.IsLevelReached(_plot);
            buyButton.interactable = levelOk && _land.CanAfford(_plot) && _land.HasPopulation(_plot);
            buyLabel.text = levelOk ? "Buy land" : $"Level {_land.Table.UnlockLevel}";
        }
    }
}
