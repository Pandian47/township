using NUnit.Framework;
using TownBuilder.Domain;

namespace TownBuilder.Tests
{
    /// <summary>v0.43.0: frame timing of sprite sheet animations (sit → stand up → run, looping).</summary>
    public sealed class FrameSequenceTests
    {
        private static FrameSequence Dog() => new FrameSequence(new[]
        {
            new FrameClip("sit", 0, 20, false),
            new FrameClip("stand_up", 20, 4, false),
            new FrameClip("run_start", 24, 14, false),
            new FrameClip("run", 38, 23, true),
        });

        [Test]
        public void ClipsPlayInOrder_ThenTheLastOneLoopsForEver()
        {
            var s = Dog();
            Assert.AreEqual(0, s.At(0).Frame);
            Assert.AreEqual(19, s.At(19).Frame);
            Assert.AreEqual("sit", s.Clips[s.At(19).ClipIndex].Name);
            Assert.AreEqual(20, s.At(20).Frame);
            Assert.AreEqual("stand_up", s.Clips[s.At(20).ClipIndex].Name);
            Assert.AreEqual(24, s.At(24).Frame);
            Assert.AreEqual(38, s.At(38).Frame);
            Assert.AreEqual("run", s.Clips[s.At(38).ClipIndex].Name);
            Assert.AreEqual(60, s.At(60).Frame);
            Assert.AreEqual(38, s.At(61).Frame, "after the loop's last frame comes its first");
            Assert.AreEqual(38 + 5, s.At(61 + 23 * 1000 + 5).Frame, "still looping much later");
            Assert.IsFalse(s.At(100000).Finished);
            Assert.AreEqual(38, s.IntroFrames);
            Assert.IsTrue(s.Loops);
        }

        [Test]
        public void EveryStep_ShowsTheNextFrame_NoSkipsNoRepeats()
        {
            var s = Dog();
            int previous = s.At(0).Frame;
            for (long n = 1; n < 200; n++)
            {
                int f = s.At(n).Frame;
                bool wrapped = previous == 60 && f == 38;
                Assert.IsTrue(f == previous + 1 || wrapped, $"frame {n}: {previous} → {f}");
                previous = f;
            }
        }

        [Test]
        public void TimeToFrame_At24Fps_IsExactOnFrameBoundaries()
        {
            Assert.AreEqual(0, FrameSequence.FrameNumberAt(0, 24));
            Assert.AreEqual(0, FrameSequence.FrameNumberAt(0.5 / 24, 24));
            Assert.AreEqual(1, FrameSequence.FrameNumberAt(1.0 / 24, 24));
            Assert.AreEqual(24, FrameSequence.FrameNumberAt(1.0, 24));
            Assert.AreEqual(240, FrameSequence.FrameNumberAt(10.0, 24));
            Assert.AreEqual(12, FrameSequence.FrameNumberAt(1.0, 12), "the frame rate is configurable");
            Assert.AreEqual(0, FrameSequence.FrameNumberAt(-1, 24));
        }

        [Test]
        public void WithoutALoop_TheLastFrameIsHeld()
        {
            var s = new FrameSequence(new[] { new FrameClip("a", 0, 3, false), new FrameClip("b", 3, 2, false) });
            Assert.AreEqual(4, s.At(4).Frame);
            Assert.IsTrue(s.At(4).Finished);
            Assert.AreEqual(4, s.At(50).Frame);
        }

        [Test]
        public void BadClips_AreRejected()
        {
            Assert.Throws<System.ArgumentOutOfRangeException>(() => new FrameClip("x", 0, 0, false));
            Assert.Throws<System.ArgumentException>(() => new FrameSequence(new FrameClip[0]));
        }
    }
}
