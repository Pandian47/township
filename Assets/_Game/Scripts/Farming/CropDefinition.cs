using TownBuilder.Domain;
using UnityEngine;

namespace TownBuilder
{
    /// <summary>
    /// Static data for one crop. Growth stage sprites are drawn on top of the field with the SAME pivot convention
    /// as a 1x1 building (bottom corner of the diamond). Id, name, icon and sell price come from <see cref="ItemDefinition"/>.
    /// </summary>
    [CreateAssetMenu(menuName = "Greenly/Crop Definition", fileName = "Crop_New")]
    public sealed class CropDefinition : ItemDefinition
    {
        [Tooltip("Sprites from just planted to ready. The last one is shown when the crop is ready.")]
        [SerializeField] private Sprite[] growthStages = new Sprite[0];
        [SerializeField, Min(1)] private int growSeconds = 120;
        [Tooltip("Show the sprite before the last one for exactly this many seconds before the crop is ready. 0 = the growing sprites share the time equally.")]
        [SerializeField, Min(0)] private int nearlyRipeSeconds;
        [Tooltip("Full-grown plants move in the wind. Only for crops whose last sprites are made of separate plants (Greenly > Art > Rebuild swaying crop sprites); a single picture of the field would slide over the soil.")]
        [SerializeField] private bool swaysWhenGrown;
        [Tooltip("Items added to the barn per harvest.")]
        [SerializeField, Min(1)] private int harvestYield = 2;
        [SerializeField, Min(0)] private int seedCoinCost;
        [SerializeField, Min(0)] private int harvestXp = 1;
        [SerializeField, Min(1)] private int unlockLevel = 1;
        [Tooltip("Fruit that grows on a tree building (BuildingDefinition.fruit) instead of being planted on fields.")]
        [SerializeField] private bool growsOnTree;

        /// <summary>Falls back to the "ready" growth sprite when no dedicated icon is set.</summary>
        public override Sprite Icon => base.Icon != null ? base.Icon : (growthStages.Length > 0 ? growthStages[growthStages.Length - 1] : null);
        public int GrowSeconds => Mathf.Max(1, growSeconds);
        public long GrowDurationMs => GrowSeconds * 1000L;
        public int HarvestYield => Mathf.Max(1, harvestYield);
        public int SeedCoinCost => seedCoinCost;
        public int HarvestXp => harvestXp;
        public int UnlockLevel => unlockLevel;
        public bool GrowsOnTree => growsOnTree;

        /// <summary>Sprite for a growth progress of 0..1 (1 = ready).</summary>
        public Sprite SpriteForProgress(float progress)
        {
            if (growthStages == null || growthStages.Length == 0) return null;
            return growthStages[GrowthStages.IndexFor(progress, growthStages.Length, GrowSeconds, nearlyRipeSeconds)];
        }

        /// <summary>Number of growth pictures ("levels"); the last one is the ripe crop.</summary>
        public int LevelCount => growthStages != null ? growthStages.Length : 0;

        /// <summary>The picture shown at a growth progress of 0..1, counted from 0.</summary>
        public int LevelAt(float progress) => GrowthStages.IndexFor(progress, LevelCount, GrowSeconds, nearlyRipeSeconds);

        /// <summary>Growth progress at which a picture first shows.</summary>
        public float LevelStart(int level) => GrowthStages.StartOf(level, LevelCount, GrowSeconds, nearlyRipeSeconds);

        /// <summary>True when the plants are grown enough to move in the wind.</summary>
        public bool SwaysAt(float progress) =>
            swaysWhenGrown && GrowthStages.SwaysAt(progress, growthStages != null ? growthStages.Length : 0, GrowSeconds, nearlyRipeSeconds);

#if UNITY_EDITOR
        public void EditorConfigure(string newId, string newName, Sprite[] stages, int seconds, int yield, int seedCost, int xp,
            int unlock, int sellPrice, int newNearlyRipeSeconds = 0, bool newSwaysWhenGrown = false)
        {
            EditorConfigureItem(newId, newName, stages != null && stages.Length > 0 ? stages[stages.Length - 1] : null, sellPrice);
            growthStages = stages;
            growSeconds = seconds;
            nearlyRipeSeconds = newNearlyRipeSeconds;
            swaysWhenGrown = newSwaysWhenGrown;
            harvestYield = yield;
            seedCoinCost = seedCost;
            harvestXp = xp;
            unlockLevel = unlock;
        }

        /// <summary>Marks this crop as tree fruit and gives it its own icon (the growth sprites show the whole tree).</summary>
        public void EditorConfigureTreeFruit(Sprite icon)
        {
            growsOnTree = true;
            EditorConfigureItem(Id, DisplayName, icon, SellPrice);
        }

        /// <summary>v0.45.38: gives a field crop its own icon (otherwise the ripe field picture is used).</summary>
        public void EditorSetIcon(Sprite icon) => EditorConfigureItem(Id, DisplayName, icon, SellPrice);
#endif
    }
}
