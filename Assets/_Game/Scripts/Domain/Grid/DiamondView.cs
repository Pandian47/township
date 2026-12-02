using System;

namespace TownBuilder.Domain
{
    /// <summary>
    /// v0.45.17: keeps the camera's view (a screen-aligned rectangle) on the map, so nothing outside the land shows.
    /// v0.45.18: works in grid space, so the map may be any grid rectangle (on screen a diamond or a longer parallelogram).
    /// World to grid is linear: u = p·(w - o), v = q·(w - o), with p = (px, py), q = (qx, qy). Over a view of half sizes (hw, hh)
    /// the grid coordinates reach du = |px|·hw + |py|·hh and dv = |qx|·hw + |qy|·hh either side of the centre's, so the view is on
    /// the map when the centre's (u, v) lies in [minU + du, maxU - du] × [minV + dv, maxV - dv].
    /// </summary>
    public readonly struct DiamondView
    {
        public readonly double Ox, Oy;   // world position of grid (0, 0)
        public readonly double Px, Py;   // world → grid u
        public readonly double Qx, Qy;   // world → grid v
        public readonly double MinU, MinV, MaxU, MaxV;

        /// <summary>
        /// The map from its grid: world position of grid (0, 0), the world steps of one cell along grid X and Y, and the grid
        /// rectangle the view must stay on (already shrunk by any inset).
        /// </summary>
        public DiamondView(double originX, double originY, double axisXx, double axisXy, double axisYx, double axisYy,
            double minU, double minV, double maxU, double maxV)
        {
            Ox = originX;
            Oy = originY;
            double det = axisXx * axisYy - axisXy * axisYx;
            if (Math.Abs(det) < 1e-12) det = 1e-12;
            // Inverse of [ax ay] (columns): u = ( ayy·dx - ayx·dy) / det, v = (-axy·dx + axx·dy) / det.
            Px = axisYy / det;
            Py = -axisYx / det;
            Qx = -axisXy / det;
            Qy = axisXx / det;
            MinU = minU;
            MinV = minV;
            MaxU = maxU;
            MaxV = maxV;
            AxisXx = axisXx;
            AxisXy = axisXy;
            AxisYx = axisYx;
            AxisYy = axisYy;
        }

        private readonly double AxisXx, AxisXy, AxisYx, AxisYy;

        public (double u, double v) ToGrid(double x, double y) =>
            (Px * (x - Ox) + Py * (y - Oy), Qx * (x - Ox) + Qy * (y - Oy));

        public (double x, double y) ToWorld(double u, double v) =>
            (Ox + AxisXx * u + AxisYx * v, Oy + AxisXy * u + AxisYy * v);

        /// <summary>The largest half-height (orthographic size) whose view fits on the map for this aspect.</summary>
        public double MaxHalfHeight(double aspect)
        {
            if (aspect <= 0) return 0;
            double perU = Math.Abs(Px) * aspect + Math.Abs(Py), perV = Math.Abs(Qx) * aspect + Math.Abs(Qy);
            double byU = perU > 0 ? (MaxU - MinU) / (2 * perU) : double.MaxValue;
            double byV = perV > 0 ? (MaxV - MinV) / (2 * perV) : double.MaxValue;
            return Math.Max(0, Math.Min(byU, byV));
        }

        /// <summary>True when the view (centre x, y; half sizes hw, hh) lies on the map (small tolerance).</summary>
        public bool Fits(double x, double y, double hw, double hh)
        {
            var (u, v) = ToGrid(x, y);
            double du = Math.Abs(Px) * hw + Math.Abs(Py) * hh, dv = Math.Abs(Qx) * hw + Math.Abs(Qy) * hh;
            const double e = 1e-4; // cells: the camera keeps its position in floats
            return u - du >= MinU - e && u + du <= MaxU + e && v - dv >= MinV - e && v + dv <= MaxV + e;
        }

        /// <summary>The view centre nearest (in grid steps) to (x, y) at which the view fits; the map's middle if it never fits.</summary>
        public (double x, double y) Clamp(double x, double y, double hw, double hh)
        {
            var (u, v) = ToGrid(x, y);
            double du = Math.Abs(Px) * hw + Math.Abs(Py) * hh, dv = Math.Abs(Qx) * hw + Math.Abs(Qy) * hh;
            double lu = MinU + du, hu = MaxU - du, lv = MinV + dv, hv = MaxV - dv;
            u = lu > hu ? (MinU + MaxU) * 0.5 : Math.Max(lu, Math.Min(hu, u));
            v = lv > hv ? (MinV + MaxV) * 0.5 : Math.Max(lv, Math.Min(hv, v));
            return ToWorld(u, v);
        }
    }
}
