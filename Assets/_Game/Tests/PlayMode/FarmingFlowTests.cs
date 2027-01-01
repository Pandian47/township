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
    /// <summary>Farming end to end in the real Town scene, with a manual clock to skip growth time.</summary>
    public sealed class FarmingFlowTests
    {
        private string _saveDir;
        private ManualClock _clock;

        [SetUp]
        public void SetUp()
        {
            if (GameRoot.Current != null) Object.DestroyImmediate(GameRoot.Current.gameObject);
            _saveDir = Path.Combine(Path.GetTempPath(), "TownBuilderFarmTests", System.Guid.NewGuid().ToString("N"));
            _clock = new ManualClock(1_700_000_000_000);
            GameRoot.SaveDirectoryOverride = _saveDir;
            GameRoot.ClockOverride = _clock;
        }

        [TearDown]
        public void TearDown()
        {
            if (GameRoot.Current != null) Object.DestroyImmediate(GameRoot.Current.gameObject);
            GameRoot.SaveDirectoryOverride = null;
            GameRoot.ClockOverride = null;
            if (Directory.Exists(_saveDir)) Directory.Delete(_saveDir, true);
        }

        [UnityTest]
        public IEnumerator NewTown_HasStarterFields_AndBarnCapacity()
        {
            yield return LoadTown();
            var scene = Object.FindAnyObjectByType<TownSceneController>();
            var content = GameRoot.Current.Context.Content;

            int fields = scene.Town.Buildings.Count(b => b.DefinitionId == "field");
            Assert.GreaterOrEqual(fields, 1, "New towns should start with fields");
            Assert.IsTrue(content.TryGetBuilding("barn", out var barn));
            Assert.AreEqual(1, scene.Town.CountOf("barn"), "every town starts with its Barn");
            Assert.IsTrue(content.TryGetBuilding("silo", out var silo));
            Assert.AreEqual(1, scene.Town.CountOf("silo"), "v0.45.54: and its Silo");
            Assert.AreEqual(content.BaseStorageCapacity + barn.StorageCapacityBonus, scene.Inventory.Capacity, "the Barn capacity counts from the start");
            Assert.AreEqual(content.BaseSiloCapacity + silo.StorageCapacityBonus, scene.Inventory.SiloCapacity, "v0.45.55: so does the Silo's");
        }

        [UnityTest]
        public IEnumerator TappingAField_PicksThatField_NotTheOneInFront()
        {
            yield return LoadTown();
            var scene = Object.FindAnyObjectByType<TownSceneController>();
            var town = scene.Town;
            var size = new GridCoord(1, 1);
            // Two fields one behind the other (the back one is one row further up the screen).
            GridCoord front = default;
            bool found = false;
            for (int x = 0; x < 60 && !found; x++)
            for (int y = 0; y < 60 && !found; y++)
            {
                var o = new GridCoord(x, y);
                if (town.CanPlace(o, size) == PlacementResult.Valid && town.CanPlace(new GridCoord(x + 1, y + 1), size) == PlacementResult.Valid)
                {
                    front = o;
                    found = true;
                }
            }

            Assert.IsTrue(found, "room for two fields");
            Assert.AreEqual(PlacementResult.Valid, town.TryAdd("front", "field", front, size, out _));
            Assert.AreEqual(PlacementResult.Valid, town.TryAdd("back", "field", new GridCoord(front.X + 1, front.Y + 1), size, out _));
            yield return null;

            foreach (var (id, origin) in new[] { ("front", front), ("back", new GridCoord(front.X + 1, front.Y + 1)) })
            {
                var centre = (Vector2)scene.Grid.CellCenterWorld(origin);
                var cam = Camera.main;
                // The middle of the field, and points near its front and back corners.
                foreach (float dy in new[] { 0f, -0.15f, 0.15f })
                {
                    var screen = (Vector2)cam.WorldToScreenPoint(new Vector3(centre.x, centre.y + dy, 0f));
                    Assert.IsTrue(scene.Placement.TryPickBuildingAt(screen, out var picked), $"{id} {dy}");
                    Assert.AreEqual(id, picked.InstanceId, $"a tap at {dy} from the middle of the {id} field picks it");
                }
            }
        }

        [UnityTest]
        public IEnumerator MovingAField_KeepsItsCropsOnTopOfTheSoil()
        {
            yield return LoadTown();
            var scene = Object.FindAnyObjectByType<TownSceneController>();
            GameRoot.Current.Context.Content.TryGetCrop("wheat", out var wheat);
            var fieldId = scene.Town.Buildings.First(b => b.DefinitionId == "field").InstanceId;
            Assert.AreEqual(PlantResult.Planted, scene.Farming.Plant(fieldId, wheat));
            yield return null;
            var view = Object.FindObjectsByType<BuildingView>().First(v => v.InstanceId == fieldId);
            var crop = view.transform.Find("Crop").GetComponent<SpriteRenderer>();
            Assert.AreEqual(view.SpriteRenderer.sortingOrder, crop.sortingOrder);

            scene.Placement.SelectBuilding(fieldId);
            Assert.IsTrue(scene.Placement.BeginMoveSelected());
            yield return null;
            Assert.Greater(view.SpriteRenderer.sortingOrder, 0, "the carried field is drawn in front of everything");
            Assert.AreEqual(view.SpriteRenderer.sortingOrder, crop.sortingOrder, "its crops are lifted with it, still in front of the soil");

            scene.Placement.Cancel();
            yield return new WaitForSecondsRealtime(1f); // put down
            Assert.AreEqual(0, view.SpriteRenderer.sortingOrder);
            Assert.AreEqual(0, crop.sortingOrder, "back down, the crops go back down too");
        }

        [UnityTest]
        public IEnumerator PlantGrowHarvest_FillsBarn_GivesXp_AndSurvivesRestart()
        {
            yield return LoadTown();
            var scene = Object.FindAnyObjectByType<TownSceneController>();
            var content = GameRoot.Current.Context.Content;
            content.TryGetCrop("wheat", out var wheat);
            var fieldId = scene.Town.Buildings.First(b => b.DefinitionId == "field").InstanceId;

            Assert.AreEqual(PlantResult.Planted, scene.Farming.Plant(fieldId, wheat));
            Assert.AreEqual(PlotStage.Growing, scene.Farming.GetStage(fieldId));
            Assert.IsFalse(scene.Farming.TryHarvest(fieldId), "cannot harvest while growing");

            // Save mid-growth, "close the app" for 5 minutes, reopen.
            scene.SaveNow();
            Object.DestroyImmediate(GameRoot.Current.gameObject);
            _clock.Advance(5 * 60 * 1000);
            yield return null;
            yield return TestTown.CloseAllScenes();
            SceneManager.LoadScene(SceneNames.Town); // like reopening the app: the town continues the save by itself
            yield return WaitForTown();
            Assert.AreEqual(LoadStatus.Loaded, GameRoot.Current.Context.LastLoadStatus, "the town continued the save");

            scene = Object.FindAnyObjectByType<TownSceneController>();
            Assert.AreEqual(PlotStage.Ready, scene.Farming.GetStage(fieldId), "crop kept growing while closed");

            long xpBefore = scene.Progress.Xp;
            Assert.IsTrue(scene.Farming.TryHarvest(fieldId));
            Assert.AreEqual(wheat.HarvestYield, scene.Inventory.Count("wheat"));
            Assert.AreEqual(xpBefore + wheat.HarvestXp, scene.Progress.Xp);
            Assert.AreEqual(PlotStage.Empty, scene.Farming.GetStage(fieldId));

            scene.SaveNow();
            var saved = GameRoot.Current.Context.SaveStore.Load().Data;
            Assert.AreEqual(wheat.HarvestYield, saved.inventory.Single(i => i.itemId == "wheat").amount);
            Assert.IsEmpty(saved.cropPlots);
        }

        [UnityTest]
        public IEnumerator FullBarn_BlocksHarvest_ButKeepsCrop()
        {
            yield return LoadTown();
            var scene = Object.FindAnyObjectByType<TownSceneController>();
            GameRoot.Current.Context.Content.TryGetCrop("wheat", out var wheat);
            var fieldId = scene.Town.Buildings.First(b => b.DefinitionId == "field").InstanceId;

            scene.Inventory.TryAdd("corn", scene.Inventory.SiloFreeSpace); // fill the silo (v0.45.55: crops are kept there)
            scene.Farming.Plant(fieldId, wheat);
            Assert.IsTrue(scene.Farming.FinishNow(fieldId));

            string message = null;
            scene.Farming.Notification += m => message = m;
            Assert.IsFalse(scene.Farming.TryHarvest(fieldId));
            StringAssert.Contains("Silo is full", message);
            Assert.AreEqual(PlotStage.Ready, scene.Farming.GetStage(fieldId));
        }

        [UnityTest]
        public IEnumerator Barn_IsADefaultBuilding_NotSold_NotRemovable_ButMovable()
        {
            yield return LoadTown();
            var scene = Object.FindAnyObjectByType<TownSceneController>();
            GameRoot.Current.Context.Content.TryGetBuilding("barn", out var barn);
            Assert.IsFalse(barn.ShowInShop, "no Barn card in the Town shop");
            Assert.IsFalse(barn.Removable);
            Assert.IsTrue(barn.Movable, "like the Town Hall it can still be moved");
            Assert.IsTrue(barn.OpensBarn);
            Assert.AreEqual(1, barn.MaxCount);

            scene.Wallet.AddCoins(5000);
            Assert.IsFalse(scene.Placement.BeginPlacement(barn), "a second Barn can not be built");
            string barnId = scene.Town.Buildings.Single(b => b.DefinitionId == "barn").InstanceId;
            Assert.IsTrue(scene.Construction.IsBuilt(barnId), "it is built from the start");
            scene.Placement.SelectBuilding(barnId);
            Assert.IsFalse(scene.Placement.RemoveSelected(), "the Barn can not be removed");
            Assert.AreEqual(1, scene.Town.CountOf("barn"));
        }

        [UnityTest]
        public IEnumerator Fields_CanNotBeRemoved_AndKeepTheirCrop()
        {
            yield return LoadTown();
            var scene = Object.FindAnyObjectByType<TownSceneController>();
            GameRoot.Current.Context.Content.TryGetCrop("wheat", out var wheat);
            GameRoot.Current.Context.Content.TryGetBuilding("field", out var fieldDef);
            Assert.IsFalse(fieldDef.Removable, "v0.45.7: fields stay");
            var fieldId = scene.Town.Buildings.First(b => b.DefinitionId == "field").InstanceId;
            scene.Farming.Plant(fieldId, wheat);

            scene.Placement.SelectBuilding(fieldId);
            Assert.IsFalse(scene.Placement.RemoveSelected(), "a field can not be removed");
            Assert.IsTrue(scene.Town.TryGet(fieldId, out _));
            Assert.IsTrue(scene.Farming.Plots.TryGetCrop(fieldId, out _), "its crop keeps growing");
        }

        [UnityTest]
        public IEnumerator Barn_SellCrops_ForCoins_AndExpand_Persists()
        {
            yield return LoadTown();
            var scene = Object.FindAnyObjectByType<TownSceneController>();
            var content = GameRoot.Current.Context.Content;
            content.TryGetCrop("wheat", out var wheat);

            scene.Inventory.TryAdd("wheat", 10);
            long coins = scene.Wallet.Coins;
            Assert.AreEqual(SellResult.Sold, scene.Storage.Sell("wheat", 4));
            Assert.AreEqual(coins + 4 * wheat.SellPrice, scene.Wallet.Coins);
            Assert.AreEqual(SellResult.Sold, scene.Storage.SellAll("wheat"));
            Assert.AreEqual(0, scene.Inventory.Count("wheat"));

            int capacity = scene.Inventory.Capacity;
            // v0.45.58: coins alone are not enough; the barn materials are needed too, and are used up.
            string message = null;
            scene.Storage.Notification += m => message = m;
            Assert.IsFalse(scene.Storage.TryExpand(), "no barn materials yet");
            StringAssert.Contains("Bolt", message);
            Assert.AreEqual(capacity, scene.Inventory.Capacity);
            int need = scene.Storage.Upgrades.NextMaterialAmount;
            Assert.Greater(need, 0);
            CollectionAssert.AreEqual(new[] { "bolt", "hinge" }, scene.Storage.Upgrades.NextMaterialIds, "the first upgrades ask for two kinds");
            foreach (var id in scene.Storage.Upgrades.NextMaterialIds) scene.Inventory.TryAdd(id, need);
            long before = scene.Wallet.Coins;
            Assert.IsTrue(scene.Storage.TryExpand());
            Assert.AreEqual(0, scene.Inventory.Count("bolt") + scene.Inventory.Count("hinge"));
            Assert.Less(scene.Wallet.Coins, before);
            Assert.AreEqual(capacity + content.StorageExpansionCapacity, scene.Inventory.Capacity);

            // Restart: expansion level survives.
            scene.SaveNow();
            Object.DestroyImmediate(GameRoot.Current.gameObject);
            yield return null;
            yield return TestTown.CloseAllScenes();
            SceneManager.LoadScene(SceneNames.Town); // like reopening the app: the town continues the save by itself
            yield return WaitForTown();
            Assert.AreEqual(LoadStatus.Loaded, GameRoot.Current.Context.LastLoadStatus, "the town continued the save");
            scene = Object.FindAnyObjectByType<TownSceneController>();
            Assert.AreEqual(1, scene.Storage.Upgrades.Level);
            Assert.AreEqual(capacity + content.StorageExpansionCapacity, scene.Inventory.Capacity);
        }

        [UnityTest]
        public IEnumerator TappingTheBarn_OpensBarnScreen_WithItems_AndClosingLetsGo()
        {
            yield return LoadTown();
            var scene = Object.FindAnyObjectByType<TownSceneController>();
            scene.Inventory.TryAdd("bread", 5);
            Assert.IsNull(GameObject.Find("BarnButton"), "there is no Barn button in the bottom bar any more");

            var panel = Object.FindAnyObjectByType<BarnPanel>();
            Assert.IsFalse(panel.IsOpen);
            string barnId = scene.Town.Buildings.Single(b => b.DefinitionId == "barn").InstanceId;
            scene.Placement.SelectBuilding(barnId); // what a tap on the building does
            yield return null;
            Assert.IsTrue(panel.IsOpen, "tapping the Barn building opens the Barn window");

            var item = panel.VisibleItems.FirstOrDefault(v => v.ItemId == "bread");
            Assert.NotNull(item, "the Barn shows a picture and an amount for bread");
            Assert.AreEqual("5", item.AmountLabel);
            Assert.IsNotNull(item.Icon, "with the item picture");
            StringAssert.Contains(scene.Inventory.Total.ToString(), panel.CapacityLabel);
            StringAssert.Contains(scene.Inventory.Capacity.ToString(), panel.CapacityLabel);

            // Tapping an item opens its sell card: name, amount, price and Sell 1 / Sell all.
            Assert.IsFalse(panel.IsDetailOpen);
            item.Tap();
            Assert.IsTrue(panel.IsDetailOpen);
            StringAssert.Contains("Bread", panel.DetailText);
            StringAssert.Contains("x5", panel.DetailText);
            long coins = scene.Wallet.Coins;
            panel.ClickSellOne();
            Assert.AreEqual(4, scene.Inventory.Count("bread"));
            StringAssert.Contains("x4", panel.DetailText, "the card follows the stock");
            Assert.Greater(scene.Wallet.Coins, coins);
            panel.ClickSellAll();
            Assert.AreEqual(0, scene.Inventory.Count("bread"));
            Assert.IsFalse(panel.IsDetailOpen, "the card closes when the last one is sold");
            Assert.IsNull(panel.VisibleItems.FirstOrDefault(v => v.ItemId == "bread"), "and the item leaves the grid");
            scene.Inventory.TryAdd("bread", 5);
            panel.VisibleItems.First(v => v.ItemId == "bread").Tap();
            Assert.IsTrue(panel.IsDetailOpen);
            panel.CloseDetail();
            Assert.IsTrue(panel.IsOpen, "closing the card leaves the window open");

            // Closing the window puts the building down again.
            panel.Close();
            yield return null;
            Assert.AreEqual(PlacementSystem.Mode.Idle, scene.Placement.CurrentMode);

            // The Barn pill in the top bar opens the same window without selecting anything.
            GameObject.Find("BarnPill").GetComponent<UnityEngine.UI.Button>().onClick.Invoke();
            yield return null;
            Assert.IsTrue(panel.IsOpen);
            Assert.AreEqual(PlacementSystem.Mode.Idle, scene.Placement.CurrentMode);
            panel.Close();
        }

        [UnityTest]
        public IEnumerator TappingTheSilo_OpensTheSiloWindow_WithCropsOnly()
        {
            // v0.45.55 (owner's design): field crops are kept in the silo, goods in the barn.
            yield return LoadTown();
            var scene = Object.FindAnyObjectByType<TownSceneController>();
            int siloBefore = scene.Inventory.SiloTotal, barnBefore = scene.Inventory.Total;
            scene.Inventory.TryAdd("wheat", 4);
            scene.Inventory.TryAdd("bread", 3);
            Assert.AreEqual(siloBefore + 4, scene.Inventory.SiloTotal, "wheat goes in the silo");
            Assert.AreEqual(barnBefore + 3, scene.Inventory.Total, "bread goes in the barn");

            var panel = Object.FindAnyObjectByType<BarnPanel>();
            string siloId = scene.Town.Buildings.Single(b => b.DefinitionId == "silo").InstanceId;
            scene.Placement.SelectBuilding(siloId);
            yield return null;
            Assert.IsTrue(panel.IsOpen && panel.IsSilo, "tapping the Silo opens the Silo window");
            Assert.AreEqual("Silo", panel.Title);
            Assert.NotNull(panel.VisibleItems.FirstOrDefault(v => v.ItemId == "wheat"));
            Assert.IsNull(panel.VisibleItems.FirstOrDefault(v => v.ItemId == "bread"), "goods are not in the silo");
            StringAssert.Contains($"{scene.Inventory.SiloTotal}/", panel.CapacityLabel);
            StringAssert.Contains(scene.Inventory.SiloCapacity.ToString(), panel.CapacityLabel);
            panel.Close();
            yield return null;

            string barnId = scene.Town.Buildings.Single(b => b.DefinitionId == "barn").InstanceId;
            scene.Placement.SelectBuilding(barnId);
            yield return null;
            Assert.IsTrue(panel.IsOpen && !panel.IsSilo);
            Assert.AreEqual("Barn", panel.Title);
            Assert.NotNull(panel.VisibleItems.FirstOrDefault(v => v.ItemId == "bread"));
            Assert.IsNull(panel.VisibleItems.FirstOrDefault(v => v.ItemId == "wheat"), "crops are not in the barn");
            panel.Close();
        }

        // ------------------------------------------------------------------ helpers

        private static IEnumerator LoadTown()
        {
            SceneManager.LoadScene(SceneNames.Town);
            yield return WaitForTown();
        }

        private static IEnumerator WaitForTown()
        {
            yield return WaitFor(() =>
            {
                var c = Object.FindAnyObjectByType<TownSceneController>();
                return c != null && c.IsReady;
            });
            Assert.IsTrue(Object.FindAnyObjectByType<TownSceneController>().IsReady, "Town scene did not initialise");
        }

        private static IEnumerator WaitFor(System.Func<bool> condition, float timeoutSeconds = 5f)
        {
            float end = Time.realtimeSinceStartup + timeoutSeconds;
            while (!condition() && Time.realtimeSinceStartup < end) yield return null;
        }
    }
}
