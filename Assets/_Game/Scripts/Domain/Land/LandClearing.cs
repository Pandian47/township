using System;
using System.Collections.Generic;

namespace TownBuilder.Domain
{
    /// <summary>Where a plot is in its life (v0.43.8).</summary>
    public enum PlotState
    {
        /// <summary>Not owned and not next to owned land.</summary>
        Locked,
        /// <summary>Not owned, next to owned land (or land being cleared): it can be bought.</summary>
        AvailableForPurchase,
        /// <summary>Bought; workers are clearing it. Nothing can be built on it yet.</summary>
        ClearingInProgress,
        /// <summary>The clearing time is up; the site waits with a "!" bubble until the player taps it (v0.45.2).</summary>
        ClearingCompleted,
        /// <summary>Owned and usable.</summary>
        Unlocked,
    }

    public enum PlotDifficulty
    {
        Easy,
        Medium,
        Hard,
    }

    /// <summary>One plot being cleared. Everything is frozen at purchase: levelling up later does not change it.</summary>
    public sealed class LandClearing
    {
        public LandClearing(PlotCoord plot, PlotDifficulty difficulty, int levelAtPurchase, long durationMs, long startUnixMs)
        {
            Plot = plot;
            Difficulty = difficulty;
            LevelAtPurchase = levelAtPurchase;
            DurationMs = Math.Max(0, durationMs);
            StartUnixMs = startUnixMs;
        }

        public PlotCoord Plot { get; }
        public PlotDifficulty Difficulty { get; }
        public int LevelAtPurchase { get; }
        public long DurationMs { get; }
        public long StartUnixMs { get; }
        public long CompleteUnixMs => StartUnixMs + DurationMs;

        public long RemainingMs(long nowUnixMs) => Math.Max(0, CompleteUnixMs - nowUnixMs);

        /// <summary>0..1, from the real elapsed time over the original duration.</summary>
        public double Progress(long nowUnixMs) => DurationMs <= 0 ? 1 : Math.Min(1, Math.Max(0, (nowUnixMs - StartUnixMs) / (double)DurationMs));

        public bool IsDue(long nowUnixMs) => nowUnixMs >= CompleteUnixMs;
    }

    /// <summary>A level range and its base clearing time (minutes), interpolated across the range.</summary>
    public readonly struct ClearingBand
    {
        public ClearingBand(int minLevel, int maxLevel, double minMinutes, double maxMinutes)
        {
            MinLevel = minLevel;
            MaxLevel = Math.Max(minLevel, maxLevel);
            MinMinutes = minMinutes;
            MaxMinutes = maxMinutes;
        }

        public int MinLevel { get; }
        public int MaxLevel { get; }
        public double MinMinutes { get; }
        public double MaxMinutes { get; }
    }

    /// <summary>
    /// How long clearing bought land takes (v0.43.8). All numbers come from settings (<c>GameContent → Land clearing</c>):
    /// base time from the player's level (interpolated inside its band; beyond the last band its top value), times the plot's
    /// difficulty, rounded to the nearest five minutes, at least five minutes and at most 120 hours.
    /// </summary>
    public sealed class ClearingRules
    {
        private readonly ClearingBand[] _bands;

        public ClearingRules(IEnumerable<ClearingBand> bands, double easy = 1.0, double medium = 1.15, double hard = 1.3,
            double roundMinutes = 5, double maxMinutes = 120 * 60, double gemsPerHour = 4, double mediumFrom = 0.45, double hardFrom = 0.8)
        {
            var list = new List<ClearingBand>(bands ?? Array.Empty<ClearingBand>());
            list.Sort((a, b) => a.MinLevel.CompareTo(b.MinLevel));
            _bands = list.ToArray();
            Easy = easy;
            Medium = medium;
            Hard = hard;
            RoundMinutes = Math.Max(1, roundMinutes);
            MaxMinutes = Math.Max(RoundMinutes, maxMinutes);
            GemsPerHour = Math.Max(0, gemsPerHour);
            MediumFrom = mediumFrom;
            HardFrom = hardFrom;
        }

        public double Easy { get; }
        public double Medium { get; }
        public double Hard { get; }
        public double RoundMinutes { get; }
        public double MaxMinutes { get; }
        public double GemsPerHour { get; }
        /// <summary>Difficulty score (0..1+) from which a plot is Medium / Hard.</summary>
        public double MediumFrom { get; }
        public double HardFrom { get; }
        public IReadOnlyList<ClearingBand> Bands => _bands;

