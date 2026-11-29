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
    /// <summary>Milestone 5 step 4: land expansion end to end.</summary>
    public sealed class LandFlowTests
    {
        private string _saveDir;

        [SetUp]
        public void SetUp()
        {
            if (GameRoot.Current != null) Object.DestroyImmediate(GameRoot.Current.gameObject);
            _saveDir = Path.Combine(Path.GetTempPath(), "TownBuilderLandTests", System.Guid.NewGuid().ToString("N"));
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
        public IEnumerator NewTown_OwnsStartArea_WithSignsAroundIt()
        {
            yield return LoadTown();
            var scene = Object.FindAnyObjectByType<TownSceneController>();
            var land = scene.Land;
            var content = GameRoot.Current.Context.Content;
            int startPlots = (content.LandStartMax.x - content.LandStartMin.x + 1) * (content.LandStartMax.y - content.LandStartMin.y + 1);
            Assert.AreEqual(startPlots, land.Owned.Count);
            Assert.IsTrue(scene.Town.Buildings.Where(b => content.TryGetBuilding(b.DefinitionId, out var d) && d.Movable)
                .All(b => land.IsCellUnlocked(b.Origin)), "starter buildings stand on owned land (the station is a landmark by the railway)");
            Assert.AreEqual(land.PlotsForSale().Count(), scene.LandController.SignCount, "one sign per plot for sale");
        }

        [UnityTest]
        public IEnumerator BuyingLand_NeedsLevelCoinsAndMaterials_ThenAllowsBuilding_AndIsSaved()
        {
            yield return LoadTown();
            var scene = Object.FindAnyObjectByType<TownSceneController>();
            var land = scene.Land;
            var controller = scene.LandController;
            var content = GameRoot.Current.Context.Content;
            var plot = land.PlotsForSale().First();
            var cell = land.PlotOrigin(plot);
            content.TryGetBuilding("cottage", out var cottage);

            Assert.AreEqual(PlacementResult.LockedLand, scene.Town.CanPlace(cell, cottage.FootprintSize));
            Assert.IsFalse(controller.TryBuy(plot), "level too low");

            // v0.44.3: the price was frozen when the plot was first offered (level 1); levelling up doesn't raise it.
            var price = controller.RequirementFor(plot);
            Assert.AreEqual(content.LandExpansion.ToTable().For(1), price);
            scene.Progress.AddXp(10_000);
            Assert.AreEqual(price, controller.RequirementFor(plot), "same price after levelling up");

            scene.Wallet.AddCoins(10_000);
            foreach (var (id, amount) in price.Tools()) scene.Inventory.TryAdd(id, amount);
            long coins = scene.Wallet.Coins;
            int people = scene.Population.Current;
            Assert.IsTrue(controller.TryBuy(plot));
            Assert.AreEqual(coins - price.Coins, scene.Wallet.Coins, "coins paid once");
            Assert.AreEqual(people, scene.Population.Current, "population is never spent");
            Assert.AreEqual(1, land.Expansions);

            // v0.43.8: bought land is cleared first: not usable yet, a timer frozen at purchase.
            Assert.IsFalse(land.IsOwned(plot));
            Assert.IsTrue(land.TryGetClearing(plot, out var clearing));
            Assert.AreEqual(PlotState.ClearingInProgress, land.StateOf(plot, controller.NowUnixMs));
            Assert.Greater(clearing.DurationMs, 0);
            Assert.AreEqual(PlacementResult.LockedLand, scene.Town.CanPlace(cell, cottage.FootprintSize), "nothing on land being cleared");
            Assert.IsFalse(controller.TryBuy(plot), "can't buy it twice");
            Assert.AreEqual(land.PlotsForSale().Count(), controller.SignCount, "signs updated");
            Assert.IsTrue(scene.Tasks.Board.Completed.Contains("guide_buy_land") ||
                          scene.Tasks.Board.Slots.Any(t => t != null && t.Spec.Id == "guide_buy_land" && t.IsComplete) ||
                          scene.Tasks.Board.Slots.All(t => t == null || t.Spec.Id != "guide_buy_land"),
                "buy-land task counted when it was on the board");

            // Restart: still being cleared, same frozen timer.
            scene.SaveNow();
            Object.DestroyImmediate(GameRoot.Current.gameObject);
            yield return null;
            SceneManager.LoadScene(SceneNames.MainMenu);
            float end = Time.realtimeSinceStartup + 5f;
            while (GameRoot.Current == null && Time.realtimeSinceStartup < end) yield return null;
            Assert.IsTrue(GameRoot.Current.Context.ContinueGame().Succeeded);
            yield return LoadTown();
            scene = Object.FindAnyObjectByType<TownSceneController>();
            controller = scene.LandController;
            Assert.IsTrue(scene.Land.TryGetClearing(plot, out var restored), "clearing survives a restart");
            Assert.AreEqual(clearing.StartUnixMs, restored.StartUnixMs);
            Assert.AreEqual(clearing.DurationMs, restored.DurationMs);

            // Finish with gems: owned, XP once, buildable.
            long xp = scene.Progress.Xp;
            scene.Wallet.AddGems(controller.GemCostToFinish(plot));
            Assert.IsTrue(controller.FinishWithGems(plot));
            Assert.IsTrue(scene.Land.IsOwned(plot));
            Assert.Greater(scene.Progress.Xp, xp - 1, "XP for clearing (or a level-up)");
            Assert.IsFalse(controller.FinishWithGems(plot), "only once");
            Assert.AreEqual(PlacementResult.Valid, scene.Town.CanPlace(cell, cottage.FootprintSize), "can build on the cleared land");
        }

        [UnityTest]
        public IEnumerator OldSave_WithBuildingOutsideStartArea_KeepsThatLand()
        {
            // A save from before land existed: a cottage near the map corner, no land data.
            var save = NewGameFactory.Create(0, 1500, 20);
            save.buildings.Add(new BuildingSaveData { instanceId = "old_cottage", definitionId = "cottage", x = 1, y = 1 });
            var store = new JsonSaveStore(_saveDir);
            store.Save(save);

            SceneManager.LoadScene(SceneNames.MainMenu);
            float end = Time.realtimeSinceStartup + 5f;
            while (GameRoot.Current == null && Time.realtimeSinceStartup < end) yield return null;
            Assert.IsTrue(GameRoot.Current.Context.ContinueGame().Succeeded);
            yield return LoadTown();
            var scene = Object.FindAnyObjectByType<TownSceneController>();

            Assert.IsTrue(scene.Town.TryGet("old_cottage", out _), "the old building is still there");
            Assert.IsTrue(scene.Land.IsCellUnlocked(new GridCoord(1, 1)), "and its land is owned");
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
