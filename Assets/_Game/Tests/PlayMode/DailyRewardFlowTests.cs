using System.Collections;
using System.IO;
using NUnit.Framework;
using TownBuilder.Domain;
using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.TestTools;

namespace TownBuilder.Tests
{
    /// <summary>Milestone 7 step 1: daily reward end to end.</summary>
    public sealed class DailyRewardFlowTests
    {
        private const long DayMs = 86_400_000L;
        private string _saveDir;
        private ManualClock _clock;

        [SetUp]
        public void SetUp()
        {
            if (GameRoot.Current != null) Object.DestroyImmediate(GameRoot.Current.gameObject);
            _saveDir = Path.Combine(Path.GetTempPath(), "TownBuilderDailyTests", System.Guid.NewGuid().ToString("N"));
            GameRoot.SaveDirectoryOverride = _saveDir;
            _clock = new ManualClock(1_700_000_000_000);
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
        public IEnumerator NewTown_OpensCalendar_ClaimPaysDay1_OncePerDay()
        {
            yield return LoadTown();
            var scene = Object.FindAnyObjectByType<TownSceneController>();
            var daily = scene.Daily;
            var content = GameRoot.Current.Context.Content;
            var dialog = Object.FindAnyObjectByType<DailyRewardDialog>();
            Assert.AreEqual(5, content.DailyRewards.Count, "a 5-day calendar is set up (the window says: play 5 days in a row)");
            Assert.IsTrue(dialog.IsOpen, "the calendar opens by itself when a reward is waiting");
            Assert.IsTrue(daily.CanClaim);
            Assert.AreEqual(0, daily.TodayIndex);

            long coins = scene.Wallet.Coins;
            Assert.IsTrue(daily.Claim());
            Assert.AreEqual(coins + content.DailyRewards[0].coins, scene.Wallet.Coins);
            Assert.IsFalse(daily.CanClaim);
            Assert.IsFalse(daily.Claim(), "only once per day");

            _clock.Advance(DayMs);
            Assert.IsTrue(daily.CanClaim, "next day");
            Assert.AreEqual(1, daily.TodayIndex, "day 2 follows");
        }

        [UnityTest]
        public IEnumerator Window_ShowsTodayClaimedAndLockedDays_AndTheChestOnTheLastDay()
        {
            yield return LoadTown();
            var scene = Object.FindAnyObjectByType<TownSceneController>();
            var dialog = Object.FindAnyObjectByType<DailyRewardDialog>();
            var content = GameRoot.Current.Context.Content;
            int last = content.DailyRewards.Count - 1;
            Assert.AreEqual(5, dialog.CardCount, "the window draws five day cards");

            // Day 1 is waiting: its card has the TODAY ribbon and a Claim button, the other days are locked.
            Assert.IsTrue(dialog.ShowsTodayRibbon(0));
            Assert.IsTrue(dialog.ShowsClaim(0));
            Assert.IsFalse(dialog.IsDone(0));
            for (int i = 1; i <= last; i++)
            {
                Assert.IsTrue(dialog.IsLocked(i), $"day {i + 1} is locked");
                Assert.IsFalse(dialog.ShowsClaim(i));
                Assert.IsFalse(dialog.ShowsTodayRibbon(i));
            }

            Assert.AreNotEqual(dialog.IconOf(0), dialog.IconOf(last), "the last day (the main reward) shows the chest");

            // Pressing Claim on the card pays the reward and turns the card into a tick.
            long coins = scene.Wallet.Coins;
            dialog.ClickClaim(0);
            Assert.AreEqual(coins + content.DailyRewards[0].coins, scene.Wallet.Coins);
            Assert.IsTrue(dialog.IsDone(0), "claimed: a tick");
            Assert.IsFalse(dialog.ShowsClaim(0));
            Assert.IsFalse(dialog.ShowsTodayRibbon(0));
            Assert.IsTrue(dialog.IsLocked(1), "tomorrow stays locked until tomorrow");

            // Next day: day 1 stays ticked, day 2 is today.
            _clock.Advance(DayMs);
            dialog.Open();
            Assert.IsTrue(dialog.IsDone(0));
            Assert.IsTrue(dialog.ShowsClaim(1));
            Assert.IsTrue(dialog.ShowsTodayRibbon(1));
            Assert.IsTrue(dialog.IsLocked(2));
        }

        [Test]
        public void Describe_IsShort_CoinsFirstThenTheRest()
        {
            Assert.AreEqual("50 coins", DailyRewardDialog.Describe(new DailyRewardEntry { coins = 50 }));
            Assert.AreEqual("2 gems", DailyRewardDialog.Describe(new DailyRewardEntry { gems = 2 }));
            Assert.AreEqual("300 coins\n1 gem",DailyRewardDialog.Describe(new DailyRewardEntry { coins = 300, gems = 1 }));
        }

        [UnityTest]
        public IEnumerator Streak_IsSaved_AndMaterialsGoToTheBarn()
        {
            yield return LoadTown();
            var scene = Object.FindAnyObjectByType<TownSceneController>();
            var content = GameRoot.Current.Context.Content;
            for (int day = 0; day < 3; day++)
            {
                Assert.IsTrue(scene.Daily.Claim(), $"day {day + 1}");
                _clock.Advance(DayMs);
            }

            var day3 = content.DailyRewards[2];
            Assert.IsNotNull(day3.material, "day 3 pays a building material");
            Assert.AreEqual(day3.materialAmount, scene.Inventory.Count(day3.material.Id));

            // Restart: the streak continues at day 4.
            scene.SaveNow();
            Object.DestroyImmediate(GameRoot.Current.gameObject);
            yield return null;
            SceneManager.LoadScene(SceneNames.MainMenu);
            float end = Time.realtimeSinceStartup + 5f;
            while (GameRoot.Current == null && Time.realtimeSinceStartup < end) yield return null;
            Assert.IsTrue(GameRoot.Current.Context.ContinueGame().Succeeded);
            yield return LoadTown();
            scene = Object.FindAnyObjectByType<TownSceneController>();
            Assert.IsTrue(scene.Daily.CanClaim);
            Assert.AreEqual(3, scene.Daily.TodayIndex, "day 4 is next");

            // Skipping a day starts over.
            _clock.Advance(DayMs);
            Assert.AreEqual(0, scene.Daily.TodayIndex, "missed a day: back to day 1");
        }

        [UnityTest]
        public IEnumerator DevAllowClaimAgain_LetsTodayBeClaimedAgain()
        {
            yield return LoadTown();
            var daily = Object.FindAnyObjectByType<TownSceneController>().Daily;
            Assert.IsTrue(daily.Claim());
            Assert.IsFalse(daily.CanClaim);
            daily.DevAllowClaimAgain();
            Assert.IsTrue(daily.CanClaim);
            Assert.AreEqual(1, daily.TodayIndex, "the streak carries on");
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
