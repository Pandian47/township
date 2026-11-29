using System;
using System.Collections.Generic;

namespace TownBuilder.Domain
{
    /// <summary>
    /// What buying one plot needs (v0.44.3): coins and expansion tools (spent) and a minimum town population (checked, never spent).
    /// </summary>
    public readonly struct ExpansionRequirement : IEquatable<ExpansionRequirement>
    {
        public ExpansionRequirement(long coins, int population, int axes, int shovels, int saws)
        {
            Coins = Math.Max(0, coins);
            Population = Math.Max(0, population);
            Axes = Math.Max(0, axes);
            Shovels = Math.Max(0, shovels);
            Saws = Math.Max(0, saws);
        }

        public long Coins { get; }
        public int Population { get; }
        public int Axes { get; }
        public int Shovels { get; }
        public int Saws { get; }

        /// <summary>The tools in a fixed order: (id, amount) for axe, shovel, saw.</summary>
        public IEnumerable<(string id, int amount)> Tools()
        {
            yield return (ExpansionTable.AxeId, Axes);
            yield return (ExpansionTable.ShovelId, Shovels);
            yield return (ExpansionTable.SawId, Saws);
        }

        public bool Equals(ExpansionRequirement o) =>
            Coins == o.Coins && Population == o.Population && Axes == o.Axes && Shovels == o.Shovels && Saws == o.Saws;

        public override bool Equals(object obj) => obj is ExpansionRequirement o && Equals(o);
        public override int GetHashCode() => (int)(Coins * 397) ^ (Population * 31) ^ (Axes * 7) ^ (Shovels * 13) ^ (Saws * 17);
        public override string ToString() => $"{Coins} coins, pop {Population}, axe {Axes}, shovel {Shovels}, saw {Saws}";
    }

    /// <summary>One row of the expansion table: the requirement at a player level.</summary>
    public readonly struct ExpansionRow
    {
        public ExpansionRow(int level, ExpansionRequirement requirement)
        {
            Level = level;
            Requirement = requirement;
        }

        public int Level { get; }
        public ExpansionRequirement Requirement { get; }
    }

    /// <summary>
    /// Land expansion prices by player level (v0.44.3): the rows of the table, interpolated in between (rounded to whole
    /// numbers), the first row below it and the last row above it. Land can be bought from <see cref="UnlockLevel"/>.
    /// Our own balancing values live in GameContent (they are not taken from any other game).
    /// </summary>
    public sealed class ExpansionTable
    {
        public const string AxeId = "axe", ShovelId = "shovel", SawId = "saw";

        private readonly ExpansionRow[] _rows;

        public ExpansionTable(IEnumerable<ExpansionRow> rows, int unlockLevel)
        {
            var list = new List<ExpansionRow>(rows ?? Array.Empty<ExpansionRow>());
            list.Sort((a, b) => a.Level.CompareTo(b.Level));
            _rows = list.ToArray();
            UnlockLevel = Math.Max(1, unlockLevel);
        }

        public int UnlockLevel { get; }
        public IReadOnlyList<ExpansionRow> Rows => _rows;

        public ExpansionRequirement For(int level)
        {
            if (_rows.Length == 0) return default;
            if (level <= _rows[0].Level) return _rows[0].Requirement;
            for (int i = 1; i < _rows.Length; i++)
            {
                if (level > _rows[i].Level) continue;
                var a = _rows[i - 1];
                var b = _rows[i];
                double t = b.Level == a.Level ? 1 : (level - a.Level) / (double)(b.Level - a.Level);
                long L(long x, long y) => (long)Math.Round(x + (y - x) * t, MidpointRounding.AwayFromZero);
                int I(int x, int y) => (int)Math.Round(x + (y - x) * t, MidpointRounding.AwayFromZero);
                return new ExpansionRequirement(
                    L(a.Requirement.Coins, b.Requirement.Coins), I(a.Requirement.Population, b.Requirement.Population),
                    I(a.Requirement.Axes, b.Requirement.Axes), I(a.Requirement.Shovels, b.Requirement.Shovels), I(a.Requirement.Saws, b.Requirement.Saws));
            }

            return _rows[_rows.Length - 1].Requirement;
        }
    }
}
