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
    /// <summary>
    /// End-to-end checks of the real scenes (wiring, GameRoot, save/load). Saves go to a temp folder.
    /// Milestone 1 acceptance, minus the parts that need a real touchscreen.
    /// </summary>
    public sealed class TownFlowTests
    {
        private string _saveDir;

        [SetUp]
        public void SetUp()
        {
            DestroyRoot();
            _saveDir = Path.Combine(Path.GetTempPath(), "TownBuilderPlayModeTests", System.Guid.NewGuid().ToString("N"));
            GameRoot.SaveDirectoryOverride = _saveDir;
        }

        [TearDown]
        public void TearDown()
        {
            DestroyRoot();
            GameRoot.SaveDirectoryOverride = null;
            GameRoot.AdServiceOverride = null;
            if (Directory.Exists(_saveDir)) Directory.Delete(_saveDir, true);
        }

        [UnityTest]
        public IEnumerator Boot_OpensTheTownDirectly_WithANewTownOnFirstLaunch()
        {
            SceneManager.LoadScene(SceneNames.Boot);
            yield return null; // the scene switch happens next frame: don't mistake an earlier test's town for this one
            // v0.45.8: the loading video (about 10 s) plays first. v0.45.24: then the town, no main menu.
            yield return WaitFor(() =>
            {
                var c = Object.FindAnyObjectByType<TownSceneController>();
                return c != null && c.IsReady;
            }, 20f);
            Assert.AreEqual(SceneNames.Town, SceneManager.GetActiveScene().name);
            Assert.NotNull(GameRoot.Current, "GameRoot should survive the scene change");
            Assert.AreEqual(LoadStatus.NoSave, GameRoot.Current.Context.LastLoadStatus, "first launch: nothing to continue");
            Assert.IsTrue(GameRoot.Current.Context.SaveStore.HasSave, "the new town is saved straight away");
        }

        [UnityTest]
        public IEnumerator Boot_ContinuesTheSavedTown()
        {
            var save = NewGameFactory.Create(0, 4321, 20);
            new JsonSaveStore(_saveDir).Save(save);

            SceneManager.LoadScene(SceneNames.Boot);
            yield return null; // the scene switch happens next frame: don't mistake an earlier test's town for this one
            yield return WaitFor(() =>
            {
                var c = Object.FindAnyObjectByType<TownSceneController>();
                return c != null && c.IsReady;
            }, 20f);
            var town = Object.FindAnyObjectByType<TownSceneController>();
            Assert.IsNotNull(town);
            Assert.AreEqual(LoadStatus.Loaded, GameRoot.Current.Context.LastLoadStatus);
            Assert.AreEqual(4321, town.Wallet.Coins, "the saved town, not a new one");
        }

        [UnityTest]
        public IEnumerator SaveFromNewerVersion_IsNotOverwritten_AndThePlayerCanOnlyClose()
        {
            var realQuit = BackButtonHandler.QuitApplication;
            int quits = 0;
            BackButtonHandler.QuitApplication = () => quits++;
            try
            {
                var save = NewGameFactory.Create(0, 1500, 20);
                var store = new JsonSaveStore(_saveDir);
                store.Save(save);
                string newer = File.ReadAllText(store.MainPath)
                    .Replace($"\"schemaVersion\": {SaveMigrator.CurrentVersion}", $"\"schemaVersion\": {SaveMigrator.CurrentVersion + 1}");
                File.WriteAllText(store.MainPath, newer);

                SceneManager.LoadScene(SceneNames.Town);
                yield return null;
                yield return null;
                var town = Object.FindAnyObjectByType<TownSceneController>();
                Assert.AreEqual(LoadStatus.FromNewerVersion, GameRoot.Current.Context.LastLoadStatus);
                Assert.IsFalse(town.IsReady, "the town is not built from a save it can't read");
                var dialog = town.Hud.Confirm;
                Assert.IsTrue(dialog.IsOpen);
                Assert.AreEqual(TownSceneController.NewerSaveMessage, dialog.Message);
                Assert.IsFalse(dialog.ConfirmButton.gameObject.activeSelf, "no New town: that would lose the player's town");

                yield return new WaitForSecondsRealtime(0.2f);
                Assert.AreEqual(newer, File.ReadAllText(store.MainPath), "the newer save is left untouched");

                town.Hud.BackButton.HandleBack(); // the phone's back button = Close game
                Assert.AreEqual(1, quits);
            }
            finally
            {
                BackButtonHandler.QuitApplication = realQuit;
            }
        }

        [UnityTest]
        public IEnumerator UnreadableSave_AsksFirst_ThenNewTown()
        {
            var store = new JsonSaveStore(_saveDir);
            Directory.CreateDirectory(_saveDir);
            File.WriteAllText(store.MainPath, "{ this is not a town");

            SceneManager.LoadScene(SceneNames.Town);
            yield return null;
            yield return null;
            var town = Object.FindAnyObjectByType<TownSceneController>();
            Assert.AreEqual(LoadStatus.Corrupted, GameRoot.Current.Context.LastLoadStatus);
            Assert.IsFalse(town.IsReady, "nothing is replaced before the player says so");
            var dialog = town.Hud.Confirm;
            Assert.AreEqual(TownSceneController.UnreadableSaveMessage, dialog.Message);

            dialog.ConfirmButton.onClick.Invoke(); // New town
            Assert.IsTrue(town.IsReady);
            Assert.AreEqual(GameRoot.Current.Context.Content.StartingCoins, town.Wallet.Coins);
            Assert.IsTrue(store.Load().Succeeded, "the new town is saved");
        }

        [UnityTest]
        public IEnumerator NewTown_HasStarterTownHall_AndStartingCoins()
        {
            SceneManager.LoadScene(SceneNames.Town); // the full new town (LoadTown removes the starting Cottage and Dairy Shed)
            yield return WaitForTownReady();
            var town = Object.FindAnyObjectByType<TownSceneController>();
            var content = GameRoot.Current.Context.Content;

            Assert.AreEqual(content.StarterBuildings.Count, town.Town.BuildingCount);
            Assert.IsTrue(town.Town.Buildings.Any(b => b.DefinitionId == "town_hall"));
            Assert.AreEqual(1, town.Town.CountOf("cottage"), "v0.45.5: one home from the start");
            Assert.AreEqual(1, town.Town.CountOf("dairy_shed"), "v0.45.5: one Dairy Shed from the start");
            Assert.AreEqual(content.StartingCoins, town.Wallet.Coins);
            Assert.AreEqual(1, town.Progress.Level);
        }

        [UnityTest]
        public IEnumerator PlaceBuilding_ChargesCoins_AndSurvivesRestart()
        {
            yield return LoadTown();
            var scene = Object.FindAnyObjectByType<TownSceneController>();
            var content = GameRoot.Current.Context.Content;
            Assert.IsTrue(content.TryGetBuilding("cottage", out var cottage));
            long coinsBefore = scene.Wallet.Coins;

            Assert.IsTrue(scene.Placement.BeginPlacement(cottage));
            Assert.AreEqual(PlacementSystem.Mode.PlacingNew, scene.Placement.CurrentMode);
            Assert.AreEqual(PlacementResult.Valid, scene.Placement.PreviewValidity, "Preview should start on a free spot");
            Assert.IsTrue(scene.Placement.Confirm());

            Assert.AreEqual(PlacementSystem.Mode.Idle, scene.Placement.CurrentMode);
            Assert.AreEqual(coinsBefore - cottage.CoinCost, scene.Wallet.Coins);
            var placed = scene.Town.Buildings.Single(b => b.DefinitionId == "cottage");
            var placedOrigin = placed.Origin;
            int buildingCount = scene.Town.BuildingCount;

            scene.SaveNow();

            // Simulate closing and reopening the app: drop all in-memory state; the town continues the save by itself.
            DestroyRoot();
            yield return TestTown.CloseAllScenes();
            SceneManager.LoadScene(SceneNames.Town);
            yield return WaitForTownReady();
            Assert.AreEqual(LoadStatus.Loaded, GameRoot.Current.Context.LastLoadStatus, "the town continued the save");

            var reloaded = Object.FindAnyObjectByType<TownSceneController>();
            Assert.AreEqual(buildingCount, reloaded.Town.BuildingCount);
            Assert.AreEqual(coinsBefore - cottage.CoinCost, reloaded.Wallet.Coins);
            Assert.AreEqual(placedOrigin, reloaded.Town.Buildings.Single(b => b.DefinitionId == "cottage").Origin);
        }

        [UnityTest]
        public IEnumerator MoveAndRemove_UpdateTownState()
        {
            yield return LoadTown();
            var scene = Object.FindAnyObjectByType<TownSceneController>();
            GameRoot.Current.Context.Content.TryGetBuilding("bakery", out var bakery);

            scene.Placement.BeginPlacement(bakery);
            scene.Placement.Confirm();
            var placed = scene.Town.Buildings.Single(b => b.DefinitionId == "bakery");
            var start = placed.Origin;

            // Select by id (tapping with a real finger is covered by the device checklist).
            var target = new GridCoord(start.X - 3, start.Y);
            scene.Placement.SelectBuilding(placed.InstanceId);
            Assert.AreEqual(PlacementSystem.Mode.Selected, scene.Placement.CurrentMode);

            Assert.IsTrue(scene.Placement.BeginMoveSelected());
            scene.Placement.SetPreviewOrigin(target);
            if (scene.Placement.PreviewValidity == PlacementResult.Valid)
            {
                Assert.IsTrue(scene.Placement.Confirm());
                Assert.AreEqual(target, placed.Origin);
            }
            else
            {
                scene.Placement.Cancel();
                Assert.AreEqual(start, placed.Origin, "Cancel must restore the original position");
            }

            Assert.AreEqual(PlacementSystem.Mode.Idle, scene.Placement.CurrentMode, "placing or cancelling ends edit mode");
            scene.Placement.SelectBuilding(placed.InstanceId);
            Assert.IsTrue(scene.Placement.RemoveSelected());
            Assert.IsFalse(scene.Town.Buildings.Any(b => b.DefinitionId == "bakery"));
        }

        [UnityTest]
        public IEnumerator TownHall_CannotBeRemovedOrBuiltTwice()
        {
            yield return LoadTown();
            var scene = Object.FindAnyObjectByType<TownSceneController>();
            var hall = scene.Town.Buildings.Single(b => b.DefinitionId == "town_hall");
            scene.Placement.SelectBuilding(hall.InstanceId);

            Assert.IsFalse(scene.Placement.RemoveSelected());
            Assert.IsTrue(scene.Town.TryGet(hall.InstanceId, out _));

            GameRoot.Current.Context.Content.TryGetBuilding("town_hall", out var hallDefinition);
            Assert.IsFalse(scene.Placement.CanBuildMore(hallDefinition), "Town Hall is limited to one");
            Assert.IsFalse(scene.Placement.BeginPlacement(hallDefinition));
        }

        [UnityTest]
        public IEnumerator RewardedAdButton_GrantsCoins_AndSaves()
        {
            // Ads are switched off in AdsConfig (v0.40.1); the ad flow is still tested with the simulated service.
            GameRoot.AdServiceOverride = new SimulatedAdService();
            yield return LoadTown();
            var scene = Object.FindAnyObjectByType<TownSceneController>();
            var config = GameRoot.Current.Context.Content.AdsConfig;
            Assert.NotNull(config, "GameContent should reference AdsConfig");
            Assert.IsInstanceOf<SimulatedAdService>(GameRoot.Current.Context.Ads, "Editor must never call real ads");

            var adButton = Object.FindAnyObjectByType<RewardedCoinsButton>();
            Assert.NotNull(adButton, "Rewarded ad button missing from the HUD");
            var button = adButton.GetComponent<UnityEngine.UI.Button>();
            Assert.IsTrue(button.interactable);

            long before = scene.Wallet.Coins;
            button.onClick.Invoke();
            Assert.AreEqual(before + config.RewardedCoins, scene.Wallet.Coins);

            scene.SaveNow();
            Assert.AreEqual(before + config.RewardedCoins, GameRoot.Current.Context.SaveStore.Load().Data.player.coins);
        }

        [UnityTest]
        public IEnumerator AdsOff_EveryAdButtonIsHidden()
        {
            yield return LoadTown();
            var scene = Object.FindAnyObjectByType<TownSceneController>();
            if (GameRoot.Current.Context.Content.AdsConfig.AdsEnabled) Assert.Ignore("ads are switched on in AdsConfig");
            Assert.IsInstanceOf<NoAdService>(GameRoot.Current.Context.Ads, "Ads Enabled off = no ad service at all");
            Assert.IsFalse(Object.FindAnyObjectByType<RewardedCoinsButton>(FindObjectsInactive.Include).gameObject.activeSelf,
                "no Watch ad button in the HUD");

            // Plant a field and select it: only the gems "Finish now" may show, never a "watch ad" one.
            var field = scene.Town.Buildings.First(b => b.DefinitionId == "field").InstanceId;
            GameRoot.Current.Context.Content.TryGetCrop("wheat", out var wheat);
            Assert.AreEqual(PlantResult.Planted, scene.Farming.Plant(field, wheat));
            scene.Placement.SelectBuilding(field);
            yield return null;
            var adLabels = Object.FindObjectsByType<TMPro.TMP_Text>(FindObjectsSortMode.None)
                .Where(t => t.isActiveAndEnabled && (t.text.Contains("watch ad") || t.text.Contains("Ad loading")))
                .Select(t => t.text).ToList();
            Assert.IsEmpty(adLabels, "ad buttons showing: " + string.Join(" | ", adLabels));
        }

        // ------------------------------------------------------------------ helpers

        private static IEnumerator LoadTown()
        {
            SceneManager.LoadScene(SceneNames.Town);
            yield return WaitForTownReady();
            TestTown.RemoveStarterExtras(Object.FindAnyObjectByType<TownSceneController>()); // the bare town these tests were written for
        }

        private static IEnumerator WaitForTownReady()
        {
            yield return WaitFor(() =>
            {
                var c = Object.FindAnyObjectByType<TownSceneController>();
                return c != null && c.IsReady;
            }, 5f);
            var controller = Object.FindAnyObjectByType<TownSceneController>();
            Assert.NotNull(controller);
            Assert.IsTrue(controller.IsReady, "Town scene did not initialise");
        }

        private static IEnumerator WaitFor(System.Func<bool> condition, float timeoutSeconds)
        {
            float end = Time.realtimeSinceStartup + timeoutSeconds;
            while (!condition() && Time.realtimeSinceStartup < end) yield return null;
        }

        private static void DestroyRoot()
        {
            if (GameRoot.Current != null) Object.DestroyImmediate(GameRoot.Current.gameObject);
        }
    }
}
