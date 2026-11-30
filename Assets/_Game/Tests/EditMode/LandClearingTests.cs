using System.Linq;
using NUnit.Framework;
using TownBuilder.Domain;

namespace TownBuilder.Tests
{
    /// <summary>v0.43.8: clearing bought land (durations, difficulty, states, several at once, offline time, finish now).</summary>
    public sealed class LandClearingTests
    {
        private const long Min = 60_000, Hour = 60 * Min;
        private static readonly ClearingRules Rules = ClearingRules.Default;

        private static LandPlots Land()
        {
            var land = new LandPlots(new GridRect(0, 0, 36, 36), 3, new PlotCoord(4, 4), new PlotCoord(7, 7));
            land.InitializeDefault(null);
            return land;
        }

        [Test]
        public void BaseTime_FollowsTheLevelBands_Interpolated()
        {
            Assert.AreEqual(5, Rules.BaseMinutes(1), 1e-9);
            Assert.AreEqual(20, Rules.BaseMinutes(5), 1e-9);
            Assert.AreEqual(12.5, Rules.BaseMinutes(3), 1e-9, "halfway through 5-20 min");
            Assert.AreEqual(20, Rules.BaseMinutes(6), 1e-9);
            Assert.AreEqual(60, Rules.BaseMinutes(11), 1e-9);
            Assert.AreEqual(180, Rules.BaseMinutes(21), 1e-9);
            Assert.AreEqual(96 * 60, Rules.BaseMinutes(101), 1e-9);
            Assert.AreEqual(120 * 60, Rules.BaseMinutes(500), 1e-9, "beyond the last band: its top");
        }

        [Test]
        public void FinalTime_IsBaseTimesDifficulty_RoundedTo5Minutes_Capped()
        {
            Assert.AreEqual(5 * Min, Rules.DurationMs(1, PlotDifficulty.Easy));
            Assert.AreEqual(5 * Min, Rules.DurationMs(1, PlotDifficulty.Medium), "5.75 min rounds to 5");
            Assert.AreEqual(5 * Min, Rules.DurationMs(1, PlotDifficulty.Hard), "6.5 min rounds to 5");
            Assert.AreEqual(25 * Min, Rules.DurationMs(5, PlotDifficulty.Hard), "20 x 1.3 = 26 → 25");
            Assert.AreEqual(70 * Min, Rules.DurationMs(11, PlotDifficulty.Medium), "60 x 1.15 = 69 → 70");
            Assert.AreEqual(120 * Hour, Rules.DurationMs(200, PlotDifficulty.Hard), "never more than 120 hours");
            for (int level = 1; level <= 130; level++)
            foreach (PlotDifficulty d in System.Enum.GetValues(typeof(PlotDifficulty)))
            {
                long ms = Rules.DurationMs(level, d);
                Assert.AreEqual(0, ms % (5 * Min), $"level {level} {d}: whole 5 minutes");
                Assert.That(ms, Is.InRange(5 * Min, 120 * Hour));
            }
        }

        [Test]
        public void Settings_ChangeTheTimes()
        {
            var fast = new ClearingRules(new[] { new ClearingBand(1, 10, 10, 10) }, easy: 2);
            Assert.AreEqual(20 * Min, fast.DurationMs(4, PlotDifficulty.Easy));
        }

        [Test]
        public void Difficulty_IsTheSameEveryTime_AndHarderFurtherOut()
        {
            var p = new PlotCoord(2, 9);
            Assert.AreEqual(Rules.DifficultyFor(p, 1), Rules.DifficultyFor(p, 1));
            int Hard(int ring) => Enumerable.Range(0, 12).SelectMany(x => Enumerable.Range(0, 12).Select(y => new PlotCoord(x, y)))
                .Count(q => Rules.DifficultyFor(q, ring) == PlotDifficulty.Hard);
            Assert.Less(Hard(1), Hard(4), "outer rings have more hard plots");
            var all = Enumerable.Range(0, 12).SelectMany(x => Enumerable.Range(0, 12).Select(y => Rules.DifficultyFor(new PlotCoord(x, y), 1))).ToList();
            Assert.IsTrue(all.Contains(PlotDifficulty.Easy) && all.Contains(PlotDifficulty.Medium) && all.Contains(PlotDifficulty.Hard));
        }

        [Test]
        public void Countdown_Format()
        {
            Assert.AreEqual("1D 12H", ClearingRules.Format(36 * Hour));
            Assert.AreEqual("10H 22M", ClearingRules.Format(10 * Hour + 22 * Min));
            Assert.AreEqual("32M 15S", ClearingRules.Format(32 * Min + 15_000));
            Assert.AreEqual("59S", ClearingRules.Format(59_000));
            Assert.AreEqual("0S", ClearingRules.Format(0));
        }

