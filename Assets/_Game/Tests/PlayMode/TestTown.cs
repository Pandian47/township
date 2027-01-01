using System.Collections;
using System.Linq;
using UnityEngine.SceneManagement;

namespace TownBuilder.Tests
{
    /// <summary>Helpers shared by the play-mode tests.</summary>
    public static class TestTown
    {
        /// <summary>
        /// v0.45.5: a new town starts with a Cottage and a Dairy Shed (and, since the V4 art, a Feed Mill). Tests written for the bare town (they build their own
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

            // The Feed Mill can't be removed by the player; tests take it out of the town directly.
            foreach (var id in scene.Town.Buildings.Where(b => b.DefinitionId == "feed_mill").Select(b => b.InstanceId).ToList())
                scene.Town.Remove(id);

            scene.Placement.Cancel();
        }

        /// <summary>
        /// v0.45.24 (no main menu any more): unloads every scene and leaves one empty scene, like the app being closed.
        /// Destroy GameRoot first, then load the Town: it continues the save by itself, like a reopened app.
        /// Without this, a wait for "the town is ready" would see the old town still loaded.
        /// </summary>
        public static IEnumerator CloseAllScenes()
        {
            var empty = SceneManager.CreateScene("Closed_" + System.Guid.NewGuid().ToString("N"));
            SceneManager.SetActiveScene(empty);
            for (int i = SceneManager.sceneCount - 1; i >= 0; i--)
            {
                var s = SceneManager.GetSceneAt(i);
                if (s != empty && s.isLoaded) yield return SceneManager.UnloadSceneAsync(s);
            }
        }
    }
}
