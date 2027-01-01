using System;

namespace TownBuilder.Domain
{
    /// <summary>
    /// v0.45.63: how road vehicles give way. A vehicle slows down and stops behind another vehicle in its way (the one in
    /// front in the same lane, or one crossing its path at a junction) so they never overlap or overtake, and it stops for a
    /// pedestrian crossing the roadway ahead until they are across. Vehicles going the opposite way pass each other.
    /// <para>All in continuous grid units (cells). Lateral distances are measured to the right of the direction of travel.
    /// Engine-free, tested in EditMode.</para>
    /// </summary>
    public static class TrafficRule
    {
        /// <summary>Bumper-to-bumper space a vehicle keeps to the one ahead when stopped, in cells.</summary>
        public const double CarGap = 0.12;

        /// <summary>Space a vehicle keeps in front of a crossing pedestrian when stopped, in cells.</summary>
        public const double PedestrianGap = 0.18;

        /// <summary>
        /// A pedestrian blocks the roadway while closer than this to the road's middle line, in cells: just inside the
        /// asphalt's edge (0.31 cells), so people on the walkway, even the inner one of a pair, never hold up traffic.
        /// </summary>
        public const double RoadwayHalf = 0.29;

        /// <summary>How hard vehicles brake and pull away, in cells per second squared.</summary>
        public const double Braking = 2.5, Acceleration = 1.2;

        /// <summary>A vehicle's place on the road: centre, unit direction of travel, half its length and half its width.</summary>
        public readonly struct Body
        {
            public readonly double X, Y, DirX, DirY, HalfLength, HalfWidth;

            public Body(double x, double y, double dirX, double dirY, double halfLength, double halfWidth)
            {
                double n = Math.Sqrt(dirX * dirX + dirY * dirY);
                X = x;
                Y = y;
                DirX = n > 1e-9 ? dirX / n : 1.0;
                DirY = n > 1e-9 ? dirY / n : 0.0;
                HalfLength = halfLength;
                HalfWidth = halfWidth;
            }

            /// <summary>How far ahead of this body (along its direction) and how far to its right a point is.</summary>
            public void Local(double px, double py, out double ahead, out double right)
            {
                double dx = px - X, dy = py - Y;
                ahead = dx * DirX + dy * DirY;
                right = dx * DirY - dy * DirX;
            }
        }

        /// <summary>
        /// How far <paramref name="car"/> can still drive before it must be stopped behind <paramref name="other"/>, in cells
        /// (0 = stop now). Infinity when <paramref name="other"/> is not in its way: behind it, beside it, or coming the
        /// other way.
        /// </summary>
        public static double FreeDistanceToCar(in Body car, in Body other)
        {
            double dot = car.DirX * other.DirX + car.DirY * other.DirY;
            if (dot < -0.5) return double.PositiveInfinity; // oncoming: it keeps to its own lane
            car.Local(other.X, other.Y, out double ahead, out double right);
            if (ahead <= 1e-6) return double.PositiveInfinity; // behind (or level): not in the way

            // The other body's half-size along this car's direction and across it (it may be turned at a junction).
            double cross = Math.Abs(car.DirX * other.DirY - car.DirY * other.DirX);
            double otherAlong = other.HalfLength * Math.Abs(dot) + other.HalfWidth * cross;
            double otherAcross = other.HalfLength * cross + other.HalfWidth * Math.Abs(dot);
            // Same direction: in its lane when nearly on its line. Crossing: when the bodies would touch.
            double reach = dot > 0.5 ? car.HalfWidth : car.HalfWidth + otherAcross;
            if (Math.Abs(right) >= reach) return double.PositiveInfinity;

            return Math.Max(0.0, ahead - otherAlong - car.HalfLength - CarGap);
        }

        /// <summary>
        /// How far <paramref name="car"/> can still drive before it must be stopped for a pedestrian at (px, py), in cells.
        /// Infinity unless the pedestrian is ahead and on the roadway (closer than <see cref="RoadwayHalf"/> to the road's
        /// middle line). <paramref name="laneOffset"/> is how far right of the middle line the car drives.
        /// </summary>
        public static double FreeDistanceToPedestrian(in Body car, double px, double py, double laneOffset)
        {
            car.Local(px, py, out double ahead, out double right);
            if (ahead <= 0.0) return double.PositiveInfinity;
            double fromMiddle = right + laneOffset;
            if (Math.Abs(fromMiddle) >= RoadwayHalf) return double.PositiveInfinity; // on the pavement
            return Math.Max(0.0, ahead - car.HalfLength - PedestrianGap);
        }

        /// <summary>
        /// The speed a vehicle may drive at with <paramref name="freeDistance"/> cells left before it must stand: the speed
        /// from which it can still brake to a stop in that space, capped at <paramref name="cruise"/>.
        /// </summary>
        public static double AllowedSpeed(double cruise, double freeDistance)
        {
            if (double.IsPositiveInfinity(freeDistance)) return cruise;
            if (freeDistance <= 0.0) return 0.0;
            return Math.Min(cruise, Math.Sqrt(2.0 * Braking * freeDistance));
        }

        /// <summary>The next speed: brakes at once when it must, pulls away gently (<see cref="Acceleration"/>).</summary>
        public static double NextSpeed(double speed, double allowed, double dt)
        {
            if (allowed <= speed) return Math.Max(0.0, allowed);
            return Math.Min(allowed, speed + Acceleration * dt);
        }
    }
}
