using NUnit.Framework;
using TownBuilder.Domain;

namespace TownBuilder.Tests
{
    /// <summary>v0.45.41: wheat has five pictures; the fourth is shown for the last 30 seconds, the fifth when it is ripe.</summary>
    public sealed class GrowthStagesTests
    {
        private static int Wheat(int seconds) => GrowthStages.IndexFor(seconds / 120f, 5, 120, 30);

        [Test]
        public void NearlyRipePicture_ShowsForTheLastSeconds_RipePictureOnlyWhenRipe()
        {
            Assert.AreEqual(0, Wheat(0));
            Assert.AreEqual(0, Wheat(29));
            Assert.AreEqual(1, Wheat(31));
            Assert.AreEqual(2, Wheat(61));
            Assert.AreEqual(2, Wheat(89), "31 seconds left");
            Assert.AreEqual(3, Wheat(91), "29 seconds left");
            Assert.AreEqual(3, Wheat(119));
            Assert.AreEqual(4, Wheat(120), "ripe");
        }

        [Test]
        public void WithoutTheSetting_GrowingPicturesShareTheTimeEqually()
        {
            Assert.AreEqual(0, GrowthStages.IndexFor(39 / 120f, 4, 120));
            Assert.AreEqual(1, GrowthStages.IndexFor(41 / 120f, 4, 120));
            Assert.AreEqual(2, GrowthStages.IndexFor(119 / 120f, 4, 120));
            Assert.AreEqual(3, GrowthStages.IndexFor(1f, 4, 120));
        }

        [Test]
        public void Corn_FourEqualGrowingPictures_FinalOneWhenTheTimeIsDone()
        {
            int[] seconds = { 0, 74, 76, 149, 151, 224, 226, 299, 300 };
            int[] pictures = { 0, 0, 1, 1, 2, 2, 3, 3, 4 };
            for (int i = 0; i < seconds.Length; i++)
                Assert.AreEqual(pictures[i], GrowthStages.IndexFor(seconds[i] / 300f, 5, 300, 75), seconds[i] + " s");
        }

        [Test]
        public void OnlyFullGrownPlants_MoveInTheWind()
        {
            Assert.IsFalse(GrowthStages.SwaysAt(0f, 5, 120, 30), "1st");
            Assert.IsFalse(GrowthStages.SwaysAt(45 / 120f, 5, 120, 30), "2nd");
            Assert.IsFalse(GrowthStages.SwaysAt(75 / 120f, 5, 120, 30), "3rd");
            Assert.IsTrue(GrowthStages.SwaysAt(100 / 120f, 5, 120, 30), "4th");
            Assert.IsTrue(GrowthStages.SwaysAt(1f, 5, 120, 30), "final");
            Assert.IsFalse(GrowthStages.SwaysAt(119 / 120f, 4, 120), "a crop without a nearly ripe picture: only when ripe");
            Assert.IsTrue(GrowthStages.SwaysAt(1f, 4, 120));
            Assert.IsFalse(GrowthStages.SwaysAt(1f, 0, 120), "no pictures");
        }

        [Test]
        public void Sugarcane_ChangesPictureAt13And7And1MinutesLeft()
        {
            const int total = 1140;
            int[] left = { 780, 420, 60, 0 };
            for (int i = 0; i < left.Length; i++)
            {
                Assert.AreEqual(i, GrowthStages.IndexFor((total - left[i] - 1) / (float)total, 5, total, 60), "a second before");
                Assert.AreEqual(i + 1, GrowthStages.IndexFor((total - left[i] + (i < 3 ? 1 : 0)) / (float)total, 5, total, 60), "then the next one");
            }
        }

        [TestCase(5, 120, 30)]
        [TestCase(5, 300, 75)]
        [TestCase(4, 480, 0)]
        [TestCase(5, 480, 120)]
        [TestCase(5, 1140, 60)]
        [TestCase(2, 3600, 0)]
        public void JumpingToTheStartOfAPicture_ShowsThatPicture(int count, int seconds, int nearlyRipe)
        {
            const long now = 1_700_000_000_000;
            var plots = new FarmPlots();
            plots.TryPlant("f", "crop", seconds * 1000L, now);
            for (int i = 0; i < count; i++)
            {
                Assert.IsTrue(plots.JumpTo("f", GrowthStages.StartOf(i, count, seconds, nearlyRipe), now));
                plots.TryGetCrop("f", out var state);
                Assert.AreEqual(i, GrowthStages.IndexFor(state.Progress(now), count, seconds, nearlyRipe));
                Assert.AreEqual(i == count - 1, state.IsReady(now), "only the last picture can be harvested");
            }

            Assert.IsFalse(plots.JumpTo("empty", 0.5f, now));
        }

        [Test]
        public void OddValues_AreSafe()
        {
            Assert.AreEqual(-1, GrowthStages.IndexFor(0.5f, 0, 120));
            Assert.AreEqual(0, GrowthStages.IndexFor(0f, 1, 120));
            Assert.AreEqual(0, GrowthStages.IndexFor(0.5f, 2, 120, 30), "one growing picture");
            Assert.AreEqual(0, GrowthStages.IndexFor(-1f, 5, 120, 30), "clock set back");
            Assert.AreEqual(3, GrowthStages.IndexFor(0f, 5, 20, 30), "a crop shorter than the setting");
        }
    }
}
