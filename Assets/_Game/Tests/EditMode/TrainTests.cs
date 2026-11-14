using System;
using System.Collections.Generic;
using System.Linq;
using NUnit.Framework;
using TownBuilder.Domain;

namespace TownBuilder.Tests
{
    public sealed class TrainTests
    {
        private static IReadOnlyList<TrainCrate> TwoCrates() => new[]
        {
            new TrainCrate("wheat", 4, 12, 2),
            new TrainCrate("bread", 1, 17, 3),
        };

        private static Train LoadingTrain()
        {
            var train = new Train();
            Assert.IsTrue(train.UpdateTurnaround(0, TwoCrates));
            return train;
        }

        private static Inventory Barn()
        {
            var inventory = new Inventory(50);
            inventory.TryAdd("wheat", 4);
            inventory.TryAdd("bread", 1);
            return inventory;
        }

        [Test]
        public void NewTrain_ComesOutOfTheMountain_OnFirstUpdate()
        {
            var train = new Train();
            Assert.AreEqual(TrainPhase.Turnaround, train.Phase);
            Assert.IsFalse(train.IsAtStation);
            Assert.IsTrue(train.UpdateTurnaround(1000, TwoCrates));
            Assert.AreEqual(TrainPhase.Loading, train.Phase);
            Assert.IsTrue(train.IsAtStation);
            Assert.AreEqual(2, train.Crates.Count);
            Assert.IsFalse(train.UpdateTurnaround(2000, TwoCrates), "already here");
        }

        [Test]
        public void Fill_TakesItems_AndOnlyOnce_AndPaysNothingYet()
        {
            var train = LoadingTrain();
            var inventory = new Inventory(50);
            inventory.TryAdd("wheat", 3);
            Assert.AreEqual(CrateFillResult.MissingItems, train.TryFill(0, inventory));
            inventory.TryAdd("wheat", 1);
            Assert.AreEqual(CrateFillResult.Filled, train.TryFill(0, inventory));
            Assert.AreEqual(0, inventory.Count("wheat"), "the items are taken once");
            Assert.AreEqual(CrateFillResult.AlreadyFilled, train.TryFill(0, inventory));
            Assert.AreEqual(CrateFillResult.NoSuchCrate, train.TryFill(5, inventory));
            Assert.AreEqual(1, train.FilledCount);
            Assert.IsFalse(train.AllFilled);
            Assert.IsTrue(train.Crates[0].RewardPending, "its reward waits for the train to come back");
            Assert.AreEqual(1, train.PendingCollectCount);
        }

        [Test]
        public void SendOff_OnlyFromLoading_AndOnlyOnce_KeepsTheCrates()
        {
            var train = LoadingTrain();
            train.TryFill(0, Barn());
            Assert.IsTrue(train.SendOff(1_000, 60_000));
            Assert.AreEqual(TrainPhase.Away, train.Phase);
            Assert.IsFalse(train.IsAtStation);
            Assert.IsFalse(train.SendOff(2_000, 60_000), "can't send it twice");
            Assert.IsFalse(new Train().SendOff(0, 1), "can't send a train that isn't here");
            Assert.AreEqual(2, train.Crates.Count, "the crates stay on the train");
            Assert.AreEqual(CrateFillResult.NotAtStation, train.TryFill(1, Barn()), "nothing is loaded while it is away");
            Assert.AreEqual(30_000, train.RemainingMs(31_000));
        }

        [Test]
        public void Away_ThenBack_WithTheRewardsToCollect()
        {
            var train = LoadingTrain();
            train.TryFill(0, Barn());
            train.SendOff(1_000, 60_000);
            Assert.IsFalse(train.UpdateArrival(60_999));
            Assert.IsTrue(train.UpdateArrival(61_000));
            Assert.AreEqual(TrainPhase.Collecting, train.Phase);
            Assert.IsTrue(train.IsAtStation);
            Assert.IsFalse(train.UpdateArrival(70_000), "arrives once");
            Assert.AreEqual(1, train.PendingCollectCount);
            Assert.AreEqual(CrateFillResult.NotAtStation, train.TryFill(1, Barn()), "no loading while collecting");
        }

        [Test]
        public void Collect_PerCrate_Once_ThenTurnaround_ThenNextTrain()
        {
            var train = LoadingTrain();
            var barn = Barn();
            train.TryFill(0, barn);
            train.TryFill(1, barn);
            train.SendOff(0, 1_000);
            Assert.AreEqual(CrateCollectResult.NotCollecting, train.TryCollect(0, out _), "not before it is back");
            train.UpdateArrival(1_000);

            Assert.AreEqual(CrateCollectResult.Collected, train.TryCollect(0, out var first));
            Assert.AreEqual("wheat", first.ItemId);
            Assert.AreEqual(CrateCollectResult.NothingToCollect, train.TryCollect(0, out _), "a reward is paid once");
            Assert.AreEqual(CrateCollectResult.NoSuchCrate, train.TryCollect(9, out _));
            Assert.IsFalse(train.BeginTurnaround(2_000, 5_000), "one reward is still waiting");

            Assert.AreEqual(CrateCollectResult.Collected, train.TryCollect(1, out _));
            Assert.AreEqual(0, train.PendingCollectCount);
            Assert.IsTrue(train.BeginTurnaround(2_000, 5_000));
            Assert.AreEqual(TrainPhase.Turnaround, train.Phase);
            Assert.AreEqual(0, train.Crates.Count);
            Assert.AreEqual(3_000, train.RemainingMs(4_000));
            Assert.IsFalse(train.UpdateTurnaround(6_999, TwoCrates));
            Assert.IsTrue(train.UpdateTurnaround(7_000, TwoCrates));
            Assert.AreEqual(TrainPhase.Loading, train.Phase);
            Assert.AreEqual(0, train.FilledCount, "fresh crates for the next cycle");
        }

