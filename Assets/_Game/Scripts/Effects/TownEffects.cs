using System.Collections.Generic;
using TownBuilder.Domain;
using UnityEngine;

namespace TownBuilder
{
    /// <summary>
    /// The one place that turns Town events into visual feedback: building pops (place, move, harvest, collect,
    /// construction finished), the selection outline, and floating reward labels. Like TownAudioBridge for sound,
    /// gameplay code only raises events and never plays effects itself.
    /// </summary>
    public sealed class TownEffects : MonoBehaviour
    {
        [SerializeField] private TownBuildingController buildings;
        [SerializeField] private PlacementSystem placement;
        [SerializeField] private FarmingController farming;
        [SerializeField] private ProductionController production;
        [SerializeField] private ConstructionController construction;
        [SerializeField] private TrainController train;
        [SerializeField] private SelectionOutline selectionOutline;
        [SerializeField] private FloatingTextLayer floatingText;

        [Header("Look")]
        [SerializeField] private Color itemTextColor = Color.white;
        [SerializeField] private Color xpTextColor = new Color(0.6f, 0.88f, 1f);
        [SerializeField] private Color coinsTextColor = new Color(1f, 0.85f, 0.3f);
        [SerializeField] private float placePopStrength = 0.14f;
        [SerializeField] private float rewardPopStrength = 0.1f;
        [Tooltip("Label start height above the top of the building (world units).")]
        [SerializeField] private float labelOffset = 0.15f;

        [Header("Tap feedback")]
        [Tooltip("Squash of a building when it is tapped (the reference shows a gentle one).")]
        [SerializeField] private float tapPopStrength = 0.06f;

        private Town _town;
        private HappinessController _homes;
        private DustPuffs _dust;
        private TapPill _pill;
        private TapGlow _glow;

        public SelectionOutline Outline => selectionOutline;
        public FloatingTextLayer FloatingText => floatingText;
        public DustPuffs Dust => _dust;
        public TapPill Pill => _pill;
        public TapGlow Glow => _glow;

        public void Initialize(Town town, HappinessController homes = null)
        {
            Unsubscribe();
            _town = town;
            _homes = homes;
            EnsureTapFeedback();
            placement.BuildingTapped += OnBuildingTapped;
            _town.BuildingMoved += OnBuildingMoved;
            placement.BuildingPlaced += OnBuildingPlaced;
            placement.StateChanged += OnPlacementStateChanged;
            farming.Rewarded += OnRewarded;
            production.Rewarded += OnRewarded;
            production.SlotAdded += OnSlotAdded;
            construction.Rewarded += OnRewarded;
            if (train != null) train.Rewarded += OnRewarded;
            OnPlacementStateChanged();
        }

        private void OnDestroy() => Unsubscribe();

        private void Unsubscribe()
        {
            if (_town == null) return;
            _town.BuildingMoved -= OnBuildingMoved;
            if (placement != null)
            {
                placement.BuildingPlaced -= OnBuildingPlaced;
                placement.BuildingTapped -= OnBuildingTapped;
                placement.StateChanged -= OnPlacementStateChanged;
            }

            if (farming != null) farming.Rewarded -= OnRewarded;
            if (production != null)
            {
                production.Rewarded -= OnRewarded;
                production.SlotAdded -= OnSlotAdded;
            }
            if (construction != null) construction.Rewarded -= OnRewarded;
            if (train != null) train.Rewarded -= OnRewarded;
            _town = null;
        }

        // ------------------------------------------------------------------ Public helpers

        /// <summary>Pops a building's view (no-op if it has none).</summary>
        public void Pop(string instanceId, float strength)
        {
            if (buildings.TryGetView(instanceId, out var view)) PopAnimator.Play(view.transform, PopAnimator.Style.Squash, strength);
        }

