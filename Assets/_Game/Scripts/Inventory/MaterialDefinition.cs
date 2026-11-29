using UnityEngine;

namespace TownBuilder
{
    /// <summary>
    /// A building material (Planks, Bricks, Nails). Not grown or produced: earned from train crates and some tasks,
    /// kept in the barn, spent on land expansion. Never requested by orders or the train.
    /// </summary>
    [CreateAssetMenu(menuName = "TownBuilder/Material Definition", fileName = "Material_New")]
    public sealed class MaterialDefinition : ItemDefinition
    {
        [Tooltip("v0.44.2: gems for one when it is missing (0 = can't be bought with gems).")]
        [SerializeField, Min(0)] private int gemPrice;
        [Tooltip("v0.44.2: an expansion tool (axe, shovel, saw): needed to expand the town's land.")]
        [SerializeField] private bool expansionTool;

        public int GemPrice => gemPrice;
        public bool IsExpansionTool => expansionTool;

#if UNITY_EDITOR
        public void EditorConfigure(string newId, string newName, Sprite newIcon, int sellPrice) =>
            EditorConfigureItem(newId, newName, newIcon, sellPrice);

        public void EditorSetTool(bool tool, int gems)
        {
            expansionTool = tool;
            gemPrice = gems;
        }
#endif
    }
}
