using NUnit.Framework;
using TownBuilder.Domain;

namespace TownBuilder.Tests
{
    /// <summary>v0.45.37: dragging the sickle harvests each ripe field it passes over, once, until the barn is full.</summary>
    public sealed class HarvestStrokeTests
    {
        [Test]
        public void EachPlot_IsTriedOncePerStroke()
        {
            var stroke = new HarvestStroke();
            Assert.IsTrue(stroke.ShouldTry("field_1"));
            stroke.Record(HarvestOutcome.Harvested);
            Assert.IsFalse(stroke.ShouldTry("field_1"), "the finger is still over the same field");
            Assert.IsTrue(stroke.ShouldTry("tree_1"));
            stroke.Record(HarvestOutcome.Harvested);
            Assert.IsFalse(stroke.ShouldTry("tree_1"), "a tree that regrew at once is not picked twice in one stroke");
            Assert.AreEqual(2, stroke.Harvested);
        }

        [Test]
        public void NoPlot_IsNeverTried()
        {
            var stroke = new HarvestStroke();
            Assert.IsFalse(stroke.ShouldTry(null));
            Assert.IsFalse(stroke.ShouldTry(string.Empty));
        }

        [Test]
        public void Skipped_CarriesOn_FullBarn_EndsTheStroke()
        {
            var stroke = new HarvestStroke();
            Assert.IsTrue(stroke.ShouldTry("a"));
            stroke.Record(HarvestOutcome.Skipped);
            Assert.IsFalse(stroke.Stopped);
            Assert.IsTrue(stroke.ShouldTry("b"));
            stroke.Record(HarvestOutcome.Harvested);
            Assert.IsTrue(stroke.ShouldTry("c"));
            stroke.Record(HarvestOutcome.StopStroke);
            Assert.IsTrue(stroke.Stopped);
            Assert.IsFalse(stroke.ShouldTry("d"), "nothing more is harvested until the finger lifts");
            Assert.AreEqual(1, stroke.Harvested);
        }
    }
}
