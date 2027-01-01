using NUnit.Framework;
using TownBuilder.Domain;

namespace TownBuilder.Tests
{
    /// <summary>v0.45.36: the crop bar shows unlocked crops and, in grey, only the crops of the next level.</summary>
    public sealed class UnlockPreviewTests
    {
        [Test]
        public void NextLevel_IsTheLowestLockedLevel()
        {
            Assert.AreEqual(2, UnlockPreview.NextLevel(new[] { 4, 2, 7 }));
            Assert.AreEqual(4, UnlockPreview.NextLevel(new[] { 4, 7, 4 }));
            Assert.IsNull(UnlockPreview.NextLevel(new int[0]), "nothing locked");
            Assert.IsNull(UnlockPreview.NextLevel(null));
        }

        [Test]
        public void Shown_UnlockedAndNextLevelOnly()
        {
            int? next = 2;
            Assert.IsTrue(UnlockPreview.IsShown(true, 1, next));
            Assert.IsTrue(UnlockPreview.IsShown(false, 2, next), "the next level's crop, in grey");
            Assert.IsFalse(UnlockPreview.IsShown(false, 4, next), "further levels stay hidden");
            Assert.IsTrue(UnlockPreview.IsShown(true, 1, null));
        }
    }
}
