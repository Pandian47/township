using System.Collections;
using System.IO;
using NUnit.Framework;
using TownBuilder.Domain;
using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.TestTools;

namespace TownBuilder.Tests
{
    /// <summary>v0.45.6: people, vehicles and the dog on the street are not hidden by the buildings they walk in front of.</summary>
    public sealed class StreetDepthFlowTests
    {
        private string _saveDir;

        [SetUp]
        public void SetUp()
        {
            if (GameRoot.Current != null) Object.DestroyImmediate(GameRoot.Current.gameObject);
            _saveDir = Path.Combine(Path.GetTempPath(), "TownBuilderStreetDepthTests", System.Guid.NewGuid().ToString("N"));
            GameRoot.SaveDirectoryOverride = _saveDir;
        }

        [TearDown]
        public void TearDown()
        {
            if (GameRoot.Current != null) Object.DestroyImmediate(GameRoot.Current.gameObject);
            GameRoot.SaveDirectoryOverride = null;
            if (Directory.Exists(_saveDir)) Directory.Delete(_saveDir, true);
        }

        [UnityTest]
        public IEnumerator WalkersInFrontOfTheStartingHome_AreDrawnOverIt()
        {
            SceneManager.LoadScene(SceneNames.Town);
            float end = Time.realtimeSinceStartup + 5f;
            TownSceneController scene = null;
            while (Time.realtimeSinceStartup < end && (scene == null || !scene.IsReady))
            {
                scene = Object.FindAnyObjectByType<TownSceneController>();
                yield return null;
            }

            Assert.IsTrue(scene != null && scene.IsReady, "town loads");
            var street = Object.FindAnyObjectByType<StreetLife>();
            var grid = Object.FindAnyObjectByType<IsoGrid>();
            yield return null;
            yield return null;

            Vector3 World(float x, float y)
            {
                Vector2 p = (Vector2)grid.FootprintAnchorWorld(new GridCoord(0, 0)) + grid.AxisX * x + grid.AxisY * y;
                return new Vector3(p.x, p.y, 0f);
            }

            var g = street.GridPoint(World(13.9f, 16.6f));
            Assert.AreEqual(13.9f, g.x, 0.01f, "world to grid");
            Assert.AreEqual(16.6f, g.y, 0.01f);
            // Sorting height (x + y) a walker gets: their own, lowered below the front corner of buildings they stand in front of.
            float SortedUp(float x, float y) => x + y - street.SortLiftAt(World(x, y)) / Mathf.Abs(grid.AxisX.y);

            Assert.Less(SortedUp(13.9f, 16.6f), 30f, "on the street in front of the starting Cottage (1 x 1 since v0.45.59, front corner 13 + 17): drawn over it");
            Assert.GreaterOrEqual(SortedUp(13.5f, 18.5f), 30f, "behind it: still behind it");

            // The owner's screenshot: someone on the field side of the main street, in front of the starting fields (row 17)
            // and behind the starting Dairy Shed across the road (front corner 21 + 13 = 34).
            int checkedSpots = 0;
            for (float x = 21.1f; x < 24f; x += 0.3f)
            {
                float corner = Mathf.Floor(x) + 17f;
                if (x + 16.86f <= corner) continue; // feet below the field's corner: already in front
                checkedSpots++;
                float up = SortedUp(x, 16.86f);
                Assert.Less(up, corner, $"walking in front of the field at x {x}: drawn over it");
                Assert.Greater(up, 34f, $"and still behind the Dairy Shed across the road (x {x})");
            }

            Assert.Greater(checkedSpots, 3);

            // Everyone moving is sorted for where they stand (their picture stays at their feet), and the dog too.
            foreach (var (pos, liftMilli, _) in street.AgentOrders())
                Assert.AreEqual(street.SortLiftAt(World(pos.x, pos.y)) * 1000f, liftMilli, 1.5f, $"walker at {pos}");
            var dog = Object.FindAnyObjectByType<StreetDog>();
            if (dog != null)
                Assert.AreEqual(street.OrderAt(dog.transform.position), dog.GetComponent<SpriteRenderer>().sortingOrder, "the dog too");
        }

        [UnityTest]
        public IEnumerator Tunnel_JoinsTheRoad_AndWhoeverIsInsideIsSortedBehindTheMountain()
        {
            SceneManager.LoadScene(SceneNames.Town);
            float end = Time.realtimeSinceStartup + 5f;
            TownSceneController scene = null;
            while (Time.realtimeSinceStartup < end && (scene == null || !scene.IsReady))
            {
                scene = Object.FindAnyObjectByType<TownSceneController>();
                yield return null;
            }

            Assert.IsTrue(scene != null && scene.IsReady, "town loads");
            var street = Object.FindAnyObjectByType<StreetLife>();
            var mountain = System.Linq.Enumerable.First(scene.Town.Buildings, b => b.DefinitionId == "rail_mountain");
            int row = mountain.Origin.Y + 1;
            for (int x = mountain.Origin.X - 1; x <= mountain.Origin.X + 3; x++)
                Assert.IsTrue(street.IsWalkable(new GridCoord(x, row)), $"the road runs through the tunnel at {x},{row}");

            // Let them walk a while: inside the mountain nobody is lifted in front of it (the normal sort puts them behind its
            // picture: seen through the bridge's opening, hidden by the rock).
            var rect = new GridRect(mountain.Origin.X, mountain.Origin.Y, mountain.Size.X, mountain.Size.Y);
            for (int step = 0; step < 300; step++)
            {
                street.Step(0.1f);
                foreach (var (pos, lifted) in street.AgentLift())
                    if (IsoDepth.Inside(pos.x, pos.y, rect))
                        Assert.IsFalse(lifted, $"walker at {pos}: inside the mountain, sorted behind it");
            }

            yield return null;
        }
    }
}
