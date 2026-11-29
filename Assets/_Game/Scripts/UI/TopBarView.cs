using TownBuilder.Domain;
using UnityEngine;
using UnityEngine.UI;
using TMPro;

namespace TownBuilder
{
    public sealed class TopBarView : MonoBehaviour
    {
        [SerializeField] private TMP_Text levelText;
        [SerializeField] private TMP_Text coinsText;
        [SerializeField] private TMP_Text gemsText;
        [SerializeField] private TMP_Text barnText;
        [Tooltip("v0.44.0: town population (optional).")]
        [SerializeField] private TMP_Text populationText;
        [Tooltip("XP progress bar next to the level star (optional).")]
        [SerializeField] private Image xpFill;
        [SerializeField] private TMP_Text xpText;

        private Wallet _wallet;
        private PlayerProgress _progress;
        private Inventory _inventory;

        // Last shown values: a counter "pops" when its value goes up.
        private bool _hasShown;
        private long _lastCoins, _lastGems, _lastXp;
        private int _lastBarn;

        private PopulationService _population;

        /// <summary>Shows the town's population (v0.44.0).</summary>
        public void BindPopulation(PopulationService population)
        {
            if (_population != null) _population.Changed -= ShowPopulation;
            _population = population;
            if (_population != null) _population.Changed += ShowPopulation;
            if (populationText != null) populationText.transform.parent.gameObject.SetActive(_population != null);
            ShowPopulation();
        }

        /// <summary>The population shown (tests).</summary>
        public string PopulationLabel => populationText != null ? populationText.text : null;

        private void ShowPopulation()
        {
            if (populationText != null && _population != null) populationText.text = _population.Current.ToString("N0");
        }

        public void Bind(Wallet wallet, PlayerProgress progress, Inventory inventory = null)
        {
            Unbind();
            _wallet = wallet;
            _progress = progress;
            _inventory = inventory;
            _hasShown = false;
            _wallet.Changed += Refresh;
            _progress.Changed += Refresh;
            if (_inventory != null) _inventory.Changed += Refresh;
            if (barnText != null) barnText.transform.parent.gameObject.SetActive(_inventory != null);
            Refresh();
        }

        private void Refresh()
        {
            if (_wallet == null || _progress == null) return;
            bool hasNext = _progress.HasCurve && !_progress.IsMaxLevel;
            if (xpFill != null)
            {
                // Star shows the level, the bar next to it the progress to the next one; the icons say what each pill is.
                levelText.text = _progress.Level.ToString();
                bool maxed = _progress.HasCurve && _progress.IsMaxLevel;
                xpFill.fillAmount = hasNext && _progress.XpForNextLevel > 0
                    ? Mathf.Clamp01((float)_progress.XpIntoLevel / _progress.XpForNextLevel) : maxed ? 1f : 0f;
                if (xpText != null)
                    xpText.text = hasNext ? $"{_progress.XpIntoLevel}/{_progress.XpForNextLevel} XP" : maxed ? "MAX" : $"{_progress.Xp:N0} XP";
                coinsText.text = _wallet.Coins.ToString("N0");
                gemsText.text = _wallet.Gems.ToString("N0");
            }
            else
            {
                levelText.text = hasNext
                    ? $"Lv {_progress.Level}  ·  {_progress.XpIntoLevel}/{_progress.XpForNextLevel} XP"
                    : $"Lv {_progress.Level}  ·  {_progress.Xp:N0} XP";
                coinsText.text = $"Coins  {_wallet.Coins:N0}";
                gemsText.text = $"Gems  {_wallet.Gems:N0}";
            }

            if (_inventory != null && barnText != null)
            {
                barnText.text = xpFill != null ? $"{_inventory.Total}/{_inventory.Capacity}" : $"Barn  {_inventory.Total}/{_inventory.Capacity}";
                barnText.color = _inventory.FreeSpace == 0 ? new Color(1f, 0.55f, 0.5f) : Color.white;
            }

            if (_hasShown && Application.isPlaying)
            {
                if (_wallet.Coins > _lastCoins) PopPill(coinsText);
                if (_wallet.Gems > _lastGems) PopPill(gemsText);
                if (_progress.Xp > _lastXp) PopPill(levelText);
                if (_inventory != null && _inventory.Total > _lastBarn) PopPill(barnText);
            }

            _hasShown = true;
            _lastCoins = _wallet.Coins;
            _lastGems = _wallet.Gems;
            _lastXp = _progress.Xp;
            _lastBarn = _inventory != null ? _inventory.Total : 0;
        }

        private static void PopPill(TMP_Text text)
        {
            if (text != null && text.transform.parent != null)
                PopAnimator.Play(text.transform.parent, PopAnimator.Style.Uniform, 0.08f, 0.3f);
        }

        private void Unbind()
        {
            if (_wallet != null) _wallet.Changed -= Refresh;
            if (_progress != null) _progress.Changed -= Refresh;
            if (_inventory != null) _inventory.Changed -= Refresh;
        }

        private void OnDestroy() => Unbind();
    }
}
