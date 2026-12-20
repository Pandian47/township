using NUnit.Framework;
using TownBuilder.Domain;

namespace TownBuilder.Tests
{
    /// <summary>v0.45.36: dragging a seed across fields plants each empty field it passes over, once.</summary>
    public sealed class SowingStrokeTests
    {
        [Test]
        public void EachField_IsTriedOncePerStroke()
        {
            var stroke = new SowingStroke("wheat");
            Assert.AreEqual("wheat", stroke.CropId);
            Assert.IsTrue(stroke.ShouldTry("field_1"));
            stroke.Record(SowOutcome.Planted);
            Assert.IsFalse(stroke.ShouldTry("field_1"), "the finger is still over the same field");
            Assert.IsTrue(stroke.ShouldTry("field_2"));
            stroke.Record(SowOutcome.Planted);
            Assert.IsFalse(stroke.ShouldTry("field_1"), "coming back to a field does not try it again");
            Assert.AreEqual(2, stroke.Planted);
        }

        [Test]
        public void NoField_IsNeverTried()
        {
            var stroke = new SowingStroke("wheat");
            Assert.IsFalse(stroke.ShouldTry(null));
            Assert.IsFalse(stroke.ShouldTry(string.Empty));
        }

        [Test]
        public void Skipped_CarriesOn_Stop_EndsTheStroke()
        {
            var stroke = new SowingStroke("corn");
            Assert.IsTrue(stroke.ShouldTry("growing"));
            stroke.Record(SowOutcome.Skipped);
            Assert.IsFalse(stroke.Stopped);
            Assert.IsTrue(stroke.ShouldTry("empty"));
            stroke.Record(SowOutcome.Planted);
            Assert.IsTrue(stroke.ShouldTry("another"));
            stroke.Record(SowOutcome.StopStroke); // out of coins
            Assert.IsTrue(stroke.Stopped);
            Assert.IsFalse(stroke.ShouldTry("one_more"), "nothing more is planted until the finger lifts");
            Assert.AreEqual(1, stroke.Planted);
        }

        [Test]
        public void StepsBetween_WalksTheFingerPathInSmallSteps()
        {
            Assert.AreEqual(1, SowingStroke.StepsBetween(0f, 0f, 0f, 0f), "no movement: just the point itself");
            Assert.AreEqual(1, SowingStroke.StepsBetween(10f, 10f, 20f, 10f, 24f));
            Assert.AreEqual(5, SowingStroke.StepsBetween(0f, 0f, 120f, 0f, 24f));
            Assert.AreEqual(5, SowingStroke.StepsBetween(0f, 0f, 60f, 80f, 20f), "100 px diagonal");
            Assert.AreEqual(1, SowingStroke.StepsBetween(0f, 0f, 500f, 0f, 0f), "no spacing: one step");
        }
    }
}
