using NUnit.Framework;
using TownBuilder.Domain;

namespace TownBuilder.Tests
{
    /// <summary>v0.45.63: vehicles queue instead of overlapping, and stop for pedestrians crossing the road.</summary>
    public sealed class TrafficRuleTests
    {
        private const double Lane = 0.2;

        private static TrafficRule.Body Car(double x, double y, double dx, double dy) => new TrafficRule.Body(x, y, dx, dy, 0.3, 0.25);

        [Test]
        public void SameLane_CarAhead_LimitsTheCarBehind()
        {
            var behind = Car(0, 0, 1, 0);
            var ahead = Car(1, 0, 1, 0);
            double free = TrafficRule.FreeDistanceToCar(behind, ahead);
            Assert.AreEqual(1 - 0.3 - 0.3 - TrafficRule.CarGap, free, 1e-9, "stops its gap behind the car ahead");
            Assert.IsTrue(double.IsPositiveInfinity(TrafficRule.FreeDistanceToCar(ahead, behind)), "the one in front is not held back");
        }

        [Test]
        public void SameLane_TooClose_MustStopNow()
        {
            Assert.AreEqual(0.0, TrafficRule.FreeDistanceToCar(Car(0, 0, 1, 0), Car(0.5, 0, 1, 0)));
            Assert.AreEqual(0.0, TrafficRule.AllowedSpeed(0.9, 0.0));
        }

        [Test]
        public void Oncoming_And_SideBySide_DoNotBlock()
        {
            Assert.IsTrue(double.IsPositiveInfinity(TrafficRule.FreeDistanceToCar(Car(0, 0, 1, 0), Car(1, 0.4, -1, 0))), "oncoming lane");
            Assert.IsTrue(double.IsPositiveInfinity(TrafficRule.FreeDistanceToCar(Car(0, 0, 1, 0), Car(1, 3, 1, 0))), "another street");
        }

        [Test]
        public void CrossingCar_InThePath_Blocks()
        {
            var car = Car(0, 0, 1, 0);
            var crossing = Car(1, 0.2, 0, 1);
            Assert.IsFalse(double.IsPositiveInfinity(TrafficRule.FreeDistanceToCar(car, crossing)));
            Assert.IsTrue(double.IsPositiveInfinity(TrafficRule.FreeDistanceToCar(car, Car(1, 2, 0, 1))), "far to the side: clear");
        }

        [Test]
        public void Pedestrian_OnTheRoadway_StopsTheCar_OnThePavement_DoesNot()
        {
            var car = Car(0, 0, 1, 0); // driving Lane cells right of the road's middle
            // Road middle is Lane cells to the car's left (right = -Lane).
            Assert.IsFalse(double.IsPositiveInfinity(TrafficRule.FreeDistanceToPedestrian(car, 1, Lane, Lane)), "crossing in the middle of the road");
            Assert.IsTrue(double.IsPositiveInfinity(TrafficRule.FreeDistanceToPedestrian(car, 1, -0.2, Lane)), "on the right-hand pavement (0.4 from the middle)");
            Assert.IsTrue(double.IsPositiveInfinity(TrafficRule.FreeDistanceToPedestrian(car, 1, 0.6, Lane)), "on the left-hand pavement");
            Assert.IsTrue(double.IsPositiveInfinity(TrafficRule.FreeDistanceToPedestrian(car, -1, Lane, Lane)), "behind the car");
            Assert.AreEqual(1 - 0.3 - TrafficRule.PedestrianGap, TrafficRule.FreeDistanceToPedestrian(car, 1, 0, Lane), 1e-9);
        }

        [Test]
        public void Speed_BrakesAtOnce_PullsAwayGently()
        {
            Assert.AreEqual(0.9, TrafficRule.AllowedSpeed(0.9, double.PositiveInfinity));
            Assert.Less(TrafficRule.AllowedSpeed(0.9, 0.05), 0.9);
            Assert.AreEqual(0.2, TrafficRule.NextSpeed(0.9, 0.2, 0.02), 1e-9, "brakes down to the allowed speed");
            Assert.AreEqual(TrafficRule.Acceleration * 0.1, TrafficRule.NextSpeed(0.0, 0.9, 0.1), 1e-9, "accelerates gradually");
        }

        /// <summary>A queue simulated on one lane: the car behind never gets closer than the gap, even when the front one stops.</summary>
        [Test]
        public void Queue_FrontCarStops_CarBehindWaitsWithoutOverlap()
        {
            double front = 2.0, back = 0.0, vFront = 0.9, vBack = 0.9, dt = 0.02;
            for (int step = 0; step < 600; step++)
            {
                double frontAllowed = step > 100 && step < 300 ? 0.0 : 0.9; // the front car stands 4 s (a pedestrian)
                vFront = TrafficRule.NextSpeed(vFront, frontAllowed, dt);
                double free = TrafficRule.FreeDistanceToCar(Car(back, 0, 1, 0), Car(front, 0, 1, 0));
                vBack = TrafficRule.NextSpeed(vBack, TrafficRule.AllowedSpeed(0.9, free), dt);
                front += vFront * dt;
                back += vBack * dt;
                Assert.GreaterOrEqual(front - back, 0.6 + TrafficRule.CarGap * 0.5, $"overlap at step {step}");
            }

            Assert.Greater(back, 2.0, "the car behind moved on again");
        }
    }
}
