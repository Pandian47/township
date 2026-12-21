using System;
using System.Collections.Generic;
using TownBuilder.Domain;
using UnityEngine;
using UnityEngine.UI;
using TMPro;

namespace TownBuilder
{
    /// <summary>
    /// Shown above the selection bar while a field or fruit tree is selected (a tree is never empty: its fruit regrows).
    ///   Empty field   -> crop bar: drag a crop over the fields to plant every empty one it passes (v0.45.36; no tap to plant).
    ///   Growing field -> time left, progress bar, "Finish now" (rewarded ad).
    ///   Ready field   -> harvest bar: drag the sickle over the fields and trees to harvest every ripe one it passes (v0.45.37; no tap to harvest).
    /// </summary>
    public sealed class FieldPanel : MonoBehaviour
    {
        [SerializeField] private GameObject panelRoot;
        [SerializeField] private TMP_Text titleText;

        [Header("Empty field: crop picker (the CropBar is built in code from these)")]
        [SerializeField] private TMP_FontAsset font;
        [SerializeField] private Sprite coinIcon;
        [SerializeField] private Sprite barnIcon;
        [Tooltip("v0.45.36: UIGrayscale material: crops of the next level are drawn in grey (no lock).")]
        [SerializeField] private Material grayscaleMaterial;

        [Header("Growing field")]
        [SerializeField] private GameObject growingView;
        [SerializeField] private TMP_Text statusText;
        [SerializeField] private Image progressFill;
        [SerializeField] private Button actionButton;
        [SerializeField] private TMP_Text actionLabel;
        [Tooltip("Finish now for gems (1 per minute left).")]
        [SerializeField] private Button gemsButton;
        [SerializeField] private TMP_Text gemsLabel;

        private CropBar _cropBar;
        private HarvestBar _harvestBar;
        private Func<Vector2, string> _plotAt;
        private FarmingController _farming;
        private GameContent _content;
        private Wallet _wallet;
        private IAdService _ads;
        private Action _onStrokeDone;
        private SowingStroke _stroke;
        private HarvestStroke _harvestStroke;
        private string _plotId;
        private PlotStage _shownStage;
        private float _nextRefresh;

        public string PlotId => _plotId;

        /// <summary>The crop picker shown for an empty field (v0.42.0).</summary>
        public CropBar Crops => _cropBar;

        /// <summary>The sickle shown for a ripe field or tree (v0.45.37).</summary>
        public HarvestBar Harvest => _harvestBar;

        public void Initialize(FarmingController farming, GameContent content, Wallet wallet, IAdService ads, Action onStrokeDone, Inventory inventory = null,
            Func<Vector2, string> plotAt = null)
        {
            _plotAt = plotAt;
            _farming = farming;
            _content = content;
            _wallet = wallet;
            _ads = ads;
            _onStrokeDone = onStrokeDone;

            var fieldCrops = new List<CropDefinition>();
            foreach (var crop in content.Crops)
                if (crop != null && !crop.GrowsOnTree) fieldCrops.Add(crop); // tree fruit isn't planted on fields
            if (grayscaleMaterial == null)
            {
                // Scene not rebuilt yet: make the material from the shader (works in the Editor; builds need the rebuilt scene).
                var shader = Shader.Find("TownBuilder/UIGrayscale");
                if (shader != null) grayscaleMaterial = new Material(shader) { name = "UIGrayscale (runtime)" };
            }

            _cropBar = CropBar.Create((RectTransform)transform, font, coinIcon, barnIcon, grayscaleMaterial);
            _cropBar.Bind(fieldCrops, farming, wallet, inventory);
            _cropBar.CanDropAt = screen => EmptyFieldAt(screen) != null;
            _cropBar.Sowing += OnSowing;
            _cropBar.SowingEnded += OnSowingEnded;

            _harvestBar = HarvestBar.Create((RectTransform)transform);
            _harvestBar.CanHarvestAt = screen => RipePlotAt(screen) != null;
            _harvestBar.Harvesting += OnHarvesting;
            _harvestBar.HarvestingEnded += OnHarvestingEnded;

            actionButton.onClick.AddListener(OnActionClicked);
            if (gemsButton != null)
                gemsButton.onClick.AddListener(() =>
                {
                    if (_plotId == null) return;
                    _farming.FinishWithGems(_plotId);
                    Refresh(force: true);
                });
            Hide();
        }

