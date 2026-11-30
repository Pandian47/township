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
    /// <summary>v0.43.8: bought land is cleared by a building site with its own countdown; several at once; finish with gems.</summary>
    public sealed class LandClearingFlowTests
    {
        private string _saveDir;

        [SetUp]
        public void SetUp()
        {
            if (GameRoot.Current != null) Object.DestroyImmediate(GameRoot.Current.gameObject);
            _saveDir = Path.Combine(Path.GetTempPath(), "TownBuilderClearingTests", System.Guid.NewGuid().ToString("N"));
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
        public IEnumerator TwoPlots_ClearAtOnce_WithSitesAndTimers_FinishWithGems()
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
            var controller = scene.LandController;
            var land = scene.Land;
            var sites = Object.FindAnyObjectByType<LandClearingSites>();
            var timers = Object.FindAnyObjectByType<ClearingTimerLayer>();
            var forest = Object.FindAnyObjectByType<LockedForest>();
            Assert.NotNull(sites);
            Assert.NotNull(timers);

            scene.Progress.AddXp(10_000);
            scene.Wallet.AddCoins(100_000);
            var plots = land.PlotsForSale().Take(2).ToList();
            foreach (var plot in plots)
            {
                foreach (var (id, amount) in controller.RequirementFor(plot).Tools()) scene.Inventory.TryAdd(id, amount);
                Assert.IsTrue(controller.TryBuy(plot));
            }

            yield return null;
            yield return null;
            Assert.AreEqual(2, land.Clearings.Count, "both clearing at once");
            Assert.AreEqual(2, sites.ActiveSites);
            Assert.AreEqual(2, timers.Count, "a bar for each");
            foreach (var plot in plots)
            {
                Assert.IsTrue(sites.HasSite(plot));
                StringAssert.IsMatch("^[0-9]+[DHMS]", timers.TextFor(plot));
                Assert.That(timers.FillFor(plot), Is.InRange(0f, 0.05f), "just started");
                var o = land.PlotOrigin(plot);
                Assert.IsFalse(forest.HasForestAt(new GridCoord(o.X + 1, o.Y + 1)), "the site replaces the forest");
            }

            // Levelling up later does not change a running clearing.
            land.TryGetClearing(plots[0], out var first);
            long duration = first.DurationMs;
            scene.Progress.AddXp(1_000_000);
            land.TryGetClearing(plots[0], out var again);
            Assert.AreEqual(duration, again.DurationMs);

            // Finish one with gems: its site and bar go, the other keeps going.
            scene.Wallet.AddGems(controller.GemCostToFinish(plots[0]));
            Assert.IsTrue(controller.FinishWithGems(plots[0]));
            yield return null;
            Assert.IsTrue(land.IsOwned(plots[0]));
            Assert.IsFalse(sites.HasSite(plots[0]));
            Assert.Greater(sites.ActivePuffs, 0, "a puff of dust as it clears");
            Assert.AreEqual(1, timers.Count);
            Assert.IsTrue(sites.HasSite(plots[1]));

            // Not enough gems: nothing happens.
            long gems = scene.Wallet.Gems;
            scene.Wallet.TrySpendGems(gems);
            Assert.IsFalse(controller.FinishWithGems(plots[1]));
            Assert.IsTrue(land.IsClearing(plots[1]));

            // v0.45.2: when the time is up the land is NOT handed over by itself: a "!" bubble waits for a tap.
            long now = controller.NowUnixMs;
            land.RestoreClearings(new[] { new LandClearing(plots[1], PlotDifficulty.Easy, 1, 1_000, now - 5_000) });
            float wait = Time.realtimeSinceStartup + 1.5f;
            while (Time.realtimeSinceStartup < wait) yield return null; // the controller checks twice a second
            Assert.IsTrue(land.IsClearing(plots[1]), "still waiting: not cleared automatically");
            Assert.IsFalse(land.IsOwned(plots[1]));
            Assert.IsTrue(controller.IsReadyToCollect(plots[1]));
            Assert.IsTrue(sites.HasSite(plots[1]), "the site stays until tapped");
            Assert.IsTrue(timers.ShowsReady(plots[1]), "the bar gives way to the ! bubble");

            long xp = scene.Progress.Xp;
            timers.TapBubble(plots[1]);
            yield return null;
            Assert.IsTrue(land.IsOwned(plots[1]), "tapping hands it over");
            Assert.IsFalse(sites.HasSite(plots[1]));
            Assert.Greater(sites.ActivePuffs, 0, "dust as it clears");
            Assert.AreEqual(0, timers.Count);
            Assert.GreaterOrEqual(scene.Progress.Xp, xp, "clearing XP");
            Assert.IsFalse(controller.Collect(plots[1]), "only once");
        }
    }
}
