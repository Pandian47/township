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
    /// <summary>v0.44.3: buying land needs coins, tools and population; coins and tools are spent, population never.</summary>
    public sealed class LandRequirementsFlowTests
    {
        private string _saveDir;

        [SetUp]
        public void SetUp()
        {
            if (GameRoot.Current != null) Object.DestroyImmediate(GameRoot.Current.gameObject);
            _saveDir = Path.Combine(Path.GetTempPath(), "TownBuilderLandReqTests", System.Guid.NewGuid().ToString("N"));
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
        public IEnumerator Tools_AreNeededAndSpent_PopulationOnlyChecked()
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
            scene.Progress.AddXp(10_000);
            scene.Wallet.AddCoins(100_000);
            var plots = land.PlotsForSale().Take(2).ToList();

            // Plot 1 needs tools; plot 2 more people than the town has.
            var offers = land.Offers.ToDictionary(p => p.Key, p => p.Value);
            offers[plots[0]] = new ExpansionRequirement(500, 30, 1, 2, 1);
            offers[plots[1]] = new ExpansionRequirement(10, 5_000, 0, 0, 0);
            land.RestoreOffers(offers, land.Expansions);

            Assert.IsFalse(controller.TryBuy(plots[0]), "no tools yet");
            scene.Inventory.TryAdd("axe", 1);
            scene.Inventory.TryAdd("shovel", 2);
            Assert.IsFalse(controller.TryBuy(plots[0]), "still no saw");
            Assert.AreEqual(1, scene.Inventory.Count("axe"), "nothing spent on a failed try");
            scene.Inventory.TryAdd("saw", 1);
            long coins = scene.Wallet.Coins;
            int people = scene.Population.Current;
            Assert.IsTrue(controller.TryBuy(plots[0]));
            Assert.AreEqual(coins - 500, scene.Wallet.Coins);
            Assert.AreEqual(0, scene.Inventory.Count("axe") + scene.Inventory.Count("shovel") + scene.Inventory.Count("saw"), "tools spent");
            Assert.AreEqual(people, scene.Population.Current, "population is never spent");
            Assert.IsFalse(controller.TryBuy(plots[0]), "can not buy twice");

            Assert.IsFalse(controller.HasPopulation(plots[1]));
            Assert.IsFalse(controller.TryBuy(plots[1]), "not enough people");
            Assert.IsTrue(land.IsForSale(plots[1]));
            yield return null;
        }
    }
}