        public void ShowFor(string plotId)
        {
            _plotId = plotId;
            _farming.IsGrowingSpot(plotId, out var def);
            titleText.text = def != null ? def.DisplayName : "Field";
            Refresh(force: true);
        }

        public void Hide()
        {
            _plotId = null;
            panelRoot.SetActive(false);
            if (_cropBar != null) _cropBar.SetShown(false);
            if (_harvestBar != null) _harvestBar.SetShown(false);
        }

        private void Update()
        {
            if (_plotId == null || Time.unscaledTime < _nextRefresh) return;
            _nextRefresh = Time.unscaledTime + 0.2f;
            Refresh(force: false);
        }

        private void Refresh(bool force)
        {
            // While a seed or the sickle is being dragged its bar stays up, even after the selected field itself got planted or harvested.
            if (_cropBar.IsDraggingCrop || _harvestBar.IsDragging) return;
            if (_farming.GetStage(_plotId) == PlotStage.Empty) _farming.EnsureTreeGrowing(_plotId);
            var stage = _farming.GetStage(_plotId);
            if (force || stage != _shownStage)
            {
                _shownStage = stage;
                // An empty field shows the crop bar, a growing one the cream panel with its progress, a ripe one the sickle.
                panelRoot.SetActive(stage == PlotStage.Growing);
                growingView.SetActive(stage == PlotStage.Growing);
                _cropBar.SetShown(stage == PlotStage.Empty);
                _harvestBar.SetShown(stage == PlotStage.Ready);
            }

            if (stage == PlotStage.Empty)
            {
                _cropBar.Refresh();
                return;
            }

            if (stage == PlotStage.Ready) return;

            _farming.Plots.TryGetCrop(_plotId, out var state);
            _content.TryGetCrop(state.CropId, out var crop);
            string cropName = crop != null ? crop.DisplayName : state.CropId;
            long now = _farming.NowUnixMs;
            progressFill.fillAmount = state.Progress(now);

            if (gemsButton != null)
            {
                int gems = _farming.GemCostToFinish(_plotId);
                gemsButton.gameObject.SetActive(gems > 0);
                if (gems > 0)
                {
                    gemsLabel.text = $"Finish now\n{gems} gem{(gems == 1 ? "" : "s")}";
                    gemsButton.interactable = _wallet.Gems >= gems;
                }
            }

            statusText.text = $"{cropName}: {FormatDuration(state.RemainingMs(now))} left";
            bool adsAvailable = !(_ads is NoAdService);
            actionButton.gameObject.SetActive(adsAvailable);
            actionButton.interactable = _ads.IsRewardedReady;
            actionLabel.text = _ads.IsRewardedReady ? "Finish now\n(watch ad)" : "Ad loading...";
        }

        /// <summary>The empty field drawn under a screen point, or null.</summary>
        private string EmptyFieldAt(Vector2 screen)
        {
            string id = _plotAt?.Invoke(screen);
            if (id == null || !_farming.IsGrowingSpot(id, out var def) || def == null || !def.IsFarmPlot) return null;
            return _farming.GetStage(id) == PlotStage.Empty ? id : null;
        }

        /// <summary>
        /// The dragged crop passed over this screen point: plant the empty field there (any field, not only the selected one),
        /// each field once per stroke. Running out of coins ends the stroke.
        /// </summary>
        private void OnSowing(CropDefinition crop, Vector2 screen)
        {
            if (_stroke == null || _stroke.CropId != crop.Id) _stroke = new SowingStroke(crop.Id);
            string id = EmptyFieldAt(screen);
            if (!_stroke.ShouldTry(id)) return;
            _stroke.Record(ToOutcome(_farming.Plant(id, crop)));
        }

