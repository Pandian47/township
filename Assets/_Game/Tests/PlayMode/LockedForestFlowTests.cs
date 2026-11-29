using System.Collections;
using System.IO;
using NUnit.Framework;
using TownBuilder.Domain;
using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.TestTools;

namespace TownBuilder.Tests
{
    /// <summary>v0.43.6: forest covers land not bought yet and clears when a plot is bought.</summary>
    public sealed class LockedForestFlowTests
    {
        private string _saveDir;

        [SetUp]
        public void SetUp()
        {
            if (GameRoot.Current != null) Object.DestroyImmediate(GameRoot.Current.gameObject);
            _saveDir = Path.Combine(Path.GetTempPath(), "TownBuilderForestTests", System.Guid.NewGuid().ToString("N"));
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
        public IEnumerator Forest_OnLockedLandOnly_BuyingAPlotClearsIt()
        {
            SceneManager.LoadScene(SceneNames.Town);
            float end = Time.realtimeSinceStartup + 5f;
            TownSceneController scene = null;
            while (Time.realtimeSinceStartup < end && (scene == null || !scene.IsReady))
            {
                scene = Object.FindAnyObjectByType<TownSceneController>();
                yield return null;
            }

            Assert.IsTrue(scene != null && scene.IsReady, "Town scene did not initialise");
            yield return null;
            var forest = Object.FindAnyObjectByType<LockedForest>();
            var landController = Object.FindAnyObjectByType<LandController>();
            var land = landController.Land;
            Assert.Greater(forest.VisibleCount, 300, "plenty of forest on the locked land");

            // Nothing grows on land already owned.
            var b = land.Bounds;
            for (int x = b.MinX; x < b.MaxX; x++)
            for (int y = b.MinY; y < b.MaxY; y++)
                if (land.IsCellUnlocked(new GridCoord(x, y)))
                    Assert.IsFalse(forest.HasForestAt(new GridCoord(x, y)), $"forest on owned cell {x},{y}");

            // v0.44.1: no plot on the railway side is for sale (no signs there).
            foreach (var p in land.PlotsForSale()) Assert.IsFalse(land.IsReserved(p), $"{p} is reserved but for sale");
            Assert.IsFalse(land.IsForSale(land.PlotOf(new GridCoord(10, 18))), "the station's plot");

            // Buy a plot for sale that has forest on it: its forest goes.
            PlotCoord plot = default;
            bool found = false;
            foreach (var p in land.PlotsForSale())
            {
                var o = land.PlotOrigin(p);
                for (int dx = 0; dx < land.PlotSize && !found; dx++)
                for (int dy = 0; dy < land.PlotSize && !found; dy++)
                    if (forest.HasForestAt(new GridCoord(o.X + dx, o.Y + dy))) { plot = p; found = true; }
                if (found) break;
            }

            Assert.IsTrue(found, "a plot for sale with trees on it");
            Assert.IsTrue(land.Buy(plot));
            var origin = land.PlotOrigin(plot);
            for (int dx = 0; dx < land.PlotSize; dx++)
            for (int dy = 0; dy < land.PlotSize; dy++)
                Assert.IsFalse(forest.HasForestAt(new GridCoord(origin.X + dx, origin.Y + dy)), "cleared once bought");
        }
    }
}