        /// <summary>The levels and times of the design (minutes): level 1-5 5-20 min ... level 101+ 96-120 h.</summary>
        public static ClearingBand[] DefaultBands => new[]
        {
            new ClearingBand(1, 5, 5, 20),
            new ClearingBand(6, 10, 20, 60),
            new ClearingBand(11, 15, 60, 120),
            new ClearingBand(16, 20, 120, 180),
            new ClearingBand(21, 25, 180, 240),
            new ClearingBand(26, 30, 240, 360),
            new ClearingBand(31, 35, 360, 480),
            new ClearingBand(36, 40, 480, 600),
            new ClearingBand(41, 45, 600, 840),
            new ClearingBand(46, 50, 840, 1080),
            new ClearingBand(51, 55, 1080, 1440),
            new ClearingBand(56, 60, 1440, 1800),
            new ClearingBand(61, 70, 1800, 2160),
            new ClearingBand(71, 80, 2160, 2880),
            new ClearingBand(81, 90, 2880, 4320),
            new ClearingBand(91, 100, 4320, 5760),
            new ClearingBand(101, 120, 5760, 7200),
        };

        public static ClearingRules Default => new ClearingRules(DefaultBands);

        public double Multiplier(PlotDifficulty d) => d == PlotDifficulty.Hard ? Hard : d == PlotDifficulty.Medium ? Medium : Easy;

        /// <summary>Base minutes for a level: interpolated inside its band, the first band below it, the last band's top above it.</summary>
        public double BaseMinutes(int level)
        {
            if (_bands.Length == 0) return RoundMinutes;
            if (level <= _bands[0].MinLevel) return _bands[0].MinMinutes;
            foreach (var b in _bands)
            {
                if (level < b.MinLevel || level > b.MaxLevel) continue;
                double t = b.MaxLevel == b.MinLevel ? 0 : (level - b.MinLevel) / (double)(b.MaxLevel - b.MinLevel);
                return b.MinMinutes + t * (b.MaxMinutes - b.MinMinutes);
            }

            // Between bands (a gap in the settings) or above the last one: the nearest band below, at its top.
            ClearingBand below = _bands[0];
            foreach (var b in _bands)
                if (b.MaxLevel < level) below = b;
            return below.MaxMinutes;
        }

        /// <summary>Final clearing time: base × difficulty, rounded to the nearest 5 minutes, 5 minutes .. 120 hours.</summary>
        public long DurationMs(int level, PlotDifficulty difficulty)
        {
            double minutes = BaseMinutes(level) * Multiplier(difficulty);
            minutes = Math.Round(minutes / RoundMinutes, MidpointRounding.AwayFromZero) * RoundMinutes;
            minutes = Math.Min(MaxMinutes, Math.Max(RoundMinutes, minutes));
            return (long)(minutes * 60000);
        }

        /// <summary>
        /// A plot's difficulty, the same every time: how wild it is (a fixed per-plot roll for its trees and rocks) plus how far it
        /// lies from the start area. Ring 1 is mostly easy; outer rings get more medium and hard plots.
        /// </summary>
        public PlotDifficulty DifficultyFor(PlotCoord plot, int ring)
        {
            double score = ObstacleScore(plot) + 0.12 * Math.Max(0, ring - 1);
            return score >= HardFrom ? PlotDifficulty.Hard : score >= MediumFrom ? PlotDifficulty.Medium : PlotDifficulty.Easy;
        }

        /// <summary>0..1: how many obstacles a plot has (fixed per plot; the clearing site shows more of them on harder plots).</summary>
        public static double ObstacleScore(PlotCoord p)
        {
            unchecked
            {
                uint h = (uint)(p.X * 73856093) ^ (uint)(p.Y * 19349663) ^ 0x9E3779B9u;
                h ^= h >> 13;
                h *= 0x5bd1e995;
                h ^= h >> 15;
                return (h & 0xFFFF) / 65536.0;
            }
        }

        /// <summary>Gems to finish now: per started hour left at <see cref="GemsPerHour"/>, at least 1.</summary>
        public int GemCost(long remainingMs)
        {
            if (remainingMs <= 0) return 0;
            return Math.Max(1, (int)Math.Ceiling(remainingMs / 3600000.0 * GemsPerHour));
        }

        /// <summary>"1D 12H" (a day or more), "10H 22M" (an hour or more), "32M 15S", "59S".</summary>
        public static string Format(long remainingMs)
        {
            long s = (long)Math.Ceiling(Math.Max(0, remainingMs) / 1000.0);
            long d = s / 86400, h = s % 86400 / 3600, m = s % 3600 / 60, sec = s % 60;
            if (s >= 86400) return $"{d}D {h}H";
            if (s >= 3600) return $"{s / 3600}H {m}M";
            if (s >= 60) return $"{m}M {sec}S";
            return $"{sec}S";
        }
    }
}
