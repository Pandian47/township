using System;
using UnityEngine;
using UnityEngine.UI;

namespace TownBuilder
{
    /// <summary>
    /// Developer-mode panel: a small "DEV" button (bottom-left) opens the DEV toolbox (v0.45.53: a wooden board with ten tiles,
    /// three grid-line switches and a hold-to-use New town button) of testing shortcuts.
    /// With a field or tree selected it opens the growth level bar instead (<see cref="DevLevelBar"/>, v0.45.45).
    /// The button doesn't exist in Google Play builds (see <see cref="DevTools.Enabled"/>).
    /// v0.45.61: walkers can be dragged to another road (<see cref="DevNpcMover"/>), and the "NPC X-ray" switch shows everyone
    /// on foot in red through buildings (<see cref="DevNpcXray"/>).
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
        [Tooltip("v0.45.24: deletes the town and starts a new one (players can't: the game always continues). v0.45.53: held down.")]
        [SerializeField] private DevHoldButton newTownButton;
        [Header("Grid lines (v0.45.53)")]
        [SerializeField] private Button gridCellsButton;
        [SerializeField] private Button gridLandButton;
        [SerializeField] private Button gridBuildingsButton;
        [Tooltip("v0.45.61: red marks on every walker and the dog, seen through buildings and the mountain.")]
        [SerializeField] private Button npcXrayButton;

        public const string NewTownHint = "Hold New town to delete this town and start again";
        private static readonly Color SwitchOn = new Color(0.36f, 0.72f, 0.36f);
        private static readonly Color SwitchOff = new Color(0.8f, 0.76f, 0.68f);
        private static readonly Color SwitchOffText = new Color(0.47f, 0.41f, 0.33f);

        private TownSceneController _scene;
        private GameContent _content;
        private Action<string> _toast;
        private DevLevelBar _levelBar;
        private DevGridOverlay _gridOverlay;
        private DevNpcXray _xray;
        private DevNpcMover _mover;
        private bool _cells, _land, _buildings, _npcXray;

        /// <summary>Growth level preview for the selected field.</summary>
        public DevLevelBar Levels => _levelBar;

        /// <summary>Lines around every cell, land plot and building.</summary>
        public DevGridOverlay GridLines => _gridOverlay;

        /// <summary>v0.45.61: red marks on everyone on foot.</summary>
        public DevNpcXray NpcXray => _xray;

        /// <summary>v0.45.61: picks walkers up with the mouse or a finger.</summary>
        public DevNpcMover NpcMover => _mover;

        public void Initialize(TownSceneController scene, GameContent content, Action<string> toast, Func<string> selectedPlot = null)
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
            AddGridSwitches();
            AddNpcTools();
            if (newTownButton != null)
            {
                newTownButton.Held += () =>
                {
                    panelRoot.SetActive(false);
                    DevTools.StartNewTown(_scene);
                };
                newTownButton.Tapped += () => _toast?.Invoke($"[DEV] {NewTownHint}");
            }
        }

        /// <summary>
        /// v0.45.53: three switches, one for each kind of line (v0.45.49 had one button for all). The toolbox stays open, so
        /// several can be switched; the X closes it to look at the map.
        /// </summary>
        private void AddGridSwitches()
        {
            _gridOverlay = DevGridOverlay.Create(_scene.Grid, _scene.Town, _scene.Land);
            if (gridCellsButton != null) gridCellsButton.onClick.AddListener(() => { _cells = !_cells; ApplyGrid(); });
            if (gridLandButton != null) gridLandButton.onClick.AddListener(() => { _land = !_land; ApplyGrid(); });
            if (gridBuildingsButton != null) gridBuildingsButton.onClick.AddListener(() => { _buildings = !_buildings; ApplyGrid(); });
            ApplyGrid();
        }

        /// <summary>v0.45.61: walkers can always be dragged in developer mode; the X-ray switch starts off.</summary>
        private void AddNpcTools()
        {
            var street = _scene.StreetLife;
            if (street == null) return;
            var placement = _scene.Placement;
            if (placement != null) _mover = DevNpcMover.Create(placement.Pointer, placement.WorldCamera, _scene.Grid, street);
            _xray = DevNpcXray.Create(street);
            if (npcXrayButton != null)
                npcXrayButton.onClick.AddListener(() =>
                {
                    _npcXray = !_npcXray;
                    _xray.SetShown(_npcXray);
                    Paint(npcXrayButton, _npcXray);
                    if (_npcXray) _toast?.Invoke("[DEV] Red = every walker, even behind buildings. Drag a walker to move them.");
                });
            Paint(npcXrayButton, false);
        }

        private void ApplyGrid()
        {
            _gridOverlay.SetLayers(_cells, _land, _buildings);
            Paint(gridCellsButton, _cells);
            Paint(gridLandButton, _land);
            Paint(gridBuildingsButton, _buildings);
        }

        private static void Paint(Button button, bool on)
        {
            if (button == null) return;
            button.image.color = on ? SwitchOn : SwitchOff;
            var label = button.GetComponentInChildren<TMPro.TMP_Text>(true);
            if (label != null) label.color = on ? Color.white : SwitchOffText;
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
