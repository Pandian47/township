using System.Linq;
using NUnit.Framework;
using TownBuilder.EditorTools;

namespace TownBuilder.Tests
{
    /// <summary>v0.43.6: the forest pictures for land not bought yet.</summary>
    public sealed class ForestArtTests
    {
        [Test]
        public void EveryKind_HasAPictureForEverySeason_StandingOnItsFoot()
        {
            Assert.AreEqual(System.Enum.GetValues(typeof(LockedForest.Kind)).Length, ForestArt.Kinds.Length, "one picture set per kind");
            foreach (var kind in ForestArt.Kinds)
            {
                var set = ForestArt.Load(kind);
                Assert.AreEqual(4, set.Length, kind);
                Assert.IsTrue(set.All(s => s != null), $"{kind}: a picture for each season");
                if (kind == "pond") continue;
                Assert.Less(set[0].pivot.y / set[0].rect.height, 0.2f, $"{kind}: pivot at its foot (for depth sorting)");
            }
        }
    }
}
