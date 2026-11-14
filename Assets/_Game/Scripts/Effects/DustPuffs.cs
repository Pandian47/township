using System.Collections.Generic;
using UnityEngine;

namespace TownBuilder
{
    /// <summary>
    /// The dust that puffs up around the base of a building when it is tapped (v0.42.0): a dozen soft clouds that start at the
    /// footprint's two front edges, drift outward and up while they grow, and fade. Drawn with <see cref="CueSprites.Puff"/>, no art files.
    /// Skipped entirely with Reduce motion.
    /// </summary>
    public sealed class DustPuffs : MonoBehaviour
    {
        private sealed class Puff
        {
            public SpriteRenderer Renderer;
            public Vector3 Start;
            public Vector3 Velocity;
            public float Age;
            public float Life;
            public float Size0;
            public float Size1;
            public float Alpha = 0.62f;
            public Color Tint = new Color(1f, 0.97f, 0.88f);
        }

        private readonly List<Puff> _active = new List<Puff>();
        private readonly Stack<Puff> _pool = new Stack<Puff>();

        public int ActiveCount => _active.Count;

        /// <summary>Puffs dust around the base of <paramref name="view"/> (its anchor is the footprint's bottom corner).</summary>
        public void Play(BuildingView view)
        {
            if (view == null || view.SpriteRenderer == null || MotionPreferences.ReduceMotion) return;

            float width = Mathf.Clamp(view.SpriteRenderer.bounds.size.x, 1.2f, 5f);
            int count = Mathf.Clamp(Mathf.RoundToInt(width * 5f), 8, 16);
            var anchor = view.Anchor;
            for (int i = 0; i < count; i++)
            {
                var puff = _pool.Count > 0 ? _pool.Pop() : Create();
                float x = Random.Range(-0.42f, 0.42f) * width;
                float front = Mathf.Abs(x) * 0.5f; // the two front edges of the diamond rise from the bottom corner
                puff.Start = new Vector3(anchor.x + x, anchor.y + front + Random.Range(0.02f, 0.14f), 0f);
                puff.Velocity = new Vector3(Mathf.Sign(x) * Random.Range(0.1f, 0.35f), Random.Range(0.12f, 0.3f), 0f);
                puff.Age = -Random.Range(0f, 0.08f);
                puff.Life = Random.Range(0.55f, 0.9f);
                puff.Size0 = width * Random.Range(0.06f, 0.1f);
                puff.Size1 = width * Random.Range(0.2f, 0.3f);
                puff.Alpha = 0.62f;
                puff.Tint = new Color(1f, 0.97f, 0.88f);
                puff.Renderer.enabled = false;
                _active.Add(puff);
            }
        }

        /// <summary>One cloud at a world position (the train's chimney smoke): drifts with <paramref name="velocity"/>, grows and fades.</summary>
        public void Emit(Vector3 position, Vector3 velocity, float life, float sizeStart, float sizeEnd, float alpha, Color tint)
        {
            if (MotionPreferences.ReduceMotion) return;
            var puff = _pool.Count > 0 ? _pool.Pop() : Create();
            puff.Start = position;
            puff.Velocity = velocity;
            puff.Age = 0f;
            puff.Life = life;
            puff.Size0 = sizeStart;
            puff.Size1 = sizeEnd;
            puff.Alpha = alpha;
            puff.Tint = tint;
            puff.Renderer.enabled = false;
            _active.Add(puff);
        }

        private void Update() => Step(Mathf.Min(Time.unscaledDeltaTime, BuildingView.MaxFrameSeconds));

        /// <summary>Moves every puff forward in time (the game uses Update; previews and tests step it by hand).</summary>
        public void Step(float dt)
        {
            for (int i = _active.Count - 1; i >= 0; i--)
            {
                var p = _active[i];
                p.Age += dt;
                if (p.Age >= p.Life) { Release(i); continue; }
                if (p.Age < 0f) continue;

                float k = p.Age / p.Life;
                float grow = 1f - (1f - k) * (1f - k);
                p.Renderer.transform.position = p.Start + p.Velocity * (p.Age * (1f - 0.5f * k));
                p.Renderer.transform.localScale = Vector3.one * (Mathf.Lerp(p.Size0, p.Size1, grow) / 0.64f);
                float alpha = p.Alpha * Mathf.Pow(1f - k, 1.4f) * Mathf.Min(1f, p.Age * 12f);
                p.Renderer.color = new Color(p.Tint.r, p.Tint.g, p.Tint.b, alpha);
                p.Renderer.enabled = true;
            }
        }

        private void Release(int index)
        {
            var p = _active[index];
            _active.RemoveAt(index);
            p.Renderer.enabled = false;
            _pool.Push(p);
        }

        private Puff Create()
        {
            var go = new GameObject("Puff");
            go.transform.SetParent(transform, false);
            var r = go.AddComponent<SpriteRenderer>();
            r.sprite = CueSprites.Puff;
            r.sortingLayerName = SortingLayers.Objects;
            r.sortingOrder = 3;
            r.enabled = false;
            return new Puff { Renderer = r };
        }
    }
}