        /// <summary>Shows reward labels above a building.</summary>
        public void ShowReward(WorldReward reward)
        {
            if (reward == null || floatingText == null || !buildings.TryGetView(reward.BuildingId, out var view)) return;

            var lines = new List<FloatingLine>();
            foreach (var gain in reward.Items)
            {
                if (gain.Item == null || gain.Amount <= 0) continue;
                lines.Add(new FloatingLine($"+{gain.Amount} {gain.Item.DisplayName}", itemTextColor, gain.Item.Icon));
            }

            if (reward.Coins > 0) lines.Add(new FloatingLine($"+{reward.Coins:N0} coins", coinsTextColor));
            if (reward.Xp > 0) lines.Add(new FloatingLine($"+{reward.Xp} XP", xpTextColor));
            if (lines.Count == 0) return;

            var bounds = view.SpriteRenderer.bounds;
            floatingText.Spawn(new Vector3(bounds.center.x, bounds.max.y + labelOffset, 0f), lines);
        }

        // ------------------------------------------------------------------ Events

        private void EnsureTapFeedback()
        {
            if (_dust == null) _dust = new GameObject("DustPuffs").AddComponent<DustPuffs>();
            _dust.transform.SetParent(transform, false);
            if (_glow == null)
            {
                _glow = new GameObject("TapGlow").AddComponent<TapGlow>();
                _glow.Initialize(selectionOutline != null ? selectionOutline.SilhouetteMaterial : null);
            }

            _glow.transform.SetParent(transform, false);
            if (_pill == null && floatingText != null)
            {
                _pill = new GameObject("TapPillDriver").AddComponent<TapPill>();
                _pill.transform.SetParent(transform, false);
                _pill.Initialize((RectTransform)floatingText.transform, floatingText.WorldCamera, floatingText.Font, floatingText.FontMaterial);
            }
        }

        /// <summary>
        /// A building was tapped: it bumps, dust puffs around its base, a soft white glow flashes around homes and decorations, and (except for factories and farms, which open their own
        /// window) a dark pill shows its name and, where it has one, its happiness.
        /// </summary>
        private void OnBuildingTapped(PlacedBuilding building)
        {
            if (!buildings.TryGetView(building.InstanceId, out var view)) return;
            if (!MotionPreferences.ReduceMotion)
            {
                PopAnimator.Play(view.transform, PopAnimator.Style.Squash, tapPopStrength, 0.45f);
                if (_dust != null) _dust.Play(view);
            }

            var def = view.Definition;
            // The white glow is for homes and decorations only; every building bumps and puffs dust.
            if (_glow != null && !MotionPreferences.ReduceMotion && def != null &&
                (def.Category == BuildingCategory.Residential || def.Category == BuildingCategory.Decoration))
                _glow.Play(view);

            if (_pill == null || def == null || def.Category == BuildingCategory.Production || def.Category == BuildingCategory.Farming) return;
            string value = string.Empty;
            if (_homes != null && _homes.IsHome(building.InstanceId, out _)) value = $"Happiness {_homes.Happiness(building.InstanceId)}";
            else if (def.Happiness > 0) value = $"+{def.Happiness} happiness";
            _pill.Show(view.Anchor, def.DisplayName, value);
        }

        private void OnBuildingPlaced(PlacedBuilding building) => Pop(building.InstanceId, placePopStrength);

        private void OnBuildingMoved(PlacedBuilding building) => Pop(building.InstanceId, placePopStrength);

        private void OnSlotAdded(string factoryId) => Pop(factoryId, placePopStrength);

        private void OnRewarded(WorldReward reward)
        {
            Pop(reward.BuildingId, rewardPopStrength);
            ShowReward(reward);
        }

        /// <summary>
        /// v0.42.0: a selected building no longer gets the yellow pulsing rim (the reference only has the white tap glow, see
        /// <see cref="TapGlow"/>). The outline component stays: it supplies the flat-colour material the glow is drawn with.
        /// </summary>
        private void OnPlacementStateChanged()
        {
            if (selectionOutline != null) selectionOutline.Hide();
        }
    }
}
