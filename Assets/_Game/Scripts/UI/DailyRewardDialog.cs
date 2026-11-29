using System.Collections.Generic;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

namespace TownBuilder
{
    /// <summary>
    /// Daily bonus window (v0.42.0): one chevron card per day. A claimed day shows a green tick, today's card has a TODAY ribbon,
    /// its reward and a Claim button, days still to come are greyed out with a Locked plate. The last day of the calendar is the
    /// "main reward" and shows a treasure chest. Opens by itself when the town loads with a reward waiting, and again if the day
    /// changes while playing.
    /// </summary>
    public sealed class DailyRewardDialog : MonoBehaviour
    {
        private static readonly Color Future = new Color(0.80f, 0.84f, 0.92f);
        private static readonly Color DayText = new Color(0.52f, 0.36f, 0.22f);
        private static readonly Color DayTextLocked = new Color(0.50f, 0.50f, 0.52f);

        [SerializeField] private GameObject dialogRoot;
        [SerializeField] private Image[] cardBackgrounds = new Image[0];
        [SerializeField] private TMP_Text[] dayTexts = new TMP_Text[0];
        [SerializeField] private Image[] icons = new Image[0];
        [SerializeField] private TMP_Text[] amountTexts = new TMP_Text[0];
        [SerializeField] private GameObject[] ticks = new GameObject[0];
        [SerializeField] private GameObject[] todayRibbons = new GameObject[0];
        [SerializeField] private GameObject[] lockedPlates = new GameObject[0];
        [SerializeField] private Button[] claimButtons = new Button[0];
        [SerializeField] private Button closeButton;
        [SerializeField] private Sprite coinSprite;
        [SerializeField] private Sprite gemSprite;
        [SerializeField] private Sprite chestSprite;
        [SerializeField] private float checkInterval = 30f;

        private DailyRewardService _service;
        private float _nextCheck;

        public bool IsOpen => dialogRoot.activeSelf;

        /// <summary>The cards the window draws (tests, previews).</summary>
        public int CardCount => cardBackgrounds.Length;

        public void Initialize(DailyRewardService service)
        {
            _service = service;
            foreach (var button in claimButtons)
            {
                if (button == null) continue;
                button.onClick.AddListener(() =>
                {
                    _service.Claim();
                    Refresh();
                });
            }

            closeButton.onClick.AddListener(() => dialogRoot.SetActive(false));
            dialogRoot.SetActive(false);
            if (_service.CanClaim) Open();
            _nextCheck = Time.unscaledTime + checkInterval;
        }

        public void Open()
        {
            if (_service == null || _service.CalendarLength == 0) return;
            dialogRoot.SetActive(true);
            Refresh();
        }

        private void Update()
        {
            if (_service == null || Time.unscaledTime < _nextCheck) return;
            _nextCheck = Time.unscaledTime + checkInterval;
            if (!IsOpen && _service.CanClaim) Open(); // a new day started while playing
        }

        private void Refresh() => Render(_service.Entries, _service.TodayIndex, _service.CanClaim);

        /// <summary>
        /// Draws the cards for a calendar: <paramref name="today"/> is the slot being claimed (or just claimed), earlier slots are done.
        /// Public so a preview can show any state without a save.
        /// </summary>
        public void Render(IReadOnlyList<DailyRewardEntry> entries, int today, bool canClaim)
        {
            for (int i = 0; i < cardBackgrounds.Length; i++)
            {
                var entry = i < entries.Count ? entries[i] : null;
                cardBackgrounds[i].gameObject.SetActive(entry != null);
                if (entry == null) continue;

                bool done = i < today || (i == today && !canClaim);
                bool isToday = i == today && canClaim;
                bool locked = !done && !isToday;

                cardBackgrounds[i].color = locked ? Future : Color.white;
                dayTexts[i].text = $"Day {i + 1}";
                dayTexts[i].color = locked ? DayTextLocked : DayText;

                Sprite icon = i == entries.Count - 1 && chestSprite != null ? chestSprite
                    : entry.material != null && entry.materialAmount > 0 && entry.material.Icon != null ? entry.material.Icon
                    : entry.gems > 0 && entry.coins <= 0 ? gemSprite : coinSprite;
                icons[i].sprite = icon;
                icons[i].enabled = icon != null && !done;
                icons[i].color = Color.white;
                amountTexts[i].text = done ? "" : Describe(entry);
                amountTexts[i].color = locked ? DayTextLocked : DayText;

                ticks[i].SetActive(done);
                todayRibbons[i].SetActive(isToday);
                lockedPlates[i].SetActive(locked);
                claimButtons[i].gameObject.SetActive(isToday);
            }
        }

        /// <summary>The reward in at most two short lines: coins first, then the rest ("2 gems, 1 Bricks").</summary>
        public static string Describe(DailyRewardEntry entry)
        {
            var rest = new List<string>();
            if (entry.gems > 0) rest.Add(entry.gems == 1 ? "1 gem" : $"{entry.gems} gems");
            if (entry.material != null && entry.materialAmount > 0) rest.Add($"{entry.materialAmount} {entry.material.DisplayName}");
            if (entry.coins > 0) return rest.Count == 0 ? $"{entry.coins:N0} coins" : $"{entry.coins:N0} coins\n{string.Join(", ", rest)}";
            return string.Join(", ", rest);
        }

        // Tests.
        public bool IsDone(int slot) => ticks[slot].activeSelf;
        public bool IsLocked(int slot) => lockedPlates[slot].activeSelf;
        public bool ShowsClaim(int slot) => claimButtons[slot].gameObject.activeSelf;
        public bool ShowsTodayRibbon(int slot) => todayRibbons[slot].activeSelf;
        public Sprite IconOf(int slot) => icons[slot].sprite;
        public void ClickClaim(int slot) => claimButtons[slot].onClick.Invoke();
    }
}