        [Test]
        public void Buying_StartsClearing_NothingBuildable_ThenUnlockedOnce()
        {
            var land = Land();
            var plot = land.PlotsForSale().First();
            Assert.AreEqual(PlotState.AvailableForPurchase, land.StateOf(plot, 0));
            Assert.AreEqual(PlotState.Locked, land.StateOf(new PlotCoord(0, 0), 0));
            int bought = 0, finished = 0;
            land.PlotBought += _ => bought++;
            land.ClearingFinished += _ => finished++;

            Assert.IsTrue(land.BuyWithClearing(plot, new LandClearing(plot, PlotDifficulty.Easy, 3, 10 * Min, 1_000)));
            Assert.IsFalse(land.BuyWithClearing(plot, new LandClearing(plot, PlotDifficulty.Easy, 3, 10 * Min, 1_000)), "only once");
            Assert.AreEqual(1, bought);
            Assert.AreEqual(PlotState.ClearingInProgress, land.StateOf(plot, 1_000 + 5 * Min));
            Assert.IsFalse(land.IsCellUnlocked(land.PlotOrigin(plot)), "no building while clearing");
            Assert.IsFalse(land.IsForSale(plot));
            Assert.IsTrue(land.TryGetClearing(plot, out var c));
            Assert.AreEqual(0.5, c.Progress(1_000 + 5 * Min), 1e-9);
            Assert.AreEqual(5 * Min, c.RemainingMs(1_000 + 5 * Min));

            Assert.AreEqual(0, land.CompleteDue(1_000 + 9 * Min).Count);
            Assert.AreEqual(PlotState.ClearingCompleted, land.StateOf(plot, 1_000 + 10 * Min));
            Assert.AreEqual(1, land.CompleteDue(1_000 + 10 * Min).Count);
            Assert.AreEqual(0, land.CompleteDue(1_000 + 20 * Min).Count, "idempotent");
            Assert.AreEqual(1, finished);
            Assert.AreEqual(PlotState.Unlocked, land.StateOf(plot, 0));
            Assert.IsTrue(land.IsCellUnlocked(land.PlotOrigin(plot)));
        }

        [Test]
        public void SeveralPlots_ClearIndependently_AndLandBeingClearedOpensItsNeighbours()
        {
            var land = Land();
            var plots = land.PlotsForSale().Take(3).ToList();
            for (int i = 0; i < plots.Count; i++)
                Assert.IsTrue(land.BuyWithClearing(plots[i], new LandClearing(plots[i], PlotDifficulty.Easy, 1, (i + 1) * 10 * Min, 0)));
            Assert.AreEqual(3, land.Clearings.Count);
            Assert.AreEqual(1, land.CompleteDue(15 * Min).Count);
            Assert.AreEqual(2, land.Clearings.Count);
            Assert.AreEqual(2, land.CompleteDue(60 * Min).Count);

            var fresh = Land();
            var first = fresh.PlotsForSale().First();
            fresh.BuyWithClearing(first, new LandClearing(first, PlotDifficulty.Easy, 1, Hour, 0));
            var beyond = new PlotCoord(first.X + (first.X < 4 ? -1 : first.X > 7 ? 1 : 0), first.Y + (first.Y < 4 ? -1 : first.Y > 7 ? 1 : 0));
            Assert.IsTrue(fresh.IsForSale(beyond), "the next plot out can be bought while this one clears");
        }

        [Test]
        public void Collect_OnlyWhenTheTimeIsUp_AndOnce()
        {
            var land = Land();
            var plot = land.PlotsForSale().First();
            land.BuyWithClearing(plot, new LandClearing(plot, PlotDifficulty.Easy, 1, 10 * Min, 0));
            Assert.IsFalse(land.Collect(plot, 9 * Min), "still clearing");
            Assert.IsEmpty(land.ReadyToCollect(9 * Min).ToList());
            Assert.AreEqual(PlotState.ClearingCompleted, land.StateOf(plot, 10 * Min), "time up: waiting for a tap");
            Assert.AreEqual(new[] { plot }, land.ReadyToCollect(10 * Min).ToList());
            Assert.IsTrue(land.IsClearing(plot), "nothing is handed over by itself");
            Assert.IsTrue(land.Collect(plot, 10 * Min));
            Assert.IsTrue(land.IsOwned(plot));
            Assert.IsFalse(land.Collect(plot, 11 * Min), "only once");
        }

        [Test]
        public void OfflineTime_Counts_AndFinishNowUnlocks()
        {
            var land = Land();
            var plot = land.PlotsForSale().First();
            var saved = new LandClearing(plot, PlotDifficulty.Hard, 12, 2 * Hour, 1_000);
            land.RestoreClearings(new[] { saved });
            Assert.AreEqual(Hour, saved.RemainingMs(1_000 + Hour), "an hour passed while closed");
            Assert.AreEqual(1, land.CompleteDue(1_000 + 3 * Hour).Count, "finished while closed");

            var other = land.PlotsForSale().First();
            land.BuyWithClearing(other, new LandClearing(other, PlotDifficulty.Easy, 1, 5 * Hour, 0));
            Assert.AreEqual(20, Rules.GemCost(5 * Hour), "4 gems per hour");
            Assert.AreEqual(1, Rules.GemCost(1_000), "at least 1");
            Assert.IsTrue(land.FinishNow(other));
            Assert.IsFalse(land.FinishNow(other));
            Assert.IsTrue(land.IsOwned(other));
        }

        [Test]
        public void ClearingTimers_SurviveSaveAndLoad()
        {
            var land = Land();
            var plot = land.PlotsForSale().First();
            land.BuyWithClearing(plot, new LandClearing(plot, PlotDifficulty.Medium, 7, 45 * Min, 12_345));
            var town = new Town(new GridRect(0, 0, 36, 36));
            var save = NewGameFactory.Create(0, 0, 0);
            TownSaveMapper.WriteLand(save, land);
            Assert.AreEqual(1, save.land.clearing.Count);

            var loaded = new LandPlots(new GridRect(0, 0, 36, 36), 3, new PlotCoord(4, 4), new PlotCoord(7, 7));
            TownSaveMapper.LoadLand(save, town, loaded);
            Assert.IsTrue(loaded.TryGetClearing(plot, out var c));
            Assert.AreEqual(PlotDifficulty.Medium, c.Difficulty);
            Assert.AreEqual(7, c.LevelAtPurchase);
            Assert.AreEqual(45 * Min, c.DurationMs);
            Assert.AreEqual(12_345, c.StartUnixMs);
            Assert.IsFalse(loaded.IsOwned(plot));
        }
    }
}
