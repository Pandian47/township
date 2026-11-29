using System.Linq;
using NUnit.Framework;
using TownBuilder.Domain;
using UnityEditor;

namespace TownBuilder.Tests
{
    /// <summary>v0.44.2: axe, shovel and saw (land expansion tools): items, icons, gem prices and where they come from.</summary>
    public sealed class ExpansionToolsTests
    {
        private static GameContent Content() => AssetDatabase.LoadAssetAtPath<GameContent>(TownBuilder.EditorTools.ProjectSetup.ContentPath);

        private static MaterialDefinition Tool(GameContent content, string id)
        {
            Assert.IsTrue(content.TryGetItem(id, out var item), $"{id} missing");
            var m = item as MaterialDefinition;
            Assert.NotNull(m, $"{id} is a material (barn, train, truck)");
            return m;
        }

        [Test]
        public void Tools_AreMaterialsWithIconsAndGemPrices()
        {
            var content = Content();
            foreach (var id in new[] { "axe", "shovel", "saw" })
            {
                var t = Tool(content, id);
                Assert.IsTrue(t.IsExpansionTool, id);
                Assert.NotNull(t.Icon, $"{id} icon");
                Assert.Greater(t.GemPrice, 0, $"{id} can be bought with gems");
                Assert.IsTrue(content.Materials.Contains(t), $"{id} is in the train and truck material pool");
            }

            Assert.IsFalse(Tool(content, "planks").IsExpansionTool);
            Assert.AreEqual(0, Tool(content, "planks").GemPrice);
        }

        [Test]
        public void GemCost_IsPricePerMissingTool()
        {
            var saw = Tool(Content(), "saw");
            Assert.AreEqual(saw.GemPrice * 3L, MaterialReward.GemCost(saw, 3));
            Assert.AreEqual(0, MaterialReward.GemCost(saw, 0), "nothing missing, nothing to pay");
            Assert.AreEqual(0, MaterialReward.GemCost(Tool(Content(), "planks"), 2), "not for sale for gems");
        }

        [Test]
        public void Rewards_GoToTheBarn_OrCoinsWhenItIsFull()
        {
            var axe = Tool(Content(), "axe");
            var wallet = new Wallet(0, 0);
            var barn = new Inventory(5);
            StringAssert.StartsWith("+2 Axe", MaterialReward.Give(axe, 2, barn, wallet));
            Assert.AreEqual(2, barn.Count("axe"));
            barn.TryAdd("wheat", 3);
            StringAssert.StartsWith("barn full", MaterialReward.Give(axe, 1, barn, wallet));
            Assert.AreEqual(axe.SellPrice * 2L, wallet.Coins, "twice its price instead");
        }

        [Test]
        public void Tools_AreGivenByDailyEventsAndChests()
        {
            var content = Content();
            Assert.IsTrue(content.DailyRewards.Any(d => d.material != null && d.material.IsExpansionTool), "daily calendar");
            Assert.IsTrue(content.WeekendEvents.Where(e => e != null).All(e => e.Milestones.Any(m => m.material != null && m.material.IsExpansionTool)),
                "every weekend event");
            Assert.IsTrue(content.Collections.Where(c => c != null).All(c => c.RewardMaterial != null && c.RewardMaterial.IsExpansionTool),
                "every collection chest");
        }
    }
}
