using NUnit.Framework;
using TownBuilder.Domain;

namespace TownBuilder.Tests
{
    /// <summary>v0.45.34: the talking couple walk side by side and stop together.</summary>
    public sealed class WalkingPairTests
    {
        [Test]
        public void CompanionFps_HisStrideCoversHerSpeed()
        {
            // She covers 0.12 world units a second; his stride is 0.01 per frame: 12 frames a second.
            Assert.AreEqual(12.0, WalkingPair.CompanionFps(0.12, 0.01), 1e-9);
            Assert.AreEqual(0.0, WalkingPair.CompanionFps(0.12, 0.0), "unknown stride");
            Assert.AreEqual(0.0, WalkingPair.CompanionFps(0.0, 0.01), "unknown speed");
        }

        [Test]
        public void SecondsToLeaderStop_NextTimeOnHerStopFrame()
        {
            // 16-frame cycle at 12 fps, stop frame 0, on frame 10: 6 frames to go.
            Assert.AreEqual(6.0 / 12.0, WalkingPair.SecondsToLeaderStop(10, 0, 16, 12), 1e-9);
            // Half a frame past it: the next one, a whole cycle on.
            Assert.AreEqual(15.5 / 12.0, WalkingPair.SecondsToLeaderStop(0.5, 0, 16, 12), 1e-9);
            Assert.IsTrue(double.IsInfinity(WalkingPair.SecondsToLeaderStop(3, -1, 16, 12)), "no stop frame");
        }

        [Test]
        public void CompanionRate_ArrivesOnHisStopFrameWhenSheArrivesOnHers()
        {
            const int herCycle = 16, herStop = 0, hisCycle = 18, hisStop = 4;
            const double herFps = 12, hisFps = 11;
            double herPhase = 6, hisPhase = 13;
            double rate = WalkingPair.CompanionRate(herPhase, herStop, herCycle, herFps, hisPhase, hisStop, hisCycle, hisFps);
            Assert.That(rate, Is.InRange(WalkManeuver.MinRate, WalkManeuver.MaxRate));
            // Simulate: both walk until she is on her stop frame; he must then be on his (when the rate was not clamped).
            double seconds = WalkingPair.SecondsToLeaderStop(herPhase, herStop, herCycle, herFps);
            double hisEnd = hisPhase + seconds * hisFps * rate;
            Assert.IsTrue(WalkingPair.InStep(hisEnd, hisStop, hisCycle), $"he ends on walk frame {hisEnd % hisCycle:0.##}");
        }

        [Test]
        public void CompanionRate_ConvergesWithinAFewCyclesFromAnyPhase()
        {
            const int herCycle = 16, herStop = 0, hisCycle = 30, hisStop = 0;
            const double herFps = 12, hisFps = 13.5, dt = 1.0 / 60.0;
            for (int start = 0; start < hisCycle; start += 3)
            {
                double her = 1, his = start;
                bool inStep = false;
                for (int k = 0; k < 60 * 12 && !inStep; k++) // 12 seconds
                {
                    double rate = WalkingPair.CompanionRate(her, herStop, herCycle, herFps, his, hisStop, hisCycle, hisFps);
                    double herNext = her + dt * herFps;
                    his += dt * hisFps * rate;
                    // She passes her stop frame: is he on his?
                    if (System.Math.Floor(herNext / herCycle) > System.Math.Floor(her / herCycle))
                        inStep = WalkingPair.InStep(his, hisStop, hisCycle);
                    her = herNext;
                }

                Assert.IsTrue(inStep, $"from his walk frame {start} they never got in step");
            }
        }

        [Test]
        public void InStep_WithinOneFrameEitherWayRound()
        {
            Assert.IsTrue(WalkingPair.InStep(29.5, 0, 30), "half a frame before, round the end of the cycle");
            Assert.IsTrue(WalkingPair.InStep(5.9, 5, 30));
            Assert.IsFalse(WalkingPair.InStep(7.5, 5, 30));
            Assert.IsTrue(WalkingPair.InStep(12, -1, 30), "no stop frame: always");
        }
    }
}