        /// <summary>The finger lifted: if anything was planted the selection ends (the bar goes away), else the bar stays.</summary>
        private void OnSowingEnded(CropDefinition crop)
        {
            int planted = _stroke != null ? _stroke.Planted : 0;
            _stroke = null;
            if (planted > 0) _onStrokeDone?.Invoke();
            else if (_plotId != null) Refresh(force: true);
        }

        /// <summary>The field or fruit tree with a ripe crop drawn under a screen point, or null.</summary>
        private string RipePlotAt(Vector2 screen)
        {
            string id = _plotAt?.Invoke(screen);
            if (id == null || !_farming.IsGrowingSpot(id, out _)) return null;
            return _farming.GetStage(id) == PlotStage.Ready ? id : null;
        }

        /// <summary>The sickle passed over this screen point: harvest the ripe field or tree there, each once per stroke. A full barn ends the stroke.</summary>
        private void OnHarvesting(Vector2 screen)
        {
            if (_harvestStroke == null) _harvestStroke = new HarvestStroke();
            string id = RipePlotAt(screen);
            if (!_harvestStroke.ShouldTry(id)) return;
            _harvestStroke.Record(ToOutcome(_farming.Harvest(id)));
        }

        /// <summary>The finger lifted: if anything was harvested the selection ends (the bar goes away), else the bar stays.</summary>
        private void OnHarvestingEnded()
        {
            int harvested = _harvestStroke != null ? _harvestStroke.Harvested : 0;
            _harvestStroke = null;
            if (harvested > 0) _onStrokeDone?.Invoke();
            else if (_plotId != null) Refresh(force: true);
        }

        private static HarvestOutcome ToOutcome(HarvestResult result)
        {
            switch (result)
            {
                case HarvestResult.Harvested: return HarvestOutcome.Harvested;
                case HarvestResult.BarnFull: return HarvestOutcome.StopStroke;
                default: return HarvestOutcome.Skipped;
            }
        }

        private static SowOutcome ToOutcome(PlantResult result)
        {
            switch (result)
            {
                case PlantResult.Planted: return SowOutcome.Planted;
                case PlantResult.NotEnoughCoins:
                case PlantResult.Locked: return SowOutcome.StopStroke;
                default: return SowOutcome.Skipped;
            }
        }

        private void OnActionClicked()
        {
            if (_plotId == null) return;
            string plotId = _plotId;
            actionButton.interactable = false;
            _ads.ShowRewarded(earned =>
            {
                if (earned) _farming.FinishNow(plotId);
                if (_plotId != null) Refresh(force: true);
            });
        }

        /// <summary>Compact grow time for the crop card: "45S", "2M", "1H 30M".</summary>
        public static string FormatShort(long milliseconds)
        {
            var t = TimeSpan.FromMilliseconds(Math.Max(0, milliseconds));
            if (t.TotalHours >= 1) return t.Minutes > 0 ? $"{(int)t.TotalHours}H {t.Minutes}M" : $"{(int)t.TotalHours}H";
            if (t.TotalMinutes >= 1) return t.Seconds > 0 ? $"{t.Minutes}M {t.Seconds}S" : $"{t.Minutes}M";
            return $"{Math.Max(1, (int)Math.Ceiling(t.TotalSeconds))}S";
        }

        public static string FormatDuration(long milliseconds)
        {
            var t = TimeSpan.FromMilliseconds(Math.Max(0, milliseconds));
            if (t.TotalHours >= 1) return $"{(int)t.TotalHours}h {t.Minutes:D2}m";
            if (t.TotalMinutes >= 1) return $"{t.Minutes}m {t.Seconds:D2}s";
            return $"{Math.Max(1, (int)Math.Ceiling(t.TotalSeconds))}s";
        }
    }
}
