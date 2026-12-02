using NUnit.Framework;
using TownBuilder.Domain;

namespace TownBuilder.Tests
{
    /// <summary>v0.45.17-18: the camera's view stays on the map (in grid space, so the map may be longer one way).</summary>
    public sealed class DiamondViewTests
    {
        private const double Aspect = 16.0 / 9.0;

        // The isometric grid: one cell along X is (0.5, 0.25) on screen, along Y (-0.5, 0.25).
        private static DiamondView Map(int w, int h) => new DiamondView(0, 0, 0.5, 0.25, -0.5, 0.25, 0, 0, w, h);

        [Test]
        public void GridRoundTrip()
        {
            var m = Map(48, 36);
            var (x, y) = m.ToWorld(10, 7);
            var (u, v) = m.ToGrid(x, y);
            Assert.AreEqual(10, u, 1e-9);
            Assert.AreEqual(7, v, 1e-9);
        }

        [Test]
        public void ZoomOut_StopsWhereTheViewStillFits()
        {
            var m = Map(36, 36);
            double hh = m.MaxHalfHeight(Aspect);
            Assert.That(hh, Is.InRange(4.7, 4.8), "about 4.77 for a 16:9 screen on a 36 x 36 map");
            var (cx, cy) = m.ToWorld(18, 18);
            Assert.IsTrue(m.Fits(cx, cy, hh * Aspect, hh), "fits at the middle");
            Assert.IsFalse(m.Fits(cx, cy, hh * 1.05 * Aspect, hh * 1.05), "a little more does not");
        }

        [Test]
        public void Panning_TowardsAnySide_KeepsTheViewOnTheLand()
        {
            foreach (var m in new[] { Map(36, 36), Map(48, 36) })
            {
                double hh = 2.5, hw = hh * Aspect;
                foreach (var (x, y) in new[] { (100.0, 0.0), (-100.0, 0.0), (0.0, 100.0), (0.0, -100.0), (40.0, 30.0), (-25.0, -12.0) })
                {
                    var (cx, cy) = m.Clamp(x, y, hw, hh);
                    Assert.IsTrue(m.Fits(cx, cy, hw, hh), $"towards ({x}, {y}) on a {m.MaxU} x {m.MaxV} map");
                }
            }
        }

        [Test]
        public void ALongerMap_LetsTheViewGoFurtherTowardsTheTopRight()
        {
            double hh = 2.5, hw = hh * Aspect;
            var square = Map(36, 36).Clamp(100, 50, hw, hh);
            var longer = Map(48, 36).Clamp(100, 50, hw, hh);
            Assert.Greater(longer.x, square.x + 2, "further right");
            Assert.Greater(longer.y, square.y + 1, "and further up");
        }

        [Test]
        public void InsideAlready_Unchanged_AndTooBig_GoesToTheMiddle()
        {
            var m = Map(36, 36);
            var (x, y) = m.ToWorld(18, 18);
            var c = m.Clamp(x + 0.5, y + 0.2, 1, 0.5);
            Assert.AreEqual(x + 0.5, c.x, 1e-9);
            Assert.AreEqual(y + 0.2, c.y, 1e-9);
            var mid = m.Clamp(5, 3, 40, 20);
            Assert.AreEqual(x, mid.x, 1e-9);
            Assert.AreEqual(y, mid.y, 1e-9);
        }
    }
}
