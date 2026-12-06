using System;

namespace TownBuilder.Domain
{
    /// <summary>What a walker does at the next road cell (v0.45.32).</summary>
    public enum WalkTurn
    {
        /// <summary>Carries straight on (or no route known): no special clip.</summary>
        Straight,
        /// <summary>Turns 90 degrees to their left (seen from above: anticlockwise in grid space).</summary>
        Left,
        /// <summary>Turns 90 degrees to their right.</summary>
        Right,
        /// <summary>A dead end: stops, turns round and walks back.</summary>
        Back,
    }

    /// <summary>
    /// v0.45.32: the rules behind a rendered walker's root-motion turns (Turn 90 Left/Right at junctions and bends, Walk Stop
    /// then Start Turn 180 at dead ends). Everything here is in grid cells (cell (x, y) spans x..x+1 by y..y+1) and walk frames,
    /// so it is engine-free and tested in EditMode; StreetLife only converts to and from world units.
    ///
    /// No foot sliding: a clip's root motion is fixed (it is what the render measured), so instead of bending the clip to the
    /// road, the walker starts it at the one point from which it ends on the new street's pavement line
    /// (<see cref="StartT"/>), on the walk frame the clip's first frame continues. The walk frame on arrival is lined up by
    /// playing the walk very slightly faster or slower over the approach (<see cref="PhaseRate"/>, a few percent).
    /// </summary>
    public static class WalkManeuver
    {
        /// <summary>How far the walk's playback may be sped up or slowed down to arrive on the right frame.</summary>
        public const double MinRate = 0.8, MaxRate = 1.25;

        /// <summary>A walker arriving further than this (walk frames) from the clip's entry frame skips a 90-degree clip.</summary>
        public const double MaxEntryError = 1.0;

        /// <summary>The move from <paramref name="from"/> to <paramref name="to"/> followed by <paramref name="to"/> to <paramref name="next"/>.</summary>
        public static WalkTurn Classify(GridCoord from, GridCoord to, GridCoord next)
        {
            int ax = to.X - from.X, ay = to.Y - from.Y, bx = next.X - to.X, by = next.Y - to.Y;
            if (ax == 0 && ay == 0) return WalkTurn.Straight;
            if (bx == -ax && by == -ay) return WalkTurn.Back;
            int cross = ax * by - ay * bx;
            return cross > 0 ? WalkTurn.Left : cross < 0 ? WalkTurn.Right : WalkTurn.Straight;
        }

        /// <summary>
        /// Where along the segment into the turning cell (0 = the previous cell's centre, 1 = the turning cell's centre) the
        /// clip must start. <paramref name="sideOffset"/>: the walker's pavement offset to the right of travel, in cells
        /// (negative = the left-hand pavement); <paramref name="forward"/>: the clip's whole move along the incoming direction,
        /// in cells. For a 90-degree turn the clip then ends exactly on the outgoing street's pavement line (the two pavement
        /// lines cross at the turning cell's corner point); for a dead end (<paramref name="forward"/> = the stop's move) the
        /// stop ends on the dead-end cell's centre line.
        /// </summary>
        public static double StartT(WalkTurn turn, int dirX, int dirY, double sideOffset, double forward)
        {
            if (turn == WalkTurn.Straight) return double.PositiveInfinity;
            if (turn == WalkTurn.Back) return 1.0 - forward;
            // The outgoing direction, and its right-hand side (the outgoing pavement is offset along it).
            int ox = turn == WalkTurn.Left ? -dirY : dirY, oy = turn == WalkTurn.Left ? dirX : -dirX;
            Right(ox, oy, out int rx, out int ry);
            double cornerAlong = (rx * dirX + ry * dirY) * sideOffset; // the corner point, along the incoming direction
            return 1.0 + cornerAlong - forward;
        }

        /// <summary>
        /// v0.45.33: where (T along the segment into a junction cell) a walker waits before crossing a road: at the edge of
        /// the pavement, just before the junction cell's rounded pavement corner (the cell's edge is at 0.5).
        /// </summary>
        public const double CrossingWaitT = 0.52;

        /// <summary>
        /// v0.45.33: whether going through the next cell the walker has to cross a road. On the pavement on side
        /// <paramref name="sideOffset"/> (positive = right of travel) they cross the street that joins on that side
        /// (<paramref name="sideArm"/>) when going straight on or turning away from that side, and the street straight ahead
        /// (<paramref name="aheadArm"/>) when turning away from that side (round the outer corner). Turning towards their side
        /// (the inner corner) and turning back at a dead end cross nothing.
        /// </summary>
        public static bool CrossesRoad(WalkTurn turn, double sideOffset, bool sideArm, bool aheadArm)
        {
            if (turn == WalkTurn.Back) return false;
            if (turn == WalkTurn.Straight) return sideArm;
            bool awayFromSide = turn == WalkTurn.Left ? sideOffset > 0 : sideOffset < 0;
            return awayFromSide && (sideArm || aheadArm);
        }

        /// <summary>The right-hand side of a grid direction (the side StreetLife's positive pavement offset is on).</summary>
        public static void Right(int dirX, int dirY, out int rightX, out int rightY)
        {
            rightX = dirY;
            rightY = -dirX;
        }

        /// <summary>
        /// The walk playback rate (1 = as rendered) that brings the walk to frame <paramref name="entryFrame"/> exactly when the
        /// walker has walked <paramref name="framesToGo"/> walk frames' worth of ground (as measured at rate 1). Picks the
        /// nearest whole number of cycles, clamped to <see cref="MinRate"/>..<see cref="MaxRate"/>; 1 when there is less than a quarter
        /// frame to go or no entry frame.
        /// </summary>
        public static double PhaseRate(double phase, int entryFrame, int cycleFrames, double framesToGo)
        {
            if (cycleFrames <= 0 || entryFrame < 0 || framesToGo < 0.25 || double.IsInfinity(framesToGo)) return 1.0;
            double need = Mod(entryFrame - phase, cycleFrames);
            double k = Math.Max(0.0, Math.Round((framesToGo - need) / cycleFrames));
            double target = need + k * cycleFrames;
            return Math.Max(MinRate, Math.Min(MaxRate, target / framesToGo));
        }

        /// <summary>How far (walk frames, either way round the cycle) the walk at <paramref name="phase"/> is from <paramref name="entryFrame"/>.</summary>
        public static double PhaseError(double phase, int entryFrame, int cycleFrames)
        {
            if (cycleFrames <= 0 || entryFrame < 0) return 0.0;
            double d = Mod(phase - entryFrame, cycleFrames);
            return Math.Min(d, cycleFrames - d);
        }

        private static double Mod(double a, double m) => ((a % m) + m) % m;
    }
}
