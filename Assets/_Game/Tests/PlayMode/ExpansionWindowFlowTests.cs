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
    /// <summary>v0.44.4: the Expansion Conditions window: cards per requirement, BUY for missing tools, EXPAND.</summary>
    public sealed class ExpansionWindowFlowTests
    {
        private string _saveDir;

        [SetUp]
        public void SetUp()
        {
            if (GameRoot.Current != null) Object.DestroyImmediate(GameRoot.Current.gameObject);
            _saveDir = Path.Combine(Path.GetTempPath(), "TownBuilderExpansionTests", System.Guid.NewGuid().ToString("N"));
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
        public IEnumerator Cards_FollowTheRequirement_BuyTools_ThenExpand()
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
            var land = scene.Land;
            var panel = Object.FindAnyObjectByType<LandPanel>(FindObjectsInactive.Include);
            Assert.NotNull(panel);
            scene.Progress.AddXp(10_000);
            var plots = land.PlotsForSale().Take(2).ToList();
            var offers = land.Offers.ToDictionary(p => p.Key, p => p.Value);
            offers[plots[0]] = new ExpansionRequirement(30, 20, 0, 0, 0);       // early land: coins + people only
            offers[plots[1]] = new ExpansionRequirement(500, 25, 2, 1, 3);      // later land: tools too
            land.RestoreOffers(offers, land.Expansions);

            // Early land: two cards, a narrow window.
            panel.ShowFor(plots[0]);
            yield return null;
            Assert.IsTrue(panel.IsOpen);
            CollectionAssert.AreEqual(new[] { "coins", "population" }, panel.Cards.Select(c => c.Key));
            float narrow = panel.FrameWidth;

            // Later land: five cards, wider; saws missing → BUY on the saw card only, never on people.
            panel.ShowFor(plots[1]);
            yield return null;
            CollectionAssert.AreEqual(new[] { "coins", "axe", "shovel", "saw", "population" }, panel.Cards.Select(c => c.Key));
            Assert.Greater(panel.FrameWidth, narrow, "the window grows with its cards");
            Assert.IsFalse(panel.ExpandInteractable, "tools missing");
            var saw = panel.Cards.First(c => c.Key == "saw");
            Assert.IsFalse(saw.Satisfied);
            Assert.IsTrue(saw.CanBuy);
            Assert.IsFalse(panel.Cards.First(c => c.Key == "population").CanBuy, "people can't be bought");
            StringAssert.Contains("0", saw.AmountLabel);

            // Buy exactly the missing saws with gems (3 x the saw's price), and the other tools.
            var sawDef = scene.LandController.Tool("saw");
            scene.Wallet.AddGems(1_000);
            long gems = scene.Wallet.Gems;
            panel.BuyNow("saw");
            Assert.AreEqual(3, scene.Inventory.Count("saw"), "exactly the missing ones");
            Assert.AreEqual(gems - 3L * sawDef.GemPrice, scene.Wallet.Gems);
            panel.BuyNow("saw");
            Assert.AreEqual(3, scene.Inventory.Count("saw"), "nothing more once enough");
            panel.BuyNow("axe");
            panel.BuyNow("shovel");
            Assert.IsTrue(panel.Cards.All(c => c.Satisfied), "every card ticked");
            Assert.IsTrue(panel.ExpandInteractable);

            // EXPAND: paid once, window closes, clearing starts.
            scene.Wallet.AddCoins(1_000);
            long coins = scene.Wallet.Coins;
            panel.ClickExpand();
            yield return null;
            Assert.IsFalse(panel.IsOpen);
            Assert.IsTrue(land.IsClearing(plots[1]));
            Assert.AreEqual(coins - 500, scene.Wallet.Coins);
            Assert.AreEqual(0, scene.Inventory.Count("saw") + scene.Inventory.Count("axe") + scene.Inventory.Count("shovel"));
        }
    }
}
