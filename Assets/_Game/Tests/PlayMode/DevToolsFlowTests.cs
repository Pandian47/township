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
    /// <summary>Developer-mode shortcuts (available in the Editor and test APKs).</summary>
    public sealed class DevToolsFlowTests
    {
        private string _saveDir;

        [SetUp]
        public void SetUp()
        {
            if (GameRoot.Current != null) Object.DestroyImmediate(GameRoot.Current.gameObject);
            _saveDir = Path.Combine(Path.GetTempPath(), "TownBuilderDevTests", System.Guid.NewGuid().ToString("N"));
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
        public IEnumerator Shortcuts_UnlockEverything()
        {
            yield return LoadTown();
            var scene = Object.FindAnyObjectByType<TownSceneController>();
            var content = GameRoot.Current.Context.Content;
            Assert.IsTrue(DevTools.Enabled, "enabled in the Editor");
            Assert.NotNull(GameObject.Find("DevButton"), "DEV button in the HUD");

            long coins = scene.Wallet.Coins;
            DevTools.AddCurrency(scene);
            Assert.AreEqual(coins + 10_000, scene.Wallet.Coins);

            DevTools.LevelUp(scene);
            Assert.AreEqual(2, scene.Progress.Level);

            DevTools.UnlockAll(scene);
            Assert.GreaterOrEqual(scene.Progress.Level, DevTools.UnlockAllLevel);
            Assert.IsTrue(content.Buildings.All(b => scene.Progress.IsUnlocked(b.UnlockLevel)), "every building unlocked");
            yield return new WaitForSecondsRealtime(0.3f);
            Assert.IsTrue(scene.Train.IsOpen, "train station open");

            DevTools.FillBarn(scene, content);
            Assert.IsTrue(scene.Storage.Upgrades.IsMaxed);
            Assert.Greater(scene.Inventory.Count("planks"), 0, "materials too");
            Assert.Greater(scene.Inventory.Count("cake"), 0);

            // Plant a crop and queue bread, then finish everything.
            content.TryGetCrop("wheat", out var wheat);
            string field = scene.Town.Buildings.First(b => b.DefinitionId == "field").InstanceId;
            Assert.AreEqual(PlantResult.Planted, scene.Farming.Plant(field, wheat));
            DevTools.FinishAllTimers(scene);
            Assert.AreEqual(PlotStage.Ready, scene.Farming.GetStage(field));

            DevTools.UnlockAllLand(scene);
            Assert.AreEqual(0, scene.Land.PlotsForSale().Count());
            // Every plot except the fixed railway side (v0.44.1: never for sale).
            for (int x = 0; x < scene.Land.Columns; x++)
            for (int y = 0; y < scene.Land.Rows; y++)
            {
                var p = new TownBuilder.Domain.PlotCoord(x, y);
                if (!scene.Land.IsReserved(p)) Assert.IsTrue(scene.Land.IsOwned(p), $"plot {p}");
            }
        }

        [UnityTest]
        public IEnumerator DevButton_WithAFieldSelected_ShowsEveryLevelOfACrop()
        {
            yield return LoadTown();
            var scene = Object.FindAnyObjectByType<TownSceneController>();
            string field = scene.Town.Buildings.First(b => b.DefinitionId == "field").InstanceId;
            var panel = Object.FindAnyObjectByType<DevPanel>();
            var open = panel.transform.Find("DevButton").GetComponent<UnityEngine.UI.Button>();
            var window = panel.transform.Find("Root").gameObject;

            open.onClick.Invoke();
            Assert.IsTrue(window.activeSelf, "nothing selected: the usual list");
            open.onClick.Invoke();
            Assert.IsFalse(window.activeSelf);

            scene.Placement.SelectBuilding(field);
            yield return null;
            open.onClick.Invoke();
            Assert.IsTrue(panel.Levels.IsShown, "a field selected: the level bar");
            Assert.IsFalse(window.activeSelf);

            long coins = scene.Wallet.Coins;
            var view = Object.FindObjectsByType<BuildingView>().First(v => v.InstanceId == field);
            foreach (var crop in GameRoot.Current.Context.Content.Crops.Where(c => !c.GrowsOnTree))
            {
                panel.Levels.transform.Find("Crops/Crop_" + crop.Id).GetComponent<UnityEngine.UI.Button>().onClick.Invoke();
                Assert.AreEqual(crop.LevelCount, panel.Levels.LevelButtons.Count);
                for (int level = 0; level < crop.LevelCount; level++)
                {
                    panel.Levels.LevelButtons[level].onClick.Invoke();
                    yield return null;
                    var shown = view.transform.Find("Crop").GetComponent<SpriteRenderer>();
                    Assert.IsTrue(shown.enabled);
                    Assert.AreEqual(crop.SpriteForProgress(level == crop.LevelCount - 1 ? 1f : crop.LevelStart(level) + 0.001f), shown.sprite, $"{crop.Id} {level + 1}");
                    Assert.AreEqual(level == crop.LevelCount - 1 ? PlotStage.Ready : PlotStage.Growing, scene.Farming.GetStage(field));
                }
            }

            Assert.AreEqual(coins, scene.Wallet.Coins, "previews are free");
            Assert.AreEqual(field, scene.Placement.TargetInstanceId, "the field stays selected");

            panel.Levels.transform.Find("Top/AllTools").GetComponent<UnityEngine.UI.Button>().onClick.Invoke();
            Assert.IsTrue(window.activeSelf && !panel.Levels.IsShown, "All tools opens the usual list");
            open.onClick.Invoke();
            open.onClick.Invoke();
            Assert.IsTrue(panel.Levels.IsShown);
            scene.Placement.Cancel();
            yield return null;
            yield return null;
            Assert.IsFalse(panel.Levels.IsShown, "it goes away with the selection");
        }

        [UnityTest]
        public IEnumerator GridButton_ShowsAndHidesTheBoxes()
        {
            yield return LoadTown();
            var scene = Object.FindAnyObjectByType<TownSceneController>();
            var panel = Object.FindAnyObjectByType<DevPanel>();
            var window = panel.transform.Find("Root").gameObject;
            var button = panel.transform.Find("Root/Window/DevGridButton").GetComponent<UnityEngine.UI.Button>();
            var label = button.GetComponentInChildren<TMPro.TMP_Text>(true);
            Assert.IsFalse(panel.GridLines.IsShown, "off when the town opens");
            Assert.AreEqual("Show grid lines", label.text);

            panel.transform.Find("DevButton").GetComponent<UnityEngine.UI.Button>().onClick.Invoke();
            yield return null;
            var rect = (RectTransform)window.transform.Find("Window");
            foreach (RectTransform row in rect)
                if (row.gameObject.activeSelf) Assert.GreaterOrEqual(row.localPosition.y + row.rect.yMin, rect.rect.yMin, row.name + " fits in the window");

            button.onClick.Invoke();
            Assert.IsTrue(panel.GridLines.IsShown);
            Assert.IsFalse(window.activeSelf, "the panel closes so the map can be seen");
            Assert.AreEqual("Hide grid lines", label.text);

            // The purple boxes cover exactly the cells of the buildings, and follow a change in the town.
            var footprints = panel.GridLines.transform.Find("Footprints").GetComponent<MeshFilter>().sharedMesh;
            int Expected() => scene.Town.Buildings.Sum(b => b.Size.X + b.Size.Y + 2 + 4) * 4;
            Assert.AreEqual(Expected(), footprints.vertexCount);
            string field = scene.Town.Buildings.First(b => b.DefinitionId == "field").InstanceId;
            scene.Town.Remove(field);
            Assert.AreEqual(Expected(), footprints.vertexCount);

            button.onClick.Invoke();
            Assert.IsFalse(panel.GridLines.IsShown);
            Assert.AreEqual("Show grid lines", label.text);
        }

        [UnityTest]
        public IEnumerator DevNewTown_AsksFirst_ThenReplacesTheTown()
        {
            yield return LoadTown();
            var scene = Object.FindAnyObjectByType<TownSceneController>();
            var content = GameRoot.Current.Context.Content;
            DevTools.AddCurrency(scene);
            Assert.AreNotEqual(content.StartingCoins, scene.Wallet.Coins);

            // The DEV panel's New town button asks first.
            var newTown = GameObject.Find("DevPanel").transform.Find("Root/Window/DevNewTownButton").GetComponent<UnityEngine.UI.Button>();
            newTown.onClick.Invoke();
            var dialog = scene.Hud.Confirm;
            Assert.IsTrue(dialog.IsOpen);
            Assert.AreEqual(DevPanel.NewTownQuestion, dialog.Message);
            dialog.ConfirmButton.onClick.Invoke();

            float end = Time.realtimeSinceStartup + 5f;
            TownSceneController fresh = null;
            while (Time.realtimeSinceStartup < end)
            {
                fresh = Object.FindAnyObjectByType<TownSceneController>();
                if (fresh != null && fresh != scene && fresh.IsReady) break;
                yield return null;
            }

            Assert.IsTrue(fresh != null && fresh != scene && fresh.IsReady, "the Town scene reloads");
            Assert.AreEqual(content.StartingCoins, fresh.Wallet.Coins, "a brand-new town");
            Assert.AreEqual(content.StartingCoins, GameRoot.Current.Context.SaveStore.Load().Data.player.coins, "and it is saved");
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
