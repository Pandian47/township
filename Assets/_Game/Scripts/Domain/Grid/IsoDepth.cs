using System;
using System.Collections.Generic;

namespace TownBuilder.Domain
{
    /// <summary>A building as the depth rules see it: its footprint and how high its picture reaches (in x + y units).</summary>
    public readonly struct DepthShape
    {
        public readonly GridRect Footprint;
        /// <summary>The top of the picture as "x + y" (screen height in grid units: the footprint's front corner is MinX + MinY).</summary>
        public readonly double ArtTop;

        public DepthShape(GridRect footprint, double artTop)
        {
            Footprint = footprint;
            ArtTop = artTop;
        }

        /// <summary>A shape whose picture rises <paramref name="artHeight"/> (x + y units) above its footprint's front corner.</summary>
        public static DepthShape WithHeight(GridRect footprint, double artHeight) =>
            new DepthShape(footprint, footprint.MinX + footprint.MinY + artHeight);
    }

    /// <summary>
    /// v0.45.6: who is in front in the isometric view. The Objects layer sorts everything by the screen height of its pivot,
    /// and a building's pivot is its front (bottom) corner. Someone walking just beside a big building can be higher on screen
    /// than that corner while really standing in front of it, so the building was drawn over them. Grid positions tell the
    /// truth: a point is in front of a footprint when it is nearer the viewer along X or along Y.
    /// Positions are continuous grid coordinates (cell (3, 4) spans 3..4 by 4..5).
    /// </summary>
    public static class IsoDepth
    {
        /// <summary>True when the point stands in front of the footprint (nearer the viewer along X or Y, or beside it).</summary>
        public static bool InFront(double x, double y, GridRect footprint) =>
            x <= footprint.MinX || y <= footprint.MinY || !(x >= footprint.MaxX || y >= footprint.MaxY);

        /// <summary>v0.45.15: true when the point is inside the footprint (a walker in the mountain's tunnel), with a small margin.</summary>
        public static bool Inside(double x, double y, GridRect footprint, double margin = 0.05) =>
            x > footprint.MinX + margin && x < footprint.MaxX - margin && y > footprint.MinY + margin && y < footprint.MaxY - margin;

        /// <summary>True when the point stands behind the footprint (farther along X or Y, and not nearer along the other).</summary>
        public static bool Behind(double x, double y, GridRect footprint) => !InFront(x, y, footprint);

        /// <summary>
        /// Whether a walker with feet at the point and the building's picture can cover each other on screen. Screen across is
        /// x - y, screen up is x + y. <paramref name="reach"/>: how far (in x - y) the pictures reach past the footprint sideways.
        /// The walker's feet must be above the building's front corner (lower, the plain sort already draws them in front) and
        /// below the top of its picture.
        /// </summary>
        public static bool MayOverlap(double x, double y, DepthShape shape, double reach = 1.0)
        {
            var f = shape.Footprint;
            double across = x - y, up = x + y;
            double left = f.MinX - f.MaxY - reach, right = f.MaxX - f.MinY + reach;
            return across > left && across < right && up > f.MinX + f.MinY && up < shape.ArtTop;
        }

        /// <summary>
        /// The height ("x + y") a walker at the point should be sorted at: their own, lowered just below the front corner of every
        /// building they stand in front of and whose picture they overlap, so those are drawn behind them. Buildings they stand
        /// behind keep a lower front corner and stay in front. This handles a walker between two buildings (behind one across the
        /// road, in front of a field), which a single on-top switch cannot.
        /// </summary>
        public static double SortUp(double x, double y, IEnumerable<DepthShape> shapes)
        {
            double up = x + y;
            foreach (var s in shapes)
            {
                // v0.45.16: inside a footprint (under the mountain's bridge, in its tunnel) is not "in front": the normal sort
                // puts them behind the picture, seen through its open parts and hidden by the rest.
                if (!MayOverlap(x, y, s) || Behind(x, y, s.Footprint) || Inside(x, y, s.Footprint)) continue;
                up = Math.Min(up, s.Footprint.MinX + s.Footprint.MinY - 0.05);
            }

            return up;
        }

        /// <summary>
        /// Sorting order for a walker or vehicle among buildings: 1 (drawn over the buildings) when it is next to at least one
        /// building and in front of every building whose picture it overlaps; otherwise 0 (the normal sort by screen height,
        /// which is right when it is behind one, and in the open).
        /// </summary>
        public static int OrderAmong(double x, double y, IEnumerable<DepthShape> shapes)
        {
            bool near = false;
            foreach (var s in shapes)
            {
                if (!MayOverlap(x, y, s)) continue;
                if (Behind(x, y, s.Footprint)) return 0;
                near = true;
            }

            return near ? 1 : 0;
        }
    }
}
