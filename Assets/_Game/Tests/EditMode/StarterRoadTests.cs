using NUnit.Framework;
using TownBuilder.EditorTools;
using UnityEditor;

namespace TownBuilder.Tests
{
    /// <summary>v0.45.3: the starting roads lie only on the start land and the fixed railway side, never in the forest for sale.</summary>
    public sealed class StarterRoadTests
    {
        [Test]
        public void NoStarterRoad_OnLandForSale()
        {
            var content = AssetDatabase.LoadAssetAtPath<GameContent>(ProjectSetup.ContentPath);
            Assert.NotNull(content);
            int roads = 0;
            for (int x = 0; x < SceneBuilder.MapSize; x++)
            for (int y = 0; y < SceneBuilder.MapSize; y++)
            {
                if (!SceneBuilder.IsStarterRoad(x, y, content)) continue;
                roads++;
                Assert.IsTrue(SceneBuilder.IsStarterLand(x, y, content), $"road at {x},{y} is on a plot for sale");
            }

            Assert.Greater(roads, 20, "the starter streets are still there");
        }

        [Test]
        public void TunnelRoad_StillReachesTheTown()
        {
            var content = AssetDatabase.LoadAssetAtPath<GameContent>(ProjectSetup.ContentPath);
            var m = ProjectSetup.MountainOrigin;
            int row = m.y + ProjectSetup.MountainSize / 2, turn = m.x + ProjectSetup.MountainSize;
            for (int y = row; y <= 16; y++) Assert.IsTrue(SceneBuilder.IsStarterRoad(turn, y, content), $"turn at {turn},{y}");
            for (int x = turn; x <= 16; x++) Assert.IsTrue(SceneBuilder.IsStarterRoad(x, 16, content), $"main street at {x},16");
            Assert.IsFalse(SceneBuilder.IsStarterRoad(30, 16, content), "the main street stops at the edge of the start land");
            Assert.IsFalse(SceneBuilder.IsStarterRoad(16, 30, content), "so does the street past the Town Hall");
        }
    }
}
