using NUnit.Framework;
using TownBuilder.Domain;

namespace TownBuilder.Tests
{
    /// <summary>v0.45.0: the loading bar.</summary>
    public sealed class LoadingProgressTests
    {
        [Test]
        public void NeverRunsAheadOfTheRealLoading()
        {
            var p = new LoadingProgress(0f, 100f);
            p.Step(1f, 0.4f);
            Assert.AreEqual(0.4f, p.Shown, 0.001f);
            Assert.IsFalse(p.Finished);
        }

        [Test]
        public void StaysUpForTheMinimumTime_EvenWhenLoadedAtOnce()
        {
            var p = new LoadingProgress(2f, 100f);
            p.Step(1f, 1f);
            Assert.AreEqual(0.5f, p.Shown, 0.001f);
            Assert.IsFalse(p.Finished);
            p.Step(1f, 1f);
            Assert.IsTrue(p.Finished);
        }

        [Test]
        public void FillsSmoothly_AndNeverGoesBack()
        {
            var p = new LoadingProgress(0f, 0.5f);
            p.Step(0.5f, 1f);
            Assert.AreEqual(0.25f, p.Shown, 0.001f, "at most 0.5 of the bar per second");
            p.Step(0.1f, 0.1f);
            Assert.AreEqual(0.25f, p.Shown, 0.001f, "a lower reading never moves the bar back");
            for (int i = 0; i < 20; i++) p.Step(0.1f, 1f);
            Assert.IsTrue(p.Finished);
        }

        [Test]
        public void UnityProgress_NinetyPercentIsLoaded()
        {
            Assert.AreEqual(0f, LoadingProgress.FromUnityProgress(0f));
            Assert.AreEqual(0.5f, LoadingProgress.FromUnityProgress(0.45f), 0.001f);
            Assert.AreEqual(1f, LoadingProgress.FromUnityProgress(0.9f), 0.001f);
            Assert.AreEqual(1f, LoadingProgress.FromUnityProgress(1f));
        }
    }
}
