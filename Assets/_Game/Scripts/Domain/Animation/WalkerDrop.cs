using System;
using System.Collections.Generic;

namespace TownBuilder.Domain
{
    /// <summary>
    /// v0.45.61 (developer mode): where a walker picked up with the mouse or a finger lands when let go. Walkers only walk the
    /// road graph, so a drop snaps to the road cell nearest the drop point, facing along the street the point leans towards,
    /// on the pavement side of the street the point is on. Grid points are continuous: cell (3, 4) spans 3..4 by 4..5.
    /// Engine-free, tested in EditMode.
    /// </summary>
    public static class WalkerDrop
    {
        /// <summary>Where a dropped walker stands: walking from <see cref="From"/> to <see cref="To"/>, <see cref="T"/> of the way.</summary>
        public readonly struct Spot
        {
            public readonly GridCoord From;
            public readonly GridCoord To;
            public readonly double T;
            /// <summary>+1 / -1: the right-hand or left-hand pavement of the direction of travel (as StreetLife's Side).</summary>
            public readonly int Side;

            public Spot(GridCoord from, GridCoord to, double t, int side)
            {
                From = from;
                To = to;
                T = t;
                Side = side;
            }
        }

        /// <summary>Furthest along the street (0..1 of a cell) a drop is placed; beyond it the walker starts on the next cell.</summary>
        public const double MaxT = 0.95;

        /// <summary>
        /// The road cell whose centre is nearest the grid point (<paramref name="gx"/>, <paramref name="gy"/>). Ties keep the
        /// first one listed. False when there are no road cells.
        /// </summary>
        public static bool TryNearestRoad(IEnumerable<GridCoord> roads, double gx, double gy, out GridCoord nearest)
        {
            nearest = default;
            if (roads == null) return false;
            double best = double.MaxValue;
            bool found = false;
            foreach (var c in roads)
            {
                double dx = c.X + 0.5 - gx, dy = c.Y + 0.5 - gy;
                double d = dx * dx + dy * dy;
                if (d >= best) continue;
                best = d;
                nearest = c;
                found = true;
            }

            return found;
        }

        /// <summary>
        /// The walker's place on <paramref name="cell"/> for a drop at (<paramref name="gx"/>, <paramref name="gy"/>):
        /// heading for the neighbouring road cell the point leans towards most (the first listed when it sits on the centre),
        /// as far along as the point is (0..<see cref="MaxT"/>), on the pavement on the point's side of the street (+1 when on the
        /// line). With no neighbouring road (a lone cell) they stand on its centre.
        /// </summary>
        public static Spot Place(GridCoord cell, IReadOnlyList<GridCoord> roadNeighbours, double gx, double gy)
        {
            double rx = gx - (cell.X + 0.5), ry = gy - (cell.Y + 0.5);
            if (roadNeighbours == null || roadNeighbours.Count == 0) return new Spot(cell, cell, 0.0, 1);

            GridCoord to = roadNeighbours[0];
            double bestAlong = double.MinValue;
            foreach (var n in roadNeighbours)
            {
                double along = rx * (n.X - cell.X) + ry * (n.Y - cell.Y);
                if (along <= bestAlong) continue;
                bestAlong = along;
                to = n;
            }

            int dx = to.X - cell.X, dy = to.Y - cell.Y;
            double t = Math.Max(0.0, Math.Min(MaxT, rx * dx + ry * dy));
            // Right-hand side of the direction of travel in grid space (StreetLife.Place: AxisY * -dx along X, AxisX * dy along Y).
            double rightX = dx != 0 ? 0 : dy, rightY = dx != 0 ? -dx : 0;
            int side = rx * rightX + ry * rightY < 0 ? -1 : 1;
            return new Spot(cell, to, t, side);
        }
    }
}
