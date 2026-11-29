using System.Collections;
using System.IO;
using System.Linq;
using NUnit.Framework;
using TownBuilder.Domain;
using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.TestTools;

namespace TownBuilder.Tests
{
    /// <summary>v0.43.4: dashed plot outlines show while a building is placed or moved (edit mode), and hide afterwards.</summary>
    public sealed class PlotGridFlowTests
    {
        private string _saveDir;

        [SetUp]
        public void SetUp()
        {
            if (GameRoot.Current != null) Object.DestroyImmediate(GameRoot.Current.gameObject);
            _saveDir = Path.Combine(Path.GetTempPath(), "TownBuilderPlotGridTests", System.Guid.NewGuid().ToString("N"));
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
        public IEnumerator PlacingABuilding_ShowsThePlotOutlines_CancellingHidesThem()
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
            var land = Object.FindAnyObjectByType<LandController>();
            Assert.AreEqual(3, land.Land.PlotSize, "3 × 3 plots");
            Assert.IsFalse(land.PlotGridVisible, "hidden normally");

            GameRoot.Current.Context.Content.TryGetBuilding("tree", out var tree);
            scene.Wallet.AddCoins(1_000);
            Assert.IsTrue(scene.Placement.BeginPlacement(tree));
            yield return null;
            Assert.IsTrue(land.PlotGridVisible, "shown in edit mode");
            var start = land.Land.PlotOrigin(land.Land.StartMin);
            Assert.IsFalse(land.PlotGridHasTile(new GridCoord(start.X + 3, start.Y + 3)), "no lines on a plot border inside owned land");
            Assert.IsTrue(land.PlotGridHasTile(land.Land.PlotOrigin(land.Land.PlotsForSale().First())), "land for sale is outlined");
            Assert.IsFalse(land.PlotGridHasTile(new GridCoord(1, 1)), "the fixed railway side is not");

            scene.Placement.Cancel();
            yield return null;
            Assert.IsFalse(land.PlotGridVisible, "hidden again");
        }
    }
}
