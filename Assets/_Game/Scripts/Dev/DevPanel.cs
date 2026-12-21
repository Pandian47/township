using System;
using UnityEngine;
using UnityEngine.UI;

namespace TownBuilder
{
    /// <summary>
    /// Developer-mode panel: a small "DEV" button (top-right) opens a list of testing shortcuts.
    /// With a field or tree selected it opens the growth level bar instead (<see cref="DevLevelBar"/>, v0.45.45).
    /// The button doesn't exist in Google Play builds (see <see cref="DevTools.Enabled"/>).
    /// </summary>
    public sealed class DevPanel : MonoBehaviour
    {
        [SerializeField] private Button openButton;
        [SerializeField] private GameObject panelRoot;
        [SerializeField] private Button closeButton;
        [SerializeField] private Button coinsButton;
        [SerializeField] private Button levelUpButton;
        [SerializeField] private Button unlockAllButton;
        [SerializeField] private Button fillBarnButton;
        [SerializeField] private Button finishTimersButton;
        [SerializeField] private Button unlockLandButton;
        [SerializeField] private Button dailyAgainButton;
        [SerializeField] private Button eventButton;
        [SerializeField] private Button collectionButton;
        [SerializeField] private Button seasonButton;
        [Tooltip("v0.45.24: deletes the town and starts a new one (players can't: the game always continues).")]
        [SerializeField] private Button newTownButton;

        public const string NewTownQuestion = "Start a new town?\nThe current town will be deleted.";

        private TownSceneController _scene;
        private GameContent _content;
        private Action<string> _toast;
        private DevLevelBar _levelBar;
        private DevGridOverlay _gridOverlay;
        private TMPro.TMP_Text _gridLabel;

        /// <summary>Growth level preview for the selected field.</summary>
        public DevLevelBar Levels => _levelBar;

        /// <summary>Lines around every cell, land plot and building.</summary>
        public DevGridOverlay GridLines => _gridOverlay;

        public void Initialize(TownSceneController scene, GameContent content, Action<string> toast, ConfirmDialog confirm = null,
            Func<string> selectedPlot = null)
        {
            _scene = scene;
            _content = content;
            _toast = toast;

            openButton.gameObject.SetActive(DevTools.Enabled);
            panelRoot.SetActive(false);
            if (!DevTools.Enabled) return;

            var label = openButton.GetComponentInChildren<TMPro.TMP_Text>(true);
            _levelBar = DevLevelBar.Create((RectTransform)transform, label != null ? label.font : null, scene, content, selectedPlot,
                () => ShowPanel(true));
            openButton.onClick.AddListener(() =>
            {
                string plot = selectedPlot?.Invoke();
                if (_levelBar.IsShown) _levelBar.Hide();
                else if (plot != null && !panelRoot.activeSelf) _levelBar.ShowFor(plot);
                else ShowPanel(!panelRoot.activeSelf);
            });
            closeButton.onClick.AddListener(() => panelRoot.SetActive(false));
            Bind(coinsButton, () => DevTools.AddCurrency(_scene), "+10,000 coins  +100 gems");
            Bind(levelUpButton, () => DevTools.LevelUp(_scene), null);
            Bind(unlockAllButton, () => DevTools.UnlockAll(_scene), $"Level {DevTools.UnlockAllLevel}: everything unlocked");
            Bind(fillBarnButton, () => DevTools.FillBarn(_scene, _content), "Barn maxed and filled");
            Bind(finishTimersButton, () => DevTools.FinishAllTimers(_scene), "All timers finished");
            Bind(unlockLandButton, () => DevTools.UnlockAllLand(_scene), "All land unlocked");
            if (dailyAgainButton != null)
                Bind(dailyAgainButton, () =>
                {
                    _scene.Daily?.DevAllowClaimAgain();
                    UnityEngine.Object.FindAnyObjectByType<DailyRewardDialog>()?.Open();
                    panelRoot.SetActive(false);
                }, null);
            if (eventButton != null)
                Bind(eventButton, () =>
                {
                    _scene.Events?.DevStartNow();
                    panelRoot.SetActive(false);
                }, "Weekend event started (for 2 days)");
            if (collectionButton != null)
                Bind(collectionButton, () => _scene.Collections?.DevFindItem(), null);
            if (seasonButton != null)
                Bind(seasonButton, () =>
                {
                    _scene.Seasons?.DevNextSeason(_content);
                    panelRoot.SetActive(false);
                }, null);
            AddGridButton();
            if (newTownButton != null)
                newTownButton.onClick.AddListener(() =>
                {
                    panelRoot.SetActive(false); // the dialog is drawn under this panel
                    if (confirm != null) confirm.Show(NewTownQuestion, "New town", () => DevTools.StartNewTown(_scene));
                    else DevTools.StartNewTown(_scene);
                });
        }

        /// <summary>
        /// v0.45.49: "Show / Hide grid lines". Made here from the Close button, so the scene does not change; the rows get a
        /// little lower so the extra one fits in the window.
        /// </summary>
        private void AddGridButton()
        {
            var source = closeButton;
            var rows = source.transform.parent;
            var button = Instantiate(source, rows);
            button.name = "DevGridButton";
            button.onClick = new Button.ButtonClickedEvent();
            button.transform.SetSiblingIndex(finishTimersButton.transform.GetSiblingIndex());
            _gridLabel = button.GetComponentInChildren<TMPro.TMP_Text>(true);
            foreach (Transform row in rows)
                if (row.TryGetComponent<Button>(out _) && row.TryGetComponent<LayoutElement>(out var size)) size.preferredHeight = 62f;

            _gridOverlay = DevGridOverlay.Create(_scene.Grid, _scene.Town, _scene.Land);
            ShowGridLines(false);
            button.onClick.AddListener(() =>
            {
                ShowGridLines(!_gridOverlay.IsShown);
                panelRoot.SetActive(false); // so the map can be seen
            });
        }

        private void ShowGridLines(bool shown)
        {
            _gridOverlay.SetShown(shown);
            _gridLabel.text = shown ? "Hide grid lines" : "Show grid lines";
        }

        private void ShowPanel(bool shown) => panelRoot.SetActive(shown);

        private void Bind(Button button, Action action, string message)
        {
            button.onClick.AddListener(() =>
            {
                action();
                if (message != null) _toast?.Invoke($"[DEV] {message}");
            });
        }
    }
}