        [Test]
        public void SendingNothing_ComesBackWithNothingToCollect()
        {
            var train = LoadingTrain();
            Assert.IsTrue(train.SendOff(0, 1_000));
            Assert.IsTrue(train.UpdateArrival(1_000));
            Assert.AreEqual(0, train.PendingCollectCount);
            Assert.IsTrue(train.BeginTurnaround(1_000, 0), "nothing to collect: straight into the mountain");
        }

        [Test]
        public void ArriveNow_SkipsTheWait()
        {
            var train = LoadingTrain();
            train.SendOff(0, 60_000);
            Assert.IsTrue(train.ArriveNow(10_000));
            Assert.IsTrue(train.UpdateArrival(10_000));
            Assert.IsFalse(LoadingTrain().ArriveNow(0), "only a travelling train can be called");
        }

        [Test]
        public void Generator_ScalesAmountsByValue_AndPaysMoreThanSelling()
        {
            var candidates = new List<OrderCandidate> { new OrderCandidate("wheat", 2), new OrderCandidate("cake", 205) };
            var crates = TrainCrateGenerator.Generate(candidates, 200, 1.4, 4, new Random(3));
            Assert.AreEqual(200, crates.Count);
            foreach (var c in crates)
            {
                int unit = c.ItemId == "wheat" ? 2 : 205;
                if (c.ItemId == "wheat") Assert.That(c.Amount, Is.InRange(3, 6));
                else Assert.That(c.Amount, Is.InRange(1, 2));
                Assert.Greater(c.RewardCoins, unit * c.Amount, "crates pay more than the barn");
                Assert.GreaterOrEqual(c.RewardXp, 1);
            }

            Assert.IsTrue(crates.Any(c => c.ItemId == "wheat") && crates.Any(c => c.ItemId == "cake"));
            CollectionAssert.IsEmpty(TrainCrateGenerator.Generate(new List<OrderCandidate>(), 6, 1.4, 4, new Random(1)));
        }

        [Test]
        public void Generator_AddsMaterialsToSomeCrates()
        {
            var candidates = new List<OrderCandidate> { new OrderCandidate("wheat", 2) };
            var materials = new[] { "planks", "nails" };
            var crates = TrainCrateGenerator.Generate(candidates, 400, 1.4, 4, new Random(5), materials, 0.35);
            int withMaterial = crates.Count(c => c.MaterialId != null);
            Assert.That(withMaterial, Is.InRange(100, 180), "about 35% of crates");
            Assert.IsTrue(crates.Where(c => c.MaterialId != null).All(c => c.MaterialAmount == 1 && materials.Contains(c.MaterialId)));
            Assert.IsTrue(TrainCrateGenerator.Generate(candidates, 50, 1.4, 4, new Random(5)).All(c => c.MaterialId == null), "none by default");
        }

        [Test]
        public void FullTrainBonus_IsAShareOfCrateCoins()
        {
            Assert.AreEqual(15, TrainCrateGenerator.FullTrainBonus(TwoCrates(), 0.5)); // (12 + 17) * 0.5 = 14.5, rounded up
        }

        [Test]
        public void Restore_KeepsThePhase_AndFixesTrainsWithNothingOnThem()
        {
            var train = new Train();
            train.Restore(TrainPhase.Loading, 0, new[] { new TrainCrate("wheat", 2, 5, 1, filled: true, rewardPending: true) });
            Assert.IsTrue(train.IsAtStation);
            Assert.IsTrue(train.AllFilled);
            Assert.AreEqual(1, train.PendingCollectCount);

            var collecting = new Train();
            collecting.Restore(TrainPhase.Collecting, 0, new[] { new TrainCrate("wheat", 2, 5, 1, filled: true, rewardPending: true) });
            Assert.AreEqual(TrainPhase.Collecting, collecting.Phase);
            Assert.AreEqual(CrateCollectResult.Collected, collecting.TryCollect(0, out _));

            var empty = new Train();
            empty.Restore(TrainPhase.Loading, 0, null);
            Assert.AreEqual(TrainPhase.Turnaround, empty.Phase, "a train with no crates is replaced by one from the mountain");

            var fresh = new Train();
            fresh.Restore(TrainPhase.Away, 0, null);
            Assert.AreEqual(TrainPhase.Turnaround, fresh.Phase, "a new town's first train comes straight out of the mountain");

            var travelling = new Train();
            travelling.Restore(TrainPhase.Away, 5_000, null);
            Assert.AreEqual(TrainPhase.Away, travelling.Phase, "an old save's travelling train keeps its time");
        }

        [Test]
        public void Restore_OldSavesCrates_AreNotPaidAgain()
        {
            // A crate loaded by an older version was paid when it was loaded: it has no reward pending.
            var train = new Train();
            train.Restore(TrainPhase.Loading, 0, new[] { new TrainCrate("wheat", 2, 5, 1, filled: true) });
            Assert.AreEqual(0, train.PendingCollectCount);
            Assert.IsTrue(train.SendOff(0, 0));
            Assert.IsTrue(train.UpdateArrival(0));
            Assert.AreEqual(CrateCollectResult.NothingToCollect, train.TryCollect(0, out _));
            Assert.IsTrue(train.BeginTurnaround(0, 0));
        }
    }
}
