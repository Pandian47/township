using System;
using System.Collections.Generic;

namespace TownBuilder.Domain
{
    /// <summary>
    /// v0.45.21: where the cliff wall stands round the land. The land is the grid rectangle [0, width) × [0, height); the wall
    /// runs on the ring of cells just outside it, so on screen it draws the land's angled "box" edge. Cells listed as gaps
    /// (where the railway and roads leave the map) stay open, with one cell either side kept clear too.
    /// v0.45.23: the surroundings go further out (a thick cliff band, then wild land), and the gaps run all the way out.
    /// </summary>
    public static class LandEdge
    {
        /// <summary>Every ring cell outside the land, corners included, minus the gaps (and their neighbours along the ring).</summary>
        public static List<GridCoord> WallCells(int width, int height, IEnumerable<GridCoord> exits)
        {
            var cells = new List<GridCoord>();
            foreach (var (c, d) in Outside(width, height, 1, exits)) cells.Add(c);
            return cells;
        }

        /// <summary>How many cells outside the land a cell is (1 = the ring next to it); 0 inside.</summary>
        public static int Distance(GridCoord c, int width, int height)
        {
            int dx = c.X < 0 ? -c.X : c.X >= width ? c.X - width + 1 : 0;
            int dy = c.Y < 0 ? -c.Y : c.Y >= height ? c.Y - height + 1 : 0;
            return Math.Max(dx, dy);
        }

        /// <summary>
        /// Every cell up to <paramref name="margin"/> cells outside the land, with its distance, minus the corridors where roads
        /// and the railway leave the map (three cells wide, running straight out from each exit).
        /// </summary>
        public static IEnumerable<(GridCoord cell, int distance)> Outside(int width, int height, int margin, IEnumerable<GridCoord> exits)
        {
            var open = Corridors(width, height, margin, exits);
            for (int x = -margin; x < width + margin; x++)
            for (int y = -margin; y < height + margin; y++)
            {
                var c = new GridCoord(x, y);
                int d = Distance(c, width, height);
                if (d == 0 || d > margin || open.Contains(c)) continue;
                yield return (c, d);
            }
        }

        /// <summary>The cells kept clear for roads and tracks leaving the map: from each exit straight outwards, a cell either side.</summary>
        public static HashSet<GridCoord> Corridors(int width, int height, int margin, IEnumerable<GridCoord> exits)
        {
            var open = new HashSet<GridCoord>();
            if (exits == null) return open;
            foreach (var e in exits)
            {
                int ox = e.X < 0 ? -1 : e.X >= width ? 1 : 0;
                int oy = ox != 0 ? 0 : e.Y < 0 ? -1 : 1;
                for (int k = 0; k < margin + 1; k++)
                for (int s = -1; s <= 1; s++)
                    open.Add(new GridCoord(e.X + ox * k + (ox == 0 ? s : 0), e.Y + oy * k + (ox != 0 ? s : 0)));
            }

            return open;
        }

        /// <summary>The ring cell just outside the land next to an edge cell of the land (where a road or track leaves the map).</summary>
        public static GridCoord ExitBeyond(GridCoord edgeCell, int width, int height)
        {
            if (edgeCell.X <= 0) return new GridCoord(-1, edgeCell.Y);
            if (edgeCell.Y <= 0) return new GridCoord(edgeCell.X, -1);
            if (edgeCell.X >= width - 1) return new GridCoord(width, edgeCell.Y);
            return new GridCoord(edgeCell.X, height);
        }
    }
}
