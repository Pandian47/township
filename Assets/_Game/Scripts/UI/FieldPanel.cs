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
    ///   Empty field   -> crop buttons (tap to plant).
    ///   Growing field -> time left, progress bar, "Finish now" (rewarded ad).
    ///   Ready field   -> "Harvest" button (tapping the field itself also harvests).
    /// </summary>
    public sealed class FieldPanel : MonoBehaviour
    {
        [SerializeField] private GameObject panelRoot;
        [SerializeField] private TMP_Text titleText;

        [Header("Empty field: crop picker (the CropBar is built in code from these)")]
        [SerializeField] private TMP_FontAsset font;
        [SerializeField] private Sprite coinIcon;
        [SerializeField] private Sprite barnIcon;
        [SerializeField] private Sprite lockIcon;

        [Header("Growing / ready field")]
        [SerializeField] private GameObject growingView;
        [SerializeField] private TMP_Text statusText;
        [SerializeField] private Image progressFill;
        [SerializeField] private Button actionButton;
        [SerializeField] private TMP_Text actionLabel;
        [Tooltip("Finish now for gems (1 per minute left).")]
        [SerializeField] private Button gemsButton;
        [SerializeField] private TMP_Text gemsLabel;

        private CropBar _cropBar;
        private Func<Vector2, string> _plotAt;
        private FarmingController _farming;
        private GameContent _content;
        private Wallet _wallet;
        private IAdService _ads;
        private Action _onPlanted;
        private string _plotId;
        private PlotStage _shownStage;
        private float _nextRefresh;

        public string PlotId => _plotId;

        /// <summary>The crop picker shown for an empty field (v0.42.0).</summary>
        public CropBar Crops => _cropBar;

        public void Initialize(FarmingController farming, GameContent content, Wallet wallet, IAdService ads, Action onPlanted, Inventory inventory = null,
            Func<Vector2, string> plotAt = null)
        {
            _plotAt = plotAt;
            _farming = farming;
            _content = content;
            _wallet = wallet;
            _ads = ads;
            _onPlanted = onPlanted;

            var fieldCrops = new List<CropDefinition>();
            foreach (var crop in content.Crops)
                if (crop != null && !crop.GrowsOnTree) fieldCrops.Add(crop); // tree fruit isn't planted on fields
            _cropBar = CropBar.Create((RectTransform)transform, font, coinIcon, barnIcon, lockIcon);
            _cropBar.Bind(fieldCrops, farming, wallet, inventory, OnCropClicked);
            _cropBar.CanDropAt = screen => EmptyFieldAt(screen) != null;
            _cropBar.Dropped += OnCropDropped;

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
        }

        private void Update()
        {
            if (_plotId == null || Time.unscaledTime < _nextRefresh) return;
            _nextRefresh = Time.unscaledTime + 0.2f;
            Refresh(force: false);
        }

        private void Refresh(bool force)
        {
            if (_farming.GetStage(_plotId) == PlotStage.Empty) _farming.EnsureTreeGrowing(_plotId);
            var stage = _farming.GetStage(_plotId);
            if (force || stage != _shownStage)
            {
                _shownStage = stage;
                // An empty field shows the crop bar; a growing or ready one shows the cream panel with its progress.
                panelRoot.SetActive(stage != PlotStage.Empty);
                growingView.SetActive(stage != PlotStage.Empty);
                _cropBar.SetShown(stage == PlotStage.Empty);
            }

            if (stage == PlotStage.Empty)
            {
                _cropBar.Refresh();
                return;
            }

            _farming.Plots.TryGetCrop(_plotId, out var state);
            _content.TryGetCrop(state.CropId, out var crop);
            string cropName = crop != null ? crop.DisplayName : state.CropId;
            long now = _farming.NowUnixMs;
            progressFill.fillAmount = state.Progress(now);

            if (gemsButton != null)
            {
                int gems = stage == PlotStage.Growing ? _farming.GemCostToFinish(_plotId) : 0;
                gemsButton.gameObject.SetActive(gems > 0);
                if (gems > 0)
                {
                    gemsLabel.text = $"Finish now\n{gems} gem{(gems == 1 ? "" : "s")}";
                    gemsButton.interactable = _wallet.Gems >= gems;
                }
            }

            if (stage == PlotStage.Ready)
            {
                statusText.text = $"{cropName} is ready!";
                actionLabel.text = "Harvest";
                actionButton.gameObject.SetActive(true);
                actionButton.interactable = true;
            }
            else
            {
                statusText.text = $"{cropName}: {FormatDuration(state.RemainingMs(now))} left";
                bool adsAvailable = !(_ads is NoAdService);
                actionButton.gameObject.SetActive(adsAvailable);
                actionButton.interactable = _ads.IsRewardedReady;
                actionLabel.text = _ads.IsRewardedReady ? "Finish now\n(watch ad)" : "Ad loading...";
            }
        }

        /// <summary>The empty field drawn under a screen point, or null.</summary>
        private string EmptyFieldAt(Vector2 screen)
        {
            string id = _plotAt?.Invoke(screen);
            if (id == null || !_farming.IsGrowingSpot(id, out var def) || def == null || !def.IsFarmPlot) return null;
            return _farming.GetStage(id) == PlotStage.Empty ? id : null;
        }

        /// <summary>A crop icon was dragged out of the bar and let go: plant the empty field under it (any field, not only the selected one).</summary>
        private void OnCropDropped(CropDefinition crop, Vector2 screen)
        {
            string id = EmptyFieldAt(screen);
            if (id == null) return; // dropped on nothing plantable: the icon simply goes back
            if (_farming.Plant(id, crop) == PlantResult.Planted) _onPlanted?.Invoke();
            else Refresh(force: true);
        }

        private void OnCropClicked(CropDefinition crop)
        {
            if (_plotId == null) return;
            if (_farming.Plant(_plotId, crop) == PlantResult.Planted) _onPlanted?.Invoke();
            else Refresh(force: true);
        }

        private void OnActionClicked()
        {
            if (_plotId == null) return;
            string plotId = _plotId;
            if (_farming.GetStage(plotId) == PlotStage.Ready)
            {
                _farming.TryHarvest(plotId);
                Refresh(force: true);
                return;
            }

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
