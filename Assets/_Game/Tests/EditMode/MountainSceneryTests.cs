using NUnit.Framework;
using TownBuilder.EditorTools;
using UnityEditor;

namespace TownBuilder.Tests
{
    /// <summary>v0.43.7: the mountain is scenery (taps go to the ground under it) and the road runs through its tunnel row.</summary>
    public sealed class MountainSceneryTests
    {
        [Test]
        public void Mountain_IsNotTappable_OtherBuildingsAre()
        {
            var content = AssetDatabase.LoadAssetAtPath<GameContent>(ProjectSetup.ContentPath);
            Assert.IsTrue(content.TryGetBuilding("rail_mountain", out var mountain));
            Assert.IsFalse(mountain.Tappable);
            Assert.IsTrue(content.TryGetBuilding("train_station", out var station));
            Assert.IsTrue(station.Tappable, "the station still opens the train window");
            Assert.IsTrue(content.TryGetBuilding("cottage", out var cottage));
            Assert.IsTrue(cottage.Tappable);
        }

        [Test]
        public void Road_ReachesTheMountainOnBothSides_OfItsMiddleRow_AndNeverUnderIt()
        {
            var m = ProjectSetup.MountainOrigin;
            int row = m.y + ProjectSetup.MountainSize / 2;
            Assert.IsTrue(SceneBuilder.IsStarterRoad(m.x - 1, row), "road leaves the tunnel mouth");
            Assert.IsTrue(SceneBuilder.IsStarterRoad(m.x + ProjectSetup.MountainSize, row), "road enters the mountain on the other side");
            for (int x = m.x; x < m.x + ProjectSetup.MountainSize; x++)
            for (int y = m.y; y < m.y + ProjectSetup.MountainSize; y++)
                Assert.IsFalse(SceneBuilder.IsStarterRoad(x, y), $"no road tile under the mountain at {x},{y}");
        }
    }
}
