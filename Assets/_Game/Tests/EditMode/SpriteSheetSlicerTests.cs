using System.Linq;
using NUnit.Framework;
using TownBuilder.EditorTools;

namespace TownBuilder.Tests
{
    /// <summary>v0.43.0: finding the frames of a sprite sheet whose frames have different sizes (no grid).</summary>
    public sealed class SpriteSheetSlicerTests
    {
        private const int W = 300, H = 200;

        private static void Ellipse(byte[] a, float cx, float cy, float rx, float ry)
        {
            for (int y = 0; y < H; y++)
            for (int x = 0; x < W; x++)
            {
                float dx = (x + 0.5f - cx) / rx, dy = (y + 0.5f - cy) / ry;
                if (dx * dx + dy * dy <= 1f) a[y * W + x] = 255;
            }
        }

        private static void Box(byte[] a, int x0, int y0, int x1, int y1, byte value = 255)
        {
            for (int y = y0; y < y1; y++)
            for (int x = x0; x < x1; x++)
                a[y * W + x] = value;
        }

        /// <summary>Two rows of differently sized frames; two frames on row 2 touch, and a loose dot sits next to frame 3.</summary>
        private static byte[] Sheet()
        {
            var a = new byte[W * H];
            Ellipse(a, 30, 35, 20, 25);   // 0
            Ellipse(a, 100, 34, 30, 22);  // 1
            Ellipse(a, 172, 37, 22, 27);  // 2
            Box(a, 198, 36, 201, 39);     // loose dot 4 px right of frame 2
            Ellipse(a, 35, 135, 25, 25);  // 3 ┐ touching through a thin neck
            Ellipse(a, 87, 135, 25, 25);  // 4 ┘
            Box(a, 58, 134, 64, 136);
            Ellipse(a, 175, 133, 25, 24); // 5
            Box(a, 240, 120, 262, 150, 40); // 6: faint (alpha 40) but still a frame
            return a;
        }

        [Test]
        public void FindsEveryFrame_InReadingOrder_WithoutAGrid()
        {
            var r = SpriteSheetSlicer.Detect(Sheet(), W, H);
            Assert.AreEqual(7, r.Frames.Count);
            float[] centresX = r.Frames.Select(f => (f.X0 + f.X1) * 0.5f).ToArray();
            Assert.Less(centresX[0], centresX[1]);
            Assert.Less(centresX[1], centresX[2]);
            Assert.Less(r.Frames[2].Y1, r.Frames[3].Y0, "row 1 before row 2");
            Assert.Less(centresX[3], centresX[4]);
            Assert.Less(centresX[4], centresX[5]);
            Assert.Less(centresX[5], centresX[6]);
            Assert.AreEqual(Enumerable.Range(0, 7), r.Frames.Select(f => f.Index));
        }

        [Test]
        public void TouchingFrames_AreSplit_AndLooseBitsJoinTheirFrame()
        {
            var r = SpriteSheetSlicer.Detect(Sheet(), W, H);
            Assert.AreEqual(1, r.SplitBlobs);
            Assert.AreEqual(1, r.JoinedBits);
            var left = r.Frames[3];
            var right = r.Frames[4];
            Assert.Less(left.X1, 70, "the left one ends around the neck");
            Assert.Greater(right.X0, 55);
            Assert.AreEqual(201, r.Frames[2].X1, "the dot belongs to frame 2");

            // No pixel is lost or shared: every opaque pixel has exactly one frame.
            var alpha = Sheet();
            int opaque = alpha.Count(v => v > 0);
            Assert.AreEqual(opaque, r.Frames.Sum(f => f.Pixels));
            for (int p = 0; p < alpha.Length; p++) Assert.AreEqual(alpha[p] > 0, r.Labels[p] > 0);
        }

        [Test]
        public void Register_FindsTheShiftThatOverlaysTwoFrames()
        {
            // The same body twice; the second has a tail sticking out on the left, so its box starts 12 px further left.
            var a = new byte[W * H];
            Ellipse(a, 60, 60, 30, 20);
            Ellipse(a, 200, 60, 30, 20);
            Box(a, 158, 58, 170, 62);
            var r = SpriteSheetSlicer.Detect(a, W, H);
            Assert.AreEqual(2, r.Frames.Count);
            var (dx, dy) = SpriteSheetSlicer.Register(r, r.Frames[0], r.Frames[1], out var overlap);
            Assert.AreEqual(-12, dx);
            Assert.AreEqual(0, dy);
            Assert.Greater(overlap, 0.9f);
        }

        [Test]
        public void EmptySheet_HasNoFrames()
        {
            var r = SpriteSheetSlicer.Detect(new byte[W * H], W, H);
            Assert.AreEqual(0, r.Frames.Count);
        }
    }
}
