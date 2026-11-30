using System;

namespace TownBuilder.Domain
{
    /// <summary>
    /// v0.45.0: what the loading bar shows. The bar never runs ahead of the real loading, never goes backwards, fills
    /// smoothly (at most <see cref="FillPerSecond"/> of the bar per second) and stays up for at least
    /// <see cref="MinimumSeconds"/> so the picture is seen on fast phones too.
    /// </summary>
    public sealed class LoadingProgress
    {
        /// <summary>Unity's async scene loading stops at 0.9 until the scene is allowed to activate.</summary>
        public const float UnityLoadedMark = 0.9f;

        public float MinimumSeconds { get; }
        public float FillPerSecond { get; }

        /// <summary>The share of the bar shown now, 0 to 1.</summary>
        public float Shown { get; private set; }

        public float Elapsed { get; private set; }

        /// <summary>True when the bar is full: the next scene may open.</summary>
        public bool Finished => Shown >= 1f;

        public LoadingProgress(float minimumSeconds, float fillPerSecond = 1.5f)
        {
            MinimumSeconds = Math.Max(0f, minimumSeconds);
            FillPerSecond = Math.Max(0.01f, fillPerSecond);
        }

        /// <summary>Advances by <paramref name="dt"/> seconds; <paramref name="loaded"/> is the real loading share (0 to 1).</summary>
        public void Step(float dt, float loaded)
        {
            dt = Math.Max(0f, dt);
            Elapsed += dt;
            float byTime = MinimumSeconds <= 0f ? 1f : Elapsed / MinimumSeconds;
            float target = Math.Min(Clamp01(loaded), Clamp01(byTime));
            float next = Math.Min(target, Shown + FillPerSecond * dt);
            if (next > Shown) Shown = next;
            if (Shown > 0.999f) Shown = 1f;
        }

        /// <summary>Unity's AsyncOperation.progress (0 to 0.9 while loading) as a 0 to 1 share.</summary>
        public static float FromUnityProgress(float progress) => Clamp01(progress / UnityLoadedMark);

        private static float Clamp01(float v) => v < 0f ? 0f : v > 1f ? 1f : v;
    }
}
