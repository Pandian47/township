using System;
using System.Collections.Generic;
using UnityEngine;

namespace TownBuilder
{
    /// <summary>
    /// The railway as a line of waypoints in grid cells (x along the grid's X axis, y along its Y axis). Everything on the train is
    /// placed by a distance along the path (<see cref="PointAt"/>), so a locomotive and its wagons always follow the same route at a
    /// fixed spacing. Beyond either end the path continues in a straight line, so a train can be placed off the visible railway.
    /// </summary>
    public sealed class TrainPath
    {
        private readonly Vector2[] _points;
        private readonly float[] _distanceAt; // distance from the first point to each waypoint

        public TrainPath(IReadOnlyList<Vector2> waypoints)
        {
            if (waypoints == null || waypoints.Count < 2) throw new ArgumentException("A path needs at least two waypoints.", nameof(waypoints));
            _points = new Vector2[waypoints.Count];
            _distanceAt = new float[waypoints.Count];
            for (int i = 0; i < _points.Length; i++)
            {
                _points[i] = waypoints[i];
                if (i > 0) _distanceAt[i] = _distanceAt[i - 1] + Vector2.Distance(_points[i - 1], _points[i]);
            }

            if (Length <= 0.0001f) throw new ArgumentException("The waypoints must not all be at the same place.", nameof(waypoints));
        }

        /// <summary>Distance from the first to the last waypoint.</summary>
        public float Length => _distanceAt[_distanceAt.Length - 1];

        public int WaypointCount => _points.Length;

        /// <summary>The place at <paramref name="distance"/> from the first waypoint (negative = before it, beyond <see cref="Length"/> = after the last).</summary>
        public Vector2 PointAt(float distance)
        {
            int segment = SegmentAt(distance);
            return _points[segment] + SegmentDirection(segment) * (distance - _distanceAt[segment]);
        }

        /// <summary>The unit direction of travel (towards the last waypoint) at <paramref name="distance"/>.</summary>
        public Vector2 DirectionAt(float distance) => SegmentDirection(SegmentAt(distance));

        private int SegmentAt(float distance)
        {
            if (distance <= 0f) return 0;
            for (int i = 0; i < _points.Length - 1; i++)
                if (distance < _distanceAt[i + 1]) return i;
            return _points.Length - 2;
        }

        private Vector2 SegmentDirection(int segment) => (_points[segment + 1] - _points[segment]).normalized;
    }
}
