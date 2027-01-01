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
        public IEnumerator GridSwitches_ShowEachKindOfLine()
        {
            yield return LoadTown();
            var scene = Object.FindAnyObjectByType<TownSceneController>();
            var panel = Object.FindAnyObjectByType<DevPanel>();
            var window = panel.transform.Find("Root").gameObject;
            UnityEngine.UI.Button Switch(string name) => panel.transform.Find("Root/Window/Bottom/" + name).GetComponent<UnityEngine.UI.Button>();
            var cells = Switch("GridCellsButton");
            var land = Switch("GridLandButton");
            var buildings = Switch("GridBuildingsButton");
            Assert.IsFalse(panel.GridLines.IsShown, "off when the town opens");

            panel.transform.Find("DevButton").GetComponent<UnityEngine.UI.Button>().onClick.Invoke();
            yield return null;
            // Everything in the toolbox fits on the board.
            var board = (RectTransform)window.transform.Find("Window");
            foreach (var part in new[] { "Tiles", "Bottom" })
            {
                var r = (RectTransform)board.Find(part);
                Assert.GreaterOrEqual(r.localPosition.y + r.rect.yMin, board.rect.yMin, part + " fits on the board");
                Assert.LessOrEqual(r.rect.width, board.rect.width, part + " fits across the board");
            }

            Assert.AreEqual(10, board.Find("Tiles").childCount, "ten tiles");

            buildings.onClick.Invoke();
            Assert.IsTrue(panel.GridLines.ShowsBuildings);
            Assert.IsFalse(panel.GridLines.ShowsCells);
            Assert.IsFalse(panel.GridLines.ShowsLand);
            Assert.IsTrue(window.activeSelf, "the toolbox stays open, so other lines can be switched");

            // The purple boxes cover exactly the cells of the buildings, and follow a change in the town.
            var footprints = panel.GridLines.transform.Find("Footprints").GetComponent<MeshFilter>().sharedMesh;
            int Expected() => scene.Town.Buildings.Sum(b => b.Size.X + b.Size.Y + 2 + 4) * 4;
            Assert.AreEqual(Expected(), footprints.vertexCount);
            string field = scene.Town.Buildings.First(b => b.DefinitionId == "field").InstanceId;
            scene.Town.Remove(field);
            Assert.AreEqual(Expected(), footprints.vertexCount);

            cells.onClick.Invoke();
            land.onClick.Invoke();
            Assert.IsTrue(panel.GridLines.ShowsCells && panel.GridLines.ShowsLand && panel.GridLines.ShowsBuildings);
            buildings.onClick.Invoke();
            cells.onClick.Invoke();
            land.onClick.Invoke();
            Assert.IsFalse(panel.GridLines.IsShown, "all three off: no lines");
        }

        /// <summary>v0.45.61: a walker is picked up, carried over the town and dropped on another road, where they walk on.</summary>
        [UnityTest]
        public IEnumerator Walker_PickedUpCarriedAndDropped_WalksOnFromTheNearestRoad()
        {
            yield return LoadTown();
            var scene = Object.FindAnyObjectByType<TownSceneController>();
            var street = scene.StreetLife;
            var panel = Object.FindAnyObjectByType<DevPanel>();
            Assert.NotNull(panel.NpcMover, "walkers can be dragged in developer mode");
            Assert.IsFalse(street.TryPickUp(new Vector3(-500f, -500f, 0f)), "nobody far off the map");

            var walker = street.PedestrianRenderers().First(r => r.name == "Sprite" && r.transform.parent.name.StartsWith("Walker_"));
            Assert.IsTrue(street.TryPickUp(walker.bounds.center), "pressed on a walker's picture");
            string id = street.HeldWalker;
            Assert.NotNull(id);
            var group = walker.transform.parent.GetComponent<UnityEngine.Rendering.SortingGroup>();
            Assert.AreEqual(SortingLayers.Effects, group.sortingLayerName, "carried: drawn over everything");

            // Carry them to a road cell far away: they hang under the pointer and do not walk.
            var b = scene.Grid.Bounds;
            var start = scene.Grid.WorldToCell(walker.transform.position);
            GridCoord target = start;
            for (int x = b.MinX; x < b.MaxX; x++)
            for (int y = b.MinY; y < b.MaxY; y++)
            {
                var c = new GridCoord(x, y);
                if (street.IsRoad(c) && Mathf.Abs(c.X - start.X) + Mathf.Abs(c.Y - start.Y) > Mathf.Abs(target.X - start.X) + Mathf.Abs(target.Y - start.Y))
                    target = c;
            }

            Assert.AreNotEqual(start, target, "another road to drop them on");
            Vector3 over = scene.Grid.CellCenterWorld(target) + new Vector3(0.05f, 0.12f, 0f); // a little off the road's centre
            street.Carry(over);
            var held = walker.transform.position;
            yield return new WaitForSecondsRealtime(0.5f);
            Assert.Less(Vector3.Distance(held, walker.transform.position), 0.001f, "still while carried");

            var landed = street.Drop(over);
            Assert.IsNull(street.HeldWalker);
            Assert.IsTrue(landed.HasValue && street.IsRoad(landed.Value), "landed on a road cell");
            Assert.LessOrEqual(Mathf.Abs(landed.Value.X - target.X) + Mathf.Abs(landed.Value.Y - target.Y), 1, "the road nearest the drop point");
            Assert.AreEqual(SortingLayers.Objects, group.sortingLayerName, "back among the buildings");
            yield return new WaitForSecondsRealtime(1f);
            var feetCell = scene.Grid.WorldToCell(street.WalkerStates().First(w => w.id == id).feet);
            Assert.LessOrEqual(Mathf.Abs(feetCell.X - target.X) + Mathf.Abs(feetCell.Y - target.Y), 3, "walks on from there");
        }

        /// <summary>v0.45.61: the NPC X-ray switch marks everyone on foot in red, over everything.</summary>
        [UnityTest]
        public IEnumerator NpcXray_MarksEveryoneOnFoot()
        {
            yield return LoadTown();
            var street = Object.FindAnyObjectByType<TownSceneController>().StreetLife;
            var panel = Object.FindAnyObjectByType<DevPanel>();
            var button = panel.transform.Find("Root/Window/Bottom/NpcXrayButton").GetComponent<UnityEngine.UI.Button>();
            Assert.IsFalse(panel.NpcXray.IsShown, "off when the town opens");

            button.onClick.Invoke();
            yield return null;
            Assert.IsTrue(panel.NpcXray.IsShown);
            int people = street.PedestrianRenderers().Count(r => r.enabled && r.gameObject.activeInHierarchy && r.sprite != null);
            Assert.GreaterOrEqual(people, street.Walkers, "the walkers (and the dog)");
            Assert.AreEqual(people, panel.NpcXray.MarkCount, "one red mark each");
            foreach (var r in panel.NpcXray.GetComponentsInChildren<SpriteRenderer>())
                Assert.AreEqual(SortingLayers.Effects, r.sortingLayerName, "drawn over buildings and the mountain");

            button.onClick.Invoke();
            Assert.IsFalse(panel.NpcXray.IsShown, "switched off again");
        }

        [UnityTest]
        public IEnumerator DevNewTown_MustBeHeld_ThenReplacesTheTown()
        {
            yield return LoadTown();
            var scene = Object.FindAnyObjectByType<TownSceneController>();
            var content = GameRoot.Current.Context.Content;
            DevTools.AddCurrency(scene);
            Assert.AreNotEqual(content.StartingCoins, scene.Wallet.Coins);

            // A quick tap does nothing; held long enough, the town is replaced.
            var newTown = GameObject.Find("DevPanel").transform.Find("Root/Window/Bottom/DevNewTownButton").GetComponent<DevHoldButton>();
            newTown.Press();
            newTown.Step(DevHoldButton.HoldSeconds * 0.5f);
            newTown.Release();
            yield return null;
            Assert.AreSame(scene, Object.FindAnyObjectByType<TownSceneController>(), "a tap keeps the town");
            Assert.AreNotEqual(content.StartingCoins, scene.Wallet.Coins);

            newTown.Press();
            newTown.Step(DevHoldButton.HoldSeconds + 0.01f);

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
