using System;
using System.Collections.Generic;
using System.Linq;
using TownBuilder.Domain;
using UnityEngine;

namespace TownBuilder
{
    /// <summary>
    /// Land clearing numbers (v0.43.8), edited in GameContent → Land clearing. Turned into <see cref="ClearingRules"/> by
    /// <see cref="ToRules"/>; nothing about clearing times is written in the UI or the land controller.
    /// </summary>
    [Serializable]
    public sealed class LandClearingSettings
    {
        [Serializable]
        public sealed class Band
        {
            [Min(1)] public int minLevel = 1;
            [Min(1)] public int maxLevel = 5;
            [Tooltip("Base clearing time at the band's first level, in minutes.")]
            [Min(0)] public float minMinutes = 5;
            [Tooltip("Base clearing time at the band's last level, in minutes.")]
            [Min(0)] public float maxMinutes = 20;
        }

        [Tooltip("Base clearing time by the player's level at purchase (interpolated inside each band).")]
        public List<Band> bands = ClearingRules.DefaultBands
            .Select(b => new Band { minLevel = b.MinLevel, maxLevel = b.MaxLevel, minMinutes = (float)b.MinMinutes, maxMinutes = (float)b.MaxMinutes })
            .ToList();

        [Header("Plot difficulty (multiplies the base time)")]
        [Min(0.1f)] public float easy = 1f;
        [Min(0.1f)] public float medium = 1.15f;
        [Min(0.1f)] public float hard = 1.3f;
        [Tooltip("Difficulty score (0-1 per plot, plus 0.12 per ring beyond the first) from which a plot is Medium.")]
        public float mediumFrom = 0.45f;
        [Tooltip("Score from which a plot is Hard.")]
        public float hardFrom = 0.8f;

        [Header("Limits")]
        [Tooltip("Durations are rounded to this many minutes (and are at least this long).")]
        [Min(1)] public float roundMinutes = 5;
        [Tooltip("Longest clearing time, in hours.")]
        [Min(1)] public float maxHours = 120;

        [Header("Finish now")]
        [Tooltip("Gems per hour left (rounded up, at least 1).")]
        [Min(0)] public float gemsPerHour = 4;

        public ClearingRules ToRules() => new ClearingRules(
            (bands ?? new List<Band>()).Select(b => new ClearingBand(b.minLevel, b.maxLevel, b.minMinutes, b.maxMinutes)),
            easy, medium, hard, roundMinutes, maxHours * 60.0, gemsPerHour, mediumFrom, hardFrom);
    }
}
