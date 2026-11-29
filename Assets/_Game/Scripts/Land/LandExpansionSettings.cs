using System;
using System.Collections.Generic;
using System.Linq;
using TownBuilder.Domain;
using UnityEngine;

namespace TownBuilder
{
    /// <summary>
    /// Land expansion prices (v0.44.3), edited in GameContent → Land expansion requirements: our own table of what a plot needs at
    /// each player level (coins, minimum population, axes, shovels, saws), plus fixed prices for chosen plots. A plot's price is
    /// taken from the table when it is first offered and then kept (levelling up doesn't make it dearer).
    /// </summary>
    [Serializable]
    public sealed class LandExpansionSettings
    {
        [Serializable]
        public sealed class Row
        {
            [Min(1)] public int level = 1;
            [Min(0)] public int coins;
            [Tooltip("Minimum town population (checked, never spent).")]
            [Min(0)] public int population;
            [Min(0)] public int axes;
            [Min(0)] public int shovels;
            [Min(0)] public int saws;

            public ExpansionRequirement ToRequirement() => new ExpansionRequirement(coins, population, axes, shovels, saws);
        }

        [Serializable]
        public sealed class PlotOverride
        {
            [Tooltip("Plot coordinates (not cells).")]
            public Vector2Int plot;
            public Row price = new Row();
        }

        [Tooltip("Land can be bought from this level.")]
        [Min(1)] public int unlockLevel = 3;

        [Tooltip("What a plot needs at each level; levels in between are interpolated and rounded.")]
        public List<Row> rows = Defaults();

        [Tooltip("Fixed prices for chosen plots (instead of the table).")]
        public List<PlotOverride> plotOverrides = new List<PlotOverride>();

        public ExpansionTable ToTable() => new ExpansionTable((rows ?? new List<Row>()).Select(r => new ExpansionRow(r.level, r.ToRequirement())), unlockLevel);

        public bool TryGetOverride(PlotCoord plot, out ExpansionRequirement requirement)
        {
            foreach (var o in plotOverrides ?? new List<PlotOverride>())
                if (o != null && o.price != null && o.plot.x == plot.X && o.plot.y == plot.Y)
                {
                    requirement = o.price.ToRequirement();
                    return true;
                }

            requirement = default;
            return false;
        }

        /// <summary>Our own example balance: cheap and coins-only at first, tools and population later.</summary>
        public static List<Row> Defaults() => new List<Row>
        {
            R(3, 40, 30, 0, 0, 0),
            R(5, 80, 40, 0, 0, 0),
            R(8, 200, 70, 1, 0, 0),
            R(12, 500, 110, 1, 1, 0),
            R(16, 900, 160, 1, 1, 1),
            R(20, 1400, 220, 2, 1, 1),
            R(25, 2200, 300, 2, 2, 1),
            R(30, 3200, 400, 2, 2, 2),
            R(40, 5200, 600, 3, 3, 2),
            R(50, 7600, 850, 4, 4, 3),
            R(60, 10500, 1100, 5, 5, 3),
            R(75, 15000, 1500, 6, 6, 4),
            R(90, 21000, 1900, 7, 7, 5),
            R(100, 26000, 2200, 8, 8, 6),
        };

        private static Row R(int level, int coins, int population, int axes, int shovels, int saws) =>
            new Row { level = level, coins = coins, population = population, axes = axes, shovels = shovels, saws = saws };
    }
}
