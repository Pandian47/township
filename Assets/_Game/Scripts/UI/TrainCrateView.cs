using System;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

namespace TownBuilder
{
    /// <summary>One train crate: item icon and name, have/need, reward, and a Load button (or "Loaded").</summary>
    public sealed class TrainCrateView : MonoBehaviour
    {
        private static readonly Color Enough = new Color(0.2f, 0.55f, 0.25f);
        private static readonly Color NotEnough = new Color(0.8f, 0.25f, 0.2f);
        private static readonly Color LoadedBackground = new Color(0.78f, 0.93f, 0.76f);

        [SerializeField] private Image background;
        [SerializeField] private Image icon;
        [SerializeField] private TMP_Text nameText;
        [SerializeField] private TMP_Text haveText;
        [SerializeField] private TMP_Text rewardText;
        [Tooltip("'+1 Planks' when the crate also pays a building material.")]
        [SerializeField] private TMP_Text materialText;
        [SerializeField] private Button loadButton;

        private Action _onLoad;
        private TMP_Text _buttonLabel;

        private void Awake()
        {
            if (loadButton != null)
            {
                loadButton.onClick.AddListener(() => _onLoad?.Invoke());
                _buttonLabel = loadButton.GetComponentInChildren<TMP_Text>(true);
            }
        }

        /// <summary>
        /// The same card once the train is back: what the crate carried and the reward to collect (the button reads "Collect"),
        /// or "Collected" when the reward is taken.
        /// </summary>
        public void ShowReward(Sprite sprite, string itemName, int amount, long coins, long xp, bool collected, Action onCollect,
            string materialLabel = null)
        {
            if (materialText != null)
            {
                materialText.gameObject.SetActive(!string.IsNullOrEmpty(materialLabel));
                materialText.text = materialLabel ?? "";
            }

            gameObject.SetActive(true);
            _onLoad = onCollect;
            icon.sprite = sprite;
            icon.enabled = sprite != null;
            nameText.text = $"{amount} {itemName}";
            rewardText.text = $"+{coins:N0} coins  +{xp} XP";
            background.color = collected ? LoadedBackground : Color.white;
            haveText.text = collected ? "Collected" : "Reward ready";
            haveText.color = collected ? Enough : NotEnough;
            loadButton.gameObject.SetActive(!collected);
            loadButton.interactable = !collected;
            if (_buttonLabel != null) _buttonLabel.text = "Collect";
        }

        public void Show(Sprite sprite, string itemName, int amount, int have, long coins, long xp, bool loaded, Action onLoad,
            string materialLabel = null)
        {
            if (materialText != null)
            {
                materialText.gameObject.SetActive(!string.IsNullOrEmpty(materialLabel));
                materialText.text = materialLabel ?? "";
            }

            gameObject.SetActive(true);
            _onLoad = onLoad;
            icon.sprite = sprite;
            icon.enabled = sprite != null;
            nameText.text = $"{amount} {itemName}";
            rewardText.text = $"+{coins:N0} coins  +{xp} XP";
            background.color = loaded ? LoadedBackground : Color.white;
            if (_buttonLabel != null) _buttonLabel.text = "Load";
            loadButton.gameObject.SetActive(!loaded);
            if (loaded)
            {
                haveText.text = "Loaded";
                haveText.color = Enough;
            }
            else
            {
                haveText.text = $"Have {have}/{amount}";
                haveText.color = have >= amount ? Enough : NotEnough;
                loadButton.interactable = have >= amount;
            }
        }

        public void Hide() => gameObject.SetActive(false);
    }
}
