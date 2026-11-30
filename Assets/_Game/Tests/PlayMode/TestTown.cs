using System.Linq;

namespace TownBuilder.Tests
{
    /// <summary>Helpers shared by the play-mode tests.</summary>
    public static class TestTown
    {
        /// <summary>
        /// v0.45.5: a new town starts with a Cottage and a Dairy Shed. Tests written for the bare town (they build their own
        /// cottage, tap a spot, or count the effects of idle factories) remove them first, the way a player would.
        /// </summary>
        public static void RemoveStarterExtras(TownSceneController scene)
        {
            var ids = scene.Town.Buildings.Where(b => b.DefinitionId == "cottage" || b.DefinitionId == "dairy_shed")
                .Select(b => b.InstanceId).ToList();
            foreach (var id in ids)
            {
                scene.Placement.SelectBuilding(id);
                scene.Placement.RemoveSelected();
            }

            scene.Placement.Cancel();
        }
    }
}
