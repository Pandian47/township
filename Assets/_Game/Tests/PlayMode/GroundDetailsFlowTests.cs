using System.Collections;
using System.IO;
using System.Linq;
using NUnit.Framework;
using TownBuilder.Domain;
using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.TestTools;
using UnityEngine.Tilemaps;

namespace TownBuilder.Tests
{
    /// <summary>v0.43.2: the grass pattern on the ground and the details scattered over it.</summary>
    public sealed class GroundDetailsFlowTests
    {
        private string _saveDir;

        [SetUp]
        public void SetUp()
        {
            if (GameRoot.Current != null) Object.DestroyImmediate(GameRoot.Current.gameObject);
            _saveDir = Path.Combine(Path.GetTempPath(), "TownBuilderGroundTests", System.Guid.NewGuid().ToString("N"));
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
        public IEnumerator GroundIsTheGrassPattern_AndDetailsOnlyShowOnEmptyGrass()
        {
            yield return LoadTown();
            var scene = Object.FindAnyObjectByType<TownSceneController>();
            var grid = Object.FindAnyObjectByType<IsoGrid>();
            var ground = grid.GetComponentsInChildren<Tilemap>().First(t => t.name == "GroundTilemap");
            Assert.IsInstanceOf<PatternTile>(ground.GetTile(new Vector3Int(2, 2, 0)), "grass is drawn with the flowing pattern");

            var details = Object.FindAnyObjectByType<GroundDetails>();
            Assert.NotNull(details);
            yield return new WaitForSecondsRealtime(0.7f); // built and checked
            Assert.Greater(details.Count, 100, "plenty scattered over the map");
            Assert.Greater(details.VisibleCount, 50);
            foreach (var (cell, _, visible) in details.All())
            {
                if (!visible) continue;
                Assert.IsFalse(scene.StreetLife.IsRoad(cell), $"detail on the road at {cell}");
                Assert.IsFalse(scene.Town.TryGetAt(cell, out _), $"detail under a building at {cell}");
            }
        }

        [UnityTest]
        public IEnumerator BuildingOnADetail_HidesIt_MovingAwayShowsItAgain()
        {
            yield return LoadTown();
            var scene = Object.FindAnyObjectByType<TownSceneController>();
            var details = Object.FindAnyObjectByType<GroundDetails>();
            yield return new WaitForSecondsRealtime(0.7f);
            // A visible detail on a free cell: put a building there (straight into the town's rules).
            var spot = details.All().FirstOrDefault(d => d.visible && scene.Town.CanPlace(d.cell, new GridCoord(1, 1)) == PlacementResult.Valid);
            Assume.That(spot.visible, "a free cell with a detail");
            Assert.AreEqual(PlacementResult.Valid, scene.Town.TryAdd("detail-test", "tree", spot.cell, new GridCoord(1, 1), out _));
            details.Refresh();
            Assert.IsFalse(details.All().First(d => d.cell.Equals(spot.cell)).visible, "hidden under the building");

            scene.Town.Remove("detail-test");
            details.Refresh();
            Assert.IsTrue(details.All().First(d => d.cell.Equals(spot.cell)).visible, "back once the cell is empty");
        }

        private static IEnumerator LoadTown()
        {
            SceneManager.LoadScene(SceneNames.Town);
            float end = Time.realtimeSinceStartup + 5f;
            while (Time.realtimeSinceStartup < end)
            {
                var c = Object.FindAnyObjectByType<TownSceneController>();
                if (c != null && c.IsReady) yield break;
                yield return null;
            }

            Assert.Fail("Town scene did not initialise");
        }
    }
}
