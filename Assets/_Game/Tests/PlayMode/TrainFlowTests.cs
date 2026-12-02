using System;
using System.Collections;
using System.Collections.Generic;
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
    /// Train Station and the whole train cycle: a train comes out of the mountain, is loaded, driven away, comes back, its rewards are
    /// collected, it goes into the mountain and the next one comes out. The mover is run fast (SpeedMultiplier) and the clock is moved by hand.
    /// </summary>
    public sealed class TrainFlowTests
    {
        private string _saveDir;
        private ManualClock _clock;

        [SetUp]
        public void SetUp()
        {
            if (GameRoot.Current != null) UnityEngine.Object.DestroyImmediate(GameRoot.Current.gameObject);
            _saveDir = Path.Combine(Path.GetTempPath(), "TownBuilderTrainTests", Guid.NewGuid().ToString("N"));
            _clock = new ManualClock(1_700_000_000_000);
            GameRoot.SaveDirectoryOverride = _saveDir;
            GameRoot.ClockOverride = _clock;
        }

        [TearDown]
        public void TearDown()
        {
            if (GameRoot.Current != null) UnityEngine.Object.DestroyImmediate(GameRoot.Current.gameObject);
            GameRoot.SaveDirectoryOverride = null;
            GameRoot.ClockOverride = null;
            if (Directory.Exists(_saveDir)) Directory.Delete(_saveDir, true);
        }

        // ------------------------------------------------------------------ The fixed station

        [UnityTest]
        public IEnumerator Station_IsFixed_ClosedUntilItsLevel_ThenTheFirstTrainComesOutOfTheMountain()
        {
            yield return LoadTown();
            var scene = UnityEngine.Object.FindAnyObjectByType<TownSceneController>();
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
            var mover = UnityEngine.Object.FindAnyObjectByType<TrainMover>();
            Assert.IsFalse(mover.IsVisible, "and none is drawn");

            // Not for sale, not movable, not removable.
            scene.Placement.SelectBuilding(station);
            Assert.IsFalse(scene.Placement.BeginMoveSelected(), "the station can't be moved");
            Assert.IsFalse(scene.Placement.RemoveSelected(), "or removed");
            scene.Placement.Cancel();
            Assert.IsFalse(scene.Placement.BeginPlacement(stationDef), "and there is no second one to buy");

            // Reaching its level opens it; the first train comes out of the mountain.
            mover.SpeedMultiplier = 30f;
            scene.Progress.AddXp(10_000);
            Assert.GreaterOrEqual(scene.Progress.Level, train.UnlockLevel);
            yield return Until(() => train.Train.Phase == TrainPhase.Loading, "the first train");
            Assert.IsTrue(train.IsOpen);
            Assert.IsFalse(train.LockBadgeVisible);
            Assert.AreEqual(content.TrainCrates, train.Train.Crates.Count);
            yield return Until(() => mover.IsStandingAtPlatform, "the train to stop at the platform");
            Assert.AreEqual(TrainState.WaitingForLoading, mover.State);
            Assert.AreEqual(mover.StopY, mover.CurrentY, 0.001f, "at the exact stopping point");
        }

        // ------------------------------------------------------------------ The whole cycle

        [UnityTest]
        public IEnumerator FullCycle_Load_Send_Away_Return_Collect_IntoTheMountain_NextTrain()
        {
            yield return LoadTown();
            var scene = UnityEngine.Object.FindAnyObjectByType<TownSceneController>();
            var content = GameRoot.Current.Context.Content;
            var train = scene.Train;
            var mover = UnityEngine.Object.FindAnyObjectByType<TrainMover>();
            mover.SpeedMultiplier = 30f;
            var seen = new List<TrainState>();
            void Note() { if (seen.Count == 0 || seen[seen.Count - 1] != mover.State) seen.Add(mover.State); }

            // 1. A train comes out of the mountain with empty boxes and stops at the platform.
            scene.Progress.AddXp(10_000);
            yield return Until(() => mover.IsStandingAtPlatform && train.Train.Phase == TrainPhase.Loading, "the train at the platform", note: Note);
            Assert.AreEqual(TrainState.ReturningFromMountain, seen.First(s => s != TrainState.InsideTunnel), "it came out of the mountain");
            Assert.AreEqual(TrainState.WaitingForLoading, mover.State);
            int count = train.Train.Crates.Count;
            Assert.AreEqual(count, mover.WagonCount, "one wagon per crate");
            Assert.IsTrue(train.TrainAtPlatform);

            // 2. Load every crate: the items go once, the reward is NOT paid yet.
            foreach (var crate in train.Train.Crates) scene.Inventory.TryAdd(crate.ItemId, crate.Amount);
            long coins = scene.Wallet.Coins;
            long xp = scene.Progress.Xp;
            for (int i = 0; i < count; i++) Assert.AreEqual(CrateFillResult.Filled, train.Fill(i));
            Assert.AreEqual(CrateFillResult.AlreadyFilled, train.Fill(0), "no second deduction");
            Assert.AreEqual(coins, scene.Wallet.Coins, "rewards wait until the train is back");
            Assert.AreEqual(xp, scene.Progress.Xp);
            Assert.IsTrue(train.Train.AllFilled);
            yield return null;
            Assert.AreEqual(TrainState.ReadyToSend, mover.State);

            // 3. Send: bonus paid once; the train stays visible and drives forward along the railway.
            long bonus = train.FullTrainBonus;
            Assert.Greater(bonus, 0);
            float startY = mover.CurrentY;
            Assert.IsTrue(train.SendOff());
            Assert.IsFalse(train.SendOff(), "Send can't happen twice");
            Assert.AreEqual(coins + bonus, scene.Wallet.Coins, "only the bonus is paid at sending");
            yield return Until(() => mover.State == TrainState.Departing, "the train to start driving", note: () =>
                Assert.IsTrue(mover.IsVisible, "the train does not disappear when it is sent"));
            float last = startY;
            int frames = 0;
            while (mover.State == TrainState.Departing)
            {
                Assert.IsTrue(mover.IsVisible, "visible the whole way out");
                Assert.GreaterOrEqual(mover.CurrentY, last - 0.0001f, "always moving forward");
                Assert.LessOrEqual(mover.CurrentY - last, 3f, "no teleporting");
                last = mover.CurrentY;
                if (++frames > 3000) Assert.Fail("the train never left");
                yield return null;
            }

            Assert.AreEqual(TrainState.Traveling, mover.State);
            Assert.AreEqual(mover.ExitY, mover.CurrentY, 0.01f, "hidden only once the whole train is beyond the visible end");
            Assert.IsFalse(mover.IsVisible);
            Assert.AreEqual(TrainPhase.Away, train.Train.Phase);
            Assert.AreEqual(content.TrainTravelSeconds * 1000L, train.RemainingMs);

            // 4. The travel time is over: it comes back along the same railway and stops at the exact stopping point.
            _clock.Advance(content.TrainTravelSeconds * 1000L);
            yield return Until(() => mover.State == TrainState.Returning || mover.State == TrainState.ArrivingAtStation, "the train to come back");
            Assert.IsTrue(mover.IsVisible);
            last = mover.CurrentY;
            Assert.AreEqual(mover.ExitY, last, 3f, "it re-enters from the same end it left by");
            Assert.IsTrue(mover.HasBackEngine, "a picture of the locomotive facing down-right exists");
            Assert.IsTrue(mover.ShowsBackEngine, "driving back down-right the locomotive faces that way and leads");
            Assert.AreEqual(-1f, mover.Facing);
            frames = 0;
            while (mover.State != TrainState.WaitingForCollection)
            {
                Assert.LessOrEqual(mover.CurrentY, last + 0.0001f, "always moving back towards the station");
                Assert.LessOrEqual(last - mover.CurrentY, 3f, "no teleporting");
                last = mover.CurrentY;
                if (++frames > 3000) Assert.Fail("the train never arrived");
                yield return null;
            }

            Assert.AreEqual(mover.StopY, mover.CurrentY, 0.001f, "stopped at the exact stopping point");
            Assert.AreEqual(0f, mover.CurrentSpeed, 0.001f);
            Assert.AreEqual(TrainPhase.Collecting, train.Train.Phase);
            Assert.AreEqual(count, train.Train.PendingCollectCount);
            for (int i = 0; i < count; i++) Assert.AreEqual(TrainSprites.WagonLook.Loaded, mover.LookOfWagon(i), "the rewards are inside");
            // v0.45.20: it comes back with open yellow wagons, each showing what it brings (its material, or a coin).
            for (int i = 0; i < count; i++)
            {
                Assert.IsTrue(mover.WagonIsReturning(i), $"wagon {i}: the open returning wagon");
                var expected = train.RewardIconFor(i);
                Assert.NotNull(mover.CargoOfWagon(i), $"wagon {i}: its reward shows inside");
                if (expected != null) Assert.AreEqual(expected, mover.CargoOfWagon(i), $"wagon {i}: its material");
            }

            // 5. Collect the rewards one wagon at a time; each is paid once.
            long before = scene.Wallet.Coins;
            Assert.AreEqual(CrateCollectResult.Collected, train.Collect(0));
            Assert.AreEqual(before + train.Train.Crates[0].RewardCoins, scene.Wallet.Coins);
            Assert.AreEqual(CrateCollectResult.NothingToCollect, train.Collect(0), "no second payment");
            Assert.AreEqual(before + train.Train.Crates[0].RewardCoins, scene.Wallet.Coins);
            yield return null;
            Assert.AreEqual(TrainSprites.WagonLook.Empty, mover.LookOfWagon(0));
            Assert.IsNull(mover.CargoOfWagon(0), "collected: the wagon is empty");
            Assert.IsTrue(mover.WagonIsReturning(0), "still the open yellow wagon");
            Assert.NotNull(mover.CargoOfWagon(1), "the others still carry theirs");
            Assert.AreEqual(TrainPhase.Collecting, train.Train.Phase, "the train waits while rewards remain");
            Assert.IsTrue(mover.IsStandingAtPlatform);
            for (int i = 1; i < count; i++) Assert.AreEqual(CrateCollectResult.Collected, train.Collect(i));
            Assert.AreEqual(TrainPhase.Turnaround, train.Train.Phase, "everything collected: into the mountain");

            // 6. It drives to the mountain and goes into the tunnel wagon by wagon; it is not hidden at once.
            yield return Until(() => mover.State == TrainState.DepartingToMountain, "the train to drive to the mountain", note: () =>
                Assert.IsTrue(mover.IsVisible, "it does not disappear when the last reward is collected"));
            bool enteredWhileVisible = false;
            yield return Until(() => mover.State == TrainState.InsideTunnel, "the train to be inside the mountain", note: () =>
            {
                Note();
                if (mover.State == TrainState.EnteringTunnel && mover.IsVisible) enteredWhileVisible = true;
            });
            Assert.IsTrue(enteredWhileVisible, "it was drawn while it went into the tunnel");
            Assert.IsFalse(mover.IsVisible, "completely inside the mountain");
            CollectionAssert.IsSupersetOf(seen, new[] { TrainState.DepartingToMountain, TrainState.EnteringTunnel, TrainState.InsideTunnel });

            // 7. The next train comes out of the same tunnel and the cycle starts again.
            _clock.Advance(content.TrainTurnaroundSeconds * 1000L);
            yield return Until(() => mover.State == TrainState.ReturningFromMountain, "the next train to come out");
            Assert.IsTrue(mover.IsVisible);
            for (int i = 0; i < mover.WagonCount; i++) Assert.AreEqual(TrainSprites.WagonLook.Empty, mover.LookOfWagon(i), "empty boxes");
            yield return Until(() => mover.IsStandingAtPlatform, "the next train at the platform");
            Assert.AreEqual(TrainState.WaitingForLoading, mover.State);
            Assert.AreEqual(mover.StopY, mover.CurrentY, 0.001f);
            Assert.AreEqual(TrainPhase.Loading, train.Train.Phase);
            Assert.AreEqual(0, train.Train.FilledCount, "fresh crates: ready for another loading cycle");
            Assert.AreEqual(0, train.Train.PendingCollectCount);
        }

        [UnityTest]
        public IEnumerator Wagons_ShowTheirCrates_EmptyWhenArriving_CheckWhenTheBarnHasThem_ClosedWhenLoaded()
        {
            yield return LoadTown();
            var scene = UnityEngine.Object.FindAnyObjectByType<TownSceneController>();
            var train = scene.Train;
            var mover = UnityEngine.Object.FindAnyObjectByType<TrainMover>();
            mover.SpeedMultiplier = 6f;
            scene.Progress.AddXp(10_000);

            // Coming out of the mountain: one open empty wagon per crate.
            yield return Until(() => mover.State == TrainState.ReturningFromMountain, "the train to come out");
            int count = train.Train.Crates.Count;
            Assert.Greater(count, 1);
            Assert.AreEqual(count, mover.WagonCount, "one wagon per crate");
            for (int i = 0; i < count; i++) Assert.AreEqual(TrainSprites.WagonLook.Empty, mover.LookOfWagon(i), "empty boxes come out of the mountain");
            Assert.IsTrue(mover.HasPortalMask, "the part of the train still inside the mountain is cut away");
            Assert.GreaterOrEqual(mover.CurrentY, mover.ArrivalStartY - 0.001f, "it starts with its front at the mountain's far edge");
            Assert.Less(mover.ArrivalStartY, mover.PortalY);

            // At the platform the track runs in front of the station: the train is drawn over it.
            mover.SpeedMultiplier = 40f;
            yield return Until(() => mover.IsStandingAtPlatform, "the train at the platform");
            Assert.IsTrue(train.TryGetStationView(out var stationView));
            int stationOrder = stationView.SpriteRenderer.sortingOrder;
            Assert.Greater(mover.WagonOrder(count / 2), stationOrder, "the wagons beside the platform are drawn over the station");
            Assert.Less(mover.transform.Find("Wagon_0").localScale.x, 0.85f, "the wagons fit the track");
            Assert.Less(mover.transform.Find("Locomotive").localScale.x, 0.85f, "and so does the locomotive");

            // Items missing: open and empty; the barn has them: a green check.
            for (int i = 0; i < count; i++)
                Assert.AreEqual(train.HasItemsFor(i) ? TrainSprites.WagonLook.Available : TrainSprites.WagonLook.Empty, mover.LookOfWagon(i), "wagon " + i);
            var first = train.Train.Crates[0];
            while (!train.HasItemsFor(0)) scene.Inventory.TryAdd(first.ItemId, 1);
            yield return null;
            yield return null;
            Assert.AreEqual(TrainSprites.WagonLook.Available, mover.LookOfWagon(0), "the barn has the items: a green check");

            // Loaded: the closed wagon with its lid dropped on; the others are untouched.
            Assert.AreEqual(CrateFillResult.Filled, train.Fill(0));
            yield return null;
            yield return null;
            Assert.AreEqual(TrainSprites.WagonLook.Loaded, mover.LookOfWagon(0));
            for (int i = 1; i < count; i++) Assert.AreNotEqual(TrainSprites.WagonLook.Loaded, mover.LookOfWagon(i));
            Assert.IsTrue(mover.IsCapFalling(0), "the lid is falling onto the loaded wagon");
            Assert.IsFalse(mover.IsCapFalling(1), "only the loaded wagon gets a lid");
            yield return new WaitForSecondsRealtime(0.6f);
            Assert.IsFalse(mover.IsCapFalling(0), "the lid has landed");
            Assert.AreEqual(TrainSprites.WagonLook.Loaded, mover.LookOfWagon(0));
        }

        // ------------------------------------------------------------------ Save and load

        [UnityTest]
        public IEnumerator PartlyLoadedTrain_IsKeptAcrossRestart_AndPaysNoBonus()
        {
            yield return LoadTown();
            var scene = UnityEngine.Object.FindAnyObjectByType<TownSceneController>();
            var mover = UnityEngine.Object.FindAnyObjectByType<TrainMover>();
            mover.SpeedMultiplier = 40f;
            scene.Progress.AddXp(10_000);
            yield return Until(() => mover.IsStandingAtPlatform && scene.Train.Train.Phase == TrainPhase.Loading, "the train at the platform");

            var first = scene.Train.Train.Crates[0];
            scene.Inventory.TryAdd(first.ItemId, first.Amount);
            Assert.AreEqual(CrateFillResult.Filled, scene.Train.Fill(0));
            var crateIds = scene.Train.Train.Crates.Select(c => c.ItemId).ToList();

            yield return Reload();
            scene = UnityEngine.Object.FindAnyObjectByType<TownSceneController>();
            mover = UnityEngine.Object.FindAnyObjectByType<TrainMover>();
            mover.SpeedMultiplier = 40f;
            CollectionAssert.AreEqual(crateIds, scene.Train.Train.Crates.Select(c => c.ItemId).ToList(), "same crates");
            Assert.AreEqual(1, scene.Train.Train.FilledCount);
            Assert.AreEqual(1, scene.Train.Train.PendingCollectCount, "its reward is still waiting");
            Assert.IsTrue(mover.IsStandingAtPlatform, "the train stands at the platform again after loading");
            long coins = scene.Wallet.Coins;
            Assert.IsTrue(scene.Train.SendOff());
            Assert.AreEqual(coins, scene.Wallet.Coins, "no bonus for a partly loaded train");

            // Closed while it travels: nothing drawn on reopening; back when the time has passed.
            yield return Until(() => mover.State == TrainState.Traveling, "the train to leave");
            yield return Reload();
            scene = UnityEngine.Object.FindAnyObjectByType<TownSceneController>();
            mover = UnityEngine.Object.FindAnyObjectByType<TrainMover>();
            mover.SpeedMultiplier = 40f;
            Assert.AreEqual(TrainPhase.Away, scene.Train.Train.Phase);
            Assert.AreEqual(TrainState.Traveling, mover.State);
            Assert.IsFalse(mover.IsVisible);
            _clock.Advance(GameRoot.Current.Context.Content.TrainTravelSeconds * 1000L);
            yield return Until(() => mover.State == TrainState.WaitingForCollection, "the train to be back");
            Assert.AreEqual(1, scene.Train.Train.PendingCollectCount);

            // Closed while the rewards wait: still standing there with the reward on reopening, collected exactly once.
            yield return Reload();
            scene = UnityEngine.Object.FindAnyObjectByType<TownSceneController>();
            mover = UnityEngine.Object.FindAnyObjectByType<TrainMover>();
            Assert.AreEqual(TrainPhase.Collecting, scene.Train.Train.Phase);
            Assert.AreEqual(TrainState.WaitingForCollection, mover.State);
            Assert.IsTrue(mover.IsStandingAtPlatform);
            coins = scene.Wallet.Coins;
            long reward = scene.Train.Train.Crates[0].RewardCoins;
            Assert.AreEqual(CrateCollectResult.Collected, scene.Train.Collect(0));
            Assert.AreEqual(coins + reward, scene.Wallet.Coins);
            Assert.AreEqual(TrainPhase.Turnaround, scene.Train.Train.Phase);

            // Closed inside the mountain: the next train comes out when it is due.
            yield return Reload();
            scene = UnityEngine.Object.FindAnyObjectByType<TownSceneController>();
            mover = UnityEngine.Object.FindAnyObjectByType<TrainMover>();
            mover.SpeedMultiplier = 40f;
            Assert.AreEqual(TrainPhase.Turnaround, scene.Train.Train.Phase);
            Assert.AreEqual(TrainState.InsideTunnel, mover.State);
            Assert.IsFalse(mover.IsVisible);
            _clock.Advance(GameRoot.Current.Context.Content.TrainTurnaroundSeconds * 1000L);
            yield return Until(() => mover.IsStandingAtPlatform && scene.Train.Train.Phase == TrainPhase.Loading, "the next train at the platform");
            Assert.AreEqual(TrainState.WaitingForLoading, mover.State);
        }

        // ------------------------------------------------------------------ The fixed mountain

        [UnityTest]
        public IEnumerator Mountain_IsAFixedLandmark_AtTheRailwaysEnd_AndTheTrackStartsAtIt()
        {
            yield return LoadTown();
            var scene = UnityEngine.Object.FindAnyObjectByType<TownSceneController>();
            var content = GameRoot.Current.Context.Content;
            Assert.IsTrue(content.TryGetBuilding("rail_mountain", out var def), "the mountain is part of the content");
            Assert.IsFalse(def.Movable);
            Assert.IsFalse(def.Removable);
            Assert.IsFalse(def.ShowInShop);
            Assert.AreEqual(new GridCoord(3, 3), def.FootprintSize);

            var mountain = scene.Town.Buildings.Single(b => b.DefinitionId == "rail_mountain");
            var spot = content.StarterBuildings.First(s => s.building == def).origin;
            Assert.AreEqual(new GridCoord(spot.x, spot.y), mountain.Origin);

            scene.Placement.SelectBuilding(mountain.InstanceId);
            Assert.IsFalse(scene.Placement.BeginMoveSelected(), "the mountain can't be moved");
            Assert.IsFalse(scene.Placement.RemoveSelected(), "or removed");
            scene.Placement.Cancel();

            // The track starts at the mountain's far edge: nothing below it, rails from there on.
            var mover = UnityEngine.Object.FindAnyObjectByType<TrainMover>();
            int portal = Mathf.RoundToInt(mover.PortalY);
            Assert.AreEqual(mountain.Origin.Y + 3, portal, "the portal is the mountain's far edge");
            var rails = UnityEngine.Object.FindObjectsByType<UnityEngine.Tilemaps.Tilemap>().First(t => t.name == "RailTilemap");
            int column = 9;
            Assert.IsFalse(rails.HasTile(new Vector3Int(column, portal - 1, 0)), "no rail under the mountain");
            Assert.IsFalse(rails.HasTile(new Vector3Int(column, 2, 0)), "and none beyond it");
            Assert.IsTrue(rails.HasTile(new Vector3Int(column, portal, 0)), "the track starts at the mountain");

            // v0.45.9: two more tracks beside it (away from the station), also from the mountain to the map edge.
            foreach (int extra in new[] { 8, 7 })
            {
                Assert.IsTrue(rails.HasTile(new Vector3Int(extra, portal, 0)), $"track {extra} starts at the mountain");
                Assert.IsTrue(rails.HasTile(new Vector3Int(extra, 47, 0)), $"track {extra} runs to the map edge");
                Assert.IsFalse(rails.HasTile(new Vector3Int(extra, portal - 1, 0)), $"track {extra}: nothing under or beyond the mountain");
                Assert.IsFalse(scene.Town.CanPlace(new GridCoord(extra, portal + 4), new GridCoord(1, 1)) == PlacementResult.Valid,
                    $"nothing can be built on track {extra}");
            }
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
            var scene = UnityEngine.Object.FindAnyObjectByType<TownSceneController>();
            var content = GameRoot.Current.Context.Content;

            var station = scene.Town.Buildings.Single(b => b.DefinitionId == content.TrainStationId);
            var spot = content.StarterBuildings.First(s => s.building != null && s.building.Id == content.TrainStationId).origin;
            Assert.AreEqual(new GridCoord(spot.x, spot.y), station.Origin, "station at its fixed spot");
            Assert.IsTrue(scene.Town.TryGet("cottage_on_spot", out var cottage), "the cottage is kept");
            Assert.AreNotEqual(new GridCoord(10, 19), cottage.Origin, "but moved out of the way");
        }

        // ------------------------------------------------------------------ Helpers

        private static IEnumerator Until(Func<bool> condition, string what, float seconds = 30f, Action note = null)
        {
            float end = Time.realtimeSinceStartup + seconds;
            while (true)
            {
                note?.Invoke();
                if (condition()) yield break;
                if (Time.realtimeSinceStartup > end) Assert.Fail("Timed out waiting for: " + what);
                yield return null;
            }
        }

        /// <summary>Saves, closes the town and opens it again from the save (the app being closed and reopened).</summary>
        private IEnumerator Reload()
        {
            var scene = UnityEngine.Object.FindAnyObjectByType<TownSceneController>();
            scene.SaveNow();
            UnityEngine.Object.DestroyImmediate(GameRoot.Current.gameObject);
            yield return null;
            SceneManager.LoadScene(SceneNames.MainMenu);
            float end = Time.realtimeSinceStartup + 5f;
            while (GameRoot.Current == null && Time.realtimeSinceStartup < end) yield return null;
            Assert.IsTrue(GameRoot.Current.Context.ContinueGame().Succeeded);
            yield return LoadTown();
            yield return null;
        }

        private static IEnumerator LoadTown()
        {
            SceneManager.LoadScene(SceneNames.Town);
            float end = Time.realtimeSinceStartup + 5f;
            while (Time.realtimeSinceStartup < end)
            {
                var c = UnityEngine.Object.FindAnyObjectByType<TownSceneController>();
                if (c != null && c.IsReady) yield break;
                yield return null;
            }

            Assert.Fail("Town scene did not initialise");
        }
    }
}
