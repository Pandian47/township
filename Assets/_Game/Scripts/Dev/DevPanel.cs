using System;
using UnityEngine;
using UnityEngine.UI;

namespace TownBuilder
{
    /// <summary>
    /// Developer-mode panel: a small "DEV" button (top-right) opens a list of testing shortcuts.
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

        public void Initialize(TownSceneController scene, GameContent content, Action<string> toast, ConfirmDialog confirm = null)
        {
            _scene = scene;
            _content = content;
            _toast = toast;

            openButton.gameObject.SetActive(DevTools.Enabled);
            panelRoot.SetActive(false);
            if (!DevTools.Enabled) return;

            openButton.onClick.AddListener(() => panelRoot.SetActive(!panelRoot.activeSelf));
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
            if (newTownButton != null)
                newTownButton.onClick.AddListener(() =>
                {
                    panelRoot.SetActive(false); // the dialog is drawn under this panel
                    if (confirm != null) confirm.Show(NewTownQuestion, "New town", () => DevTools.StartNewTown(_scene));
                    else DevTools.StartNewTown(_scene);
                });
        }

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
