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
    /// <summary>Milestone 5 step 2: Train Station, loading crates, sending the train, its return and persistence.</summary>
    public sealed class TrainFlowTests
    {
        private string _saveDir;
        private ManualClock _clock;

        [SetUp]
        public void SetUp()
        {
            if (GameRoot.Current != null) Object.DestroyImmediate(GameRoot.Current.gameObject);
            _saveDir = Path.Combine(Path.GetTempPath(), "TownBuilderTrainTests", System.Guid.NewGuid().ToString("N"));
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
        public IEnumerator Station_Train_LoadSendReturn_AndRestart()
        {
            yield return LoadTown();
            var scene = Object.FindAnyObjectByType<TownSceneController>();
            var content = GameRoot.Current.Context.Content;
            var train = scene.Train;
            content.TryGetBuilding(content.TrainStationId, out var stationDef);

            // Every town has the station at its fixed spot by the railway, closed until its level.
            string station = scene.Town.Buildings.Single(b => b.DefinitionId == stationDef.Id).InstanceId;
            Assert.AreEqual(content.StarterBuildings.First(s => s.building == stationDef).origin.x, scene.Town.Buildings.Single(b => b.InstanceId == station).Origin.X);
            Assert.IsTrue(train.IsStation(station));
            Assert.IsFalse(train.IsOpen);
            Assert.IsFalse(train.HasStation);
            yield return new WaitForSecondsRealtime(0.3f);
            Assert.IsTrue(train.LockBadgeVisible, "lock badge while closed");
            Assert.IsFalse(train.Train.IsAtStation, "no train before the station opens");

            // Not for sale, not movable, not removable.
            scene.Placement.SelectBuilding(station);
            Assert.IsFalse(scene.Placement.BeginMoveSelected(), "the station can't be moved");
            Assert.IsFalse(scene.Placement.RemoveSelected(), "or removed");
            scene.Placement.Cancel();
            Assert.IsFalse(scene.Placement.BeginPlacement(stationDef), "and there is no second one to buy");

            // Reaching its level opens it; the first train rolls in along the railway.
            var mover = Object.FindAnyObjectByType<TrainMover>();
            Assert.NotNull(mover, "train mover in the scene");
            mover.TravelSeconds = 0.6f;
            var view = Object.FindObjectsByType<BuildingView>().First(v => v.InstanceId == station);

            scene.Progress.AddXp(10_000);
            Assert.GreaterOrEqual(scene.Progress.Level, train.UnlockLevel);
            yield return new WaitForSecondsRealtime(0.15f);
            Assert.IsTrue(train.IsOpen);
            Assert.IsFalse(train.LockBadgeVisible);
            Assert.IsTrue(train.Train.IsAtStation, "the first train arrives when the station opens");
            Assert.AreEqual(content.TrainCrates, train.Train.Crates.Count);
            Assert.IsTrue(mover.IsArriving, "it rolls in along the railway");

            yield return new WaitForSecondsRealtime(0.8f);
            Assert.IsFalse(mover.IsMoving, "stopped");
            Assert.IsTrue(mover.IsStandingAtPlatform, "the same train stays standing at the platform");
            Assert.AreEqual(mover.StopY, mover.CurrentY, 0.001f);
            Assert.AreEqual(stationDef.Sprite, view.SpriteRenderer.sprite, "the station keeps its own picture (no second train)");

            // Load every crate, then send the full train for the bonus.
            foreach (var crate in train.Train.Crates) scene.Inventory.TryAdd(crate.ItemId, crate.Amount);
            long coins = scene.Wallet.Coins;
            long crateCoins = train.Train.Crates.Sum(c => c.RewardCoins);
            for (int i = 0; i < train.Train.Crates.Count; i++)
                Assert.AreEqual(CrateFillResult.Filled, train.Fill(i));
            Assert.IsTrue(train.Train.AllFilled);
            Assert.AreEqual(coins + crateCoins, scene.Wallet.Coins);

            long bonus = train.FullTrainBonus;
            Assert.Greater(bonus, 0);
            Assert.IsTrue(train.SendOff());
            Assert.AreEqual(coins + crateCoins + bonus, scene.Wallet.Coins);
            Assert.IsFalse(train.Train.IsAtStation);
            Assert.AreEqual(stationDef.Sprite, view.SpriteRenderer.sprite, "the station picture never changes");
            Assert.IsTrue(mover.IsDeparting, "the train pulls away along the railway");
            yield return new WaitForSecondsRealtime(0.3f);
            Assert.Greater(mover.CurrentY, mover.StopY, "moving towards the far end of the map");
            yield return new WaitForSecondsRealtime(0.6f);
            Assert.IsFalse(mover.IsMoving, "gone");
            Assert.IsFalse(mover.IsVisible, "no train at the station while it's away");
            Assert.AreEqual(content.TrainTravelSeconds * 1000L, train.RemainingMs);

            // Close the app while it travels; it is back on reopening.
            scene.SaveNow();
            Object.DestroyImmediate(GameRoot.Current.gameObject);
            _clock.Advance(content.TrainTravelSeconds * 1000L);
            yield return null;
            SceneManager.LoadScene(SceneNames.MainMenu);
            float end = Time.realtimeSinceStartup + 5f;
            while (GameRoot.Current == null && Time.realtimeSinceStartup < end) yield return null;
            Assert.IsTrue(GameRoot.Current.Context.ContinueGame().Succeeded);
            yield return LoadTown();
            scene = Object.FindAnyObjectByType<TownSceneController>();

            Assert.IsTrue(scene.Train.Train.IsAtStation, "train came back while the app was closed");
            yield return null;
            Assert.IsTrue(Object.FindAnyObjectByType<TrainMover>().IsStandingAtPlatform, "and it stands at the platform on load");
            Assert.AreEqual(0, scene.Train.Train.FilledCount, "with fresh crates");
        }

        [UnityTest]
        public IEnumerator Wagons_ShowTheirCrates_BlueWhenArriving_RedStatesAtTheStation_ClosedWhenLoaded()
        {
            yield return LoadTown();
            var scene = Object.FindAnyObjectByType<TownSceneController>();
            var train = scene.Train;
            var mover = Object.FindAnyObjectByType<TrainMover>();
            mover.TravelSeconds = 1.0f;
            scene.Progress.AddXp(10_000);
            yield return new WaitForSecondsRealtime(0.35f);

            // Rolling in: one open blue wagon per crate, each carrying the item its crate asks for.
            Assert.IsTrue(mover.IsArriving);
            int count = train.Train.Crates.Count;
            Assert.Greater(count, 1);
            Assert.AreEqual(count, mover.WagonCount, "one wagon per crate");
            for (int i = 0; i < count; i++) Assert.AreEqual(TrainSprites.WagonLook.Cargo, mover.LookOfWagon(i));
            Assert.IsTrue(Enumerable.Range(0, count).Any(i => mover.IconOfWagon(i) != null), "the wagons carry their items");

            // Standing at the station: red wagons, open (empty) while the items are missing, with a check once the barn has them.
            yield return new WaitForSecondsRealtime(1.2f);
            Assert.IsTrue(mover.IsStandingAtPlatform);
            // The track runs in front of the platform: beside the station the train is drawn over it, wagons over their own lids.
            Assert.IsTrue(train.TryGetStationView(out var stationView));
            int stationOrder = stationView.SpriteRenderer.sortingOrder;
            Assert.Greater(mover.WagonOrder(count / 2), stationOrder, "the wagons beside the platform are drawn over the station");
            for (int i = 0; i < count; i++) Assert.GreaterOrEqual(mover.WagonOrder(i), 0);
            Assert.Less(mover.transform.Find("Wagon_0").localScale.x, 0.7f, "the wagons are drawn small enough to sit on the narrow track");
            Assert.Less(mover.transform.Find("Locomotive").localScale.x, 0.7f, "and so is the locomotive");
            for (int i = 0; i < count; i++)
                Assert.AreEqual(train.HasItemsFor(i) ? TrainSprites.WagonLook.Available : TrainSprites.WagonLook.Empty, mover.LookOfWagon(i), "wagon " + i);

            var first = train.Train.Crates[0];
            scene.Inventory.Restore(first.ItemId, 0);
            while (!train.HasItemsFor(0)) scene.Inventory.TryAdd(first.ItemId, 1);
            yield return null;
            yield return null;
            Assert.AreEqual(TrainSprites.WagonLook.Available, mover.LookOfWagon(0), "the barn has the items: a green check");

            // Loaded: the wagon is closed with a green lid. The others are untouched.
            Assert.AreEqual(CrateFillResult.Filled, train.Fill(0));
            yield return null;
            yield return null;
            Assert.AreEqual(TrainSprites.WagonLook.Loaded, mover.LookOfWagon(0));
            for (int i = 1; i < count; i++) Assert.AreNotEqual(TrainSprites.WagonLook.Loaded, mover.LookOfWagon(i));
            // The green lid drops onto the open box, bounces once and the closed picture takes over.
            Assert.IsTrue(mover.IsCapFalling(0), "the lid is falling onto the loaded wagon");
            Assert.IsFalse(mover.IsCapFalling(1), "only the loaded wagon gets a lid");
            yield return new WaitForSecondsRealtime(0.6f);
            Assert.IsFalse(mover.IsCapFalling(0), "the lid has landed");
            Assert.AreEqual(TrainSprites.WagonLook.Loaded, mover.LookOfWagon(0));

            // Sending it off: the wagons keep their looks while it pulls away (the crates are cleared by then).
            Assert.IsTrue(train.SendOff());
            yield return null;
            Assert.IsTrue(mover.IsDeparting);
            Assert.AreEqual(count, mover.WagonCount);
            Assert.AreEqual(TrainSprites.WagonLook.Loaded, mover.LookOfWagon(0));
        }

        [UnityTest]
        public IEnumerator PartlyLoadedTrain_IsKeptAcrossRestart_AndPaysNoBonus()
        {
            yield return LoadTown();
            var scene = Object.FindAnyObjectByType<TownSceneController>();
            var content = GameRoot.Current.Context.Content;
            scene.Progress.AddXp(10_000);
            yield return new WaitForSecondsRealtime(0.3f);

            var first = scene.Train.Train.Crates[0];
            scene.Inventory.TryAdd(first.ItemId, first.Amount);
            Assert.AreEqual(CrateFillResult.Filled, scene.Train.Fill(0));
            var crateIds = scene.Train.Train.Crates.Select(c => c.ItemId).ToList();

            scene.SaveNow();
            Object.DestroyImmediate(GameRoot.Current.gameObject);
            yield return null;
            SceneManager.LoadScene(SceneNames.MainMenu);
            float end = Time.realtimeSinceStartup + 5f;
            while (GameRoot.Current == null && Time.realtimeSinceStartup < end) yield return null;
            Assert.IsTrue(GameRoot.Current.Context.ContinueGame().Succeeded);
            yield return LoadTown();
            scene = Object.FindAnyObjectByType<TownSceneController>();

            CollectionAssert.AreEqual(crateIds, scene.Train.Train.Crates.Select(c => c.ItemId).ToList(), "same crates");
            Assert.AreEqual(1, scene.Train.Train.FilledCount);
            long coins = scene.Wallet.Coins;
            Assert.IsTrue(scene.Train.SendOff());
            Assert.AreEqual(coins, scene.Wallet.Coins, "no bonus for a partly loaded train");
        }

        [UnityTest]
        public IEnumerator OldSave_GetsTheStation_AndABuildingInTheWayMoves()
        {
            // A save from before the fixed station: a cottage right where the station goes, no station.
            var save = NewGameFactory.Create(0, 1500, 20);
            save.buildings.Add(new BuildingSaveData { instanceId = "cottage_on_spot", definitionId = "cottage", x = 10, y = 19 });
            new JsonSaveStore(_saveDir).Save(save);

            SceneManager.LoadScene(SceneNames.MainMenu);
            float end = Time.realtimeSinceStartup + 5f;
            while (GameRoot.Current == null && Time.realtimeSinceStartup < end) yield return null;
            Assert.IsTrue(GameRoot.Current.Context.ContinueGame().Succeeded);
            yield return LoadTown();
            var scene = Object.FindAnyObjectByType<TownSceneController>();
            var content = GameRoot.Current.Context.Content;

            var station = scene.Town.Buildings.Single(b => b.DefinitionId == content.TrainStationId);
            var spot = content.StarterBuildings.First(s => s.building != null && s.building.Id == content.TrainStationId).origin;
            Assert.AreEqual(new GridCoord(spot.x, spot.y), station.Origin, "station at its fixed spot");
            Assert.IsTrue(scene.Town.TryGet("cottage_on_spot", out var cottage), "the cottage is kept");
            Assert.AreNotEqual(new GridCoord(10, 19), cottage.Origin, "but moved out of the way");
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
