using UnityEngine;

namespace TownBuilder
{
    /// <summary>
    /// Pictures drawn in code (no art files) for edit mode: the yellow up arrow shown above a building while a finger is held
    /// on it, the lime corner arrows at the sides of a picked-up building, and the soft diamond shadow under it.
    /// Drawn with signed distance shapes, so the edges are smooth at any size.
    /// </summary>
    public static class CueSprites
    {
        private static Sprite _corner;
        private static Sprite _up;
        private static Sprite _shadow;
        private static Sprite _puff;
        private static Sprite _pill;
        private static Sprite _card;
        private static Sprite _cardTail;
        private static Sprite _statPill;
        private static Sprite _chevron;
        private static Sprite _clock;
        private static Sprite _sickle;

        /// <summary>Width of <see cref="CornerArrow"/> in world units at scale 1.</summary>
        public const float CornerArrowWidth = 0.72f;

        /// <summary>Width and height of <see cref="Shadow"/> in world units at scale 1.</summary>
        public static readonly Vector2 ShadowSize = new Vector2(2.56f, 1.28f);

        /// <summary>
        /// A right triangle: upright edge on the left, flat bottom, the slanted edge ends at the bottom right (parallel to the
        /// lower-left edge of an isometric footprint). Pivot = its top-left corner. White-ish: tint it. Flip it for the right side.
        /// </summary>
        public static Sprite CornerArrow => _corner != null ? _corner : (_corner = MakeCorner());

        /// <summary>A banded yellow arrow with a brown outline pointing up, pivot at the bottom centre (160 px per unit).</summary>
        public static Sprite UpArrow => _up != null ? _up : (_up = MakeUp());

        /// <summary>A solid isometric diamond with softened edges, pivot in the middle. Tint it.</summary>
        public static Sprite Shadow => _shadow != null ? _shadow : (_shadow = MakeShadow());

        /// <summary>Builds every picture now, so the first lift does not hitch while they are drawn.</summary>
        public static void Warm()
        {
            _ = CornerArrow;
            _ = UpArrow;
            _ = Shadow;
            _ = Puff;
            _ = Pill;
            _ = Card;
            _ = CardTail;
            _ = StatPill;
            _ = Chevron;
            _ = Clock;
            _ = Sickle;
        }

        /// <summary>A soft round dust cloud, pivot in the middle, 0.64 world units at scale 1. Tint it.</summary>
        public static Sprite Puff => _puff != null ? _puff : (_puff = MakePuff());

        /// <summary>A dark rounded label background (9-slice: border 32 px), for the name pill shown when a building is tapped.</summary>
        public static Sprite Pill => _pill != null ? _pill : (_pill = MakePill());

        /// <summary>A cream rounded card with a soft tan edge (9-slice, border 30 px): the crop info card.</summary>
        public static Sprite Card => _card != null ? _card : (_card = MakeCard());

        /// <summary>The little downward triangle under the card, pointing at the pressed icon (cream, pivot at its tip).</summary>
        public static Sprite CardTail => _cardTail != null ? _cardTail : (_cardTail = MakeCardTail());

        /// <summary>A light rounded pill (9-slice, border 24 px) behind a small icon and number.</summary>
        public static Sprite StatPill => _statPill != null ? _statPill : (_statPill = MakeStatPill());

        /// <summary>A thick white chevron pointing left (flip it for right), with round ends, for scroll buttons.</summary>
        public static Sprite Chevron => _chevron != null ? _chevron : (_chevron = MakeChevron());

        /// <summary>A small gold clock (ring, face and two hands).</summary>
        public static Sprite Clock => _clock != null ? _clock : (_clock = MakeClock());

        /// <summary>v0.45.37: a chunky sickle (steel crescent blade, wooden handle, cream edge) for the <see cref="HarvestBar"/>.</summary>
        public static Sprite Sickle => _sickle != null ? _sickle : (_sickle = MakeSickle());

        private static Sprite MakeSickle()
        {
            const int n = 256;
            const float rim = 11f; // cream sticker edge, like the crop icons
            const float outerR = 84f, innerR = 68f;
            var outline = new Color(0.27f, 0.2f, 0.2f);
            var woodLine = new Color(0.42f, 0.2f, 0.06f);
            var outer = new Vector2(130f, 158f); // the blade is this circle...
            var inner = new Vector2(97f, 143f);  // ...minus this one: open to the left, thickest on the right
            CircleCrossings(outer, outerR, inner, innerR, out var tipA, out var tipB);
            var gripTop = new Vector2(128f, 78f);
            var gripEnd = new Vector2(106f, 34f);
            var along = (gripTop - gripEnd).normalized;
            var pixels = new Color32[n * n];
            for (int y = 0; y < n; y++)
            {
                for (int x = 0; x < n; x++)
                {
                    var p = new Vector2(x + 0.5f, y + 0.5f);
                    float cutting = (p - inner).magnitude - innerR; // distance from the sharp inner edge
                    float blade = Mathf.Max((p - outer).magnitude - outerR, -cutting);
                    if (blade > 0f) blade = CrescentDistance(p, outer, outerR, inner, innerR, tipA, tipB);
                    float grip = SdSegment(p, gripTop, gripEnd) - 20f;
                    float d = Mathf.Min(blade, grip);
                    float a = Mathf.Clamp01(0.7f - (d - rim));
                    if (a <= 0f) continue;
                    Color c;
                    if (grip < 0f)
                    {
                        float t = Vector2.Dot(p - gripEnd, along);
                        float side = (p.x - gripEnd.x) * along.y - (p.y - gripEnd.y) * along.x; // negative = lit left side
                        c = t > 44f ? new Color(1f, 0.8f, 0.3f)                                  // brass ring where the blade goes in
                            : Color.Lerp(new Color(0.96f, 0.64f, 0.28f), new Color(0.72f, 0.38f, 0.13f), Mathf.InverseLerp(-12f, 14f, side));
                        if (Mathf.Abs(t - 44f) < 2f || grip > -5f) c = woodLine;
                    }
                    else
                    {
                        float shade = Mathf.InverseLerp(0f, 50f, cutting);
                        c = cutting < 12f ? new Color(0.96f, 0.98f, 1f) : Color.Lerp(new Color(0.78f, 0.85f, 0.93f), new Color(0.55f, 0.64f, 0.76f), shade);
                        if (blade > -5f) c = outline;
                    }

                    c = Color.Lerp(c, new Color(1f, 0.96f, 0.84f), Mathf.Clamp01(d + 0.5f)); // outside the sickle itself: the edge
                    pixels[y * n + x] = new Color(c.r, c.g, c.b, a);
                }
            }

            return ToSprite(pixels, n, n, new Vector2(0.5f, 0.5f), 100f);
        }

        /// <summary>The two points where the circles cross (the tips of the crescent).</summary>
        private static void CircleCrossings(Vector2 a, float ra, Vector2 b, float rb, out Vector2 first, out Vector2 second)
        {
            var ab = b - a;
            float dist = ab.magnitude;
            float x = (dist * dist + ra * ra - rb * rb) / (2f * dist);
            float h = Mathf.Sqrt(Mathf.Max(0f, ra * ra - x * x));
            var dir = ab / dist;
            var side = new Vector2(-dir.y, dir.x);
            first = a + dir * x + side * h;
            second = a + dir * x - side * h;
        }

        /// <summary>Distance from a point outside the crescent (outer circle minus inner circle) to its edge, round at the tips.</summary>
        private static float CrescentDistance(Vector2 p, Vector2 outer, float outerR, Vector2 inner, float innerR, Vector2 tipA, Vector2 tipB)
        {
            float d = Mathf.Min((p - tipA).magnitude, (p - tipB).magnitude);
            var onOuter = outer + (p - outer).normalized * outerR;
            if ((onOuter - inner).magnitude >= innerR) d = Mathf.Min(d, (p - onOuter).magnitude);
            var onInner = inner + (p - inner).normalized * innerR;
            if ((onInner - outer).magnitude <= outerR) d = Mathf.Min(d, (p - onInner).magnitude);
            return d;
        }

        private static Sprite MakeCard()
        {
            const int n = 96;
            var pixels = new Color32[n * n];
            for (int y = 0; y < n; y++)
            {
                for (int x = 0; x < n; x++)
                {
                    float d = SdRoundBox(new Vector2(x + 0.5f, y + 0.5f), new Vector2(n * 0.5f, n * 0.5f), new Vector2(n * 0.5f - 1f, n * 0.5f - 1f), 30f);
                    float a = Mathf.Clamp01(0.7f - d);
                    if (a <= 0f) continue;
                    var c = d > -3f ? new Color(0.86f, 0.75f, 0.58f) : new Color(1f, 0.97f, 0.9f);
                    pixels[y * n + x] = new Color(c.r, c.g, c.b, a);
                }
            }

            return ToSprite(pixels, n, n, new Vector2(0.5f, 0.5f), 100f, new Vector4(32f, 32f, 32f, 32f));
        }

        private static Sprite MakeCardTail()
        {
            const int w = 48, h = 28;
            var tri = new[] { new Vector2(0, h), new Vector2(w * 0.5f, 0), new Vector2(w, h) };
            // (0,h) -> (w/2,0) -> (w,h) is counter-clockwise in y-up, as SdPolygon needs.
            var pixels = new Color32[w * h];
            for (int y = 0; y < h; y++)
            {
                for (int x = 0; x < w; x++)
                {
                    float d = SdPolygon(new Vector2(x + 0.5f, y + 0.5f), tri);
                    float a = Mathf.Clamp01(0.7f - d);
                    if (a > 0f) pixels[y * w + x] = new Color(1f, 0.97f, 0.9f, a);
                }
            }

            return ToSprite(pixels, w, h, new Vector2(0.5f, 0f), 100f);
        }

        private static Sprite MakeStatPill()
        {
            const int w = 80, h = 56;
            var pixels = new Color32[w * h];
            for (int y = 0; y < h; y++)
            {
                for (int x = 0; x < w; x++)
                {
                    float d = SdRoundBox(new Vector2(x + 0.5f, y + 0.5f), new Vector2(w * 0.5f, h * 0.5f), new Vector2(w * 0.5f - 1f, h * 0.5f - 1f), 27f);
                    float a = Mathf.Clamp01(0.7f - d);
                    if (a > 0f) pixels[y * w + x] = new Color(0.98f, 0.9f, 0.84f, a);
                }
            }

            return ToSprite(pixels, w, h, new Vector2(0.5f, 0.5f), 100f, new Vector4(26f, 26f, 26f, 26f));
        }

        private static Sprite MakeChevron()
        {
            const int w = 64, h = 112;
            var a = new Vector2(w - 14f, 10f);
            var b = new Vector2(16f, h * 0.5f);
            var c = new Vector2(w - 14f, h - 10f);
            var pixels = new Color32[w * h];
            for (int y = 0; y < h; y++)
            {
                for (int x = 0; x < w; x++)
                {
                    var p = new Vector2(x + 0.5f, y + 0.5f);
                    float d = Mathf.Min(SdSegment(p, a, b), SdSegment(p, b, c)) - 9f;
                    float al = Mathf.Clamp01(0.7f - d);
                    if (al > 0f) pixels[y * w + x] = new Color(1f, 1f, 1f, al);
                }
            }

            return ToSprite(pixels, w, h, new Vector2(0.5f, 0.5f), 100f);
        }

        private static Sprite MakeClock()
        {
            const int n = 96;
            var centre = new Vector2(n * 0.5f, n * 0.5f);
            var brown = new Color(0.5f, 0.27f, 0.08f);
            var pixels = new Color32[n * n];
            for (int y = 0; y < n; y++)
            {
                for (int x = 0; x < n; x++)
                {
                    var p = new Vector2(x + 0.5f, y + 0.5f);
                    float r = (p - centre).magnitude;
                    float a = Mathf.Clamp01(0.7f - (r - 46f));
                    if (a <= 0f) continue;
                    Color c;
                    if (r > 43f) c = brown;                       // thin dark edge
                    else if (r > 33f) c = new Color(1f, 0.8f, 0.18f); // gold ring
                    else c = new Color(1f, 0.97f, 0.86f);          // face
                    float hands = Mathf.Min(SdSegment(p, centre, centre + new Vector2(0f, 24f)), SdSegment(p, centre, centre + new Vector2(17f, -9f))) - 3.2f;
                    if (hands < 0.5f && r < 33f) c = Color.Lerp(c, brown, Mathf.Clamp01(0.5f - hands));
                    pixels[y * n + x] = new Color(c.r, c.g, c.b, a);
                }
            }

            return ToSprite(pixels, n, n, new Vector2(0.5f, 0.5f), 100f);
        }

        private static float SdSegment(Vector2 p, Vector2 a, Vector2 b)
        {
            var ab = b - a;
            float t = Mathf.Clamp01(Vector2.Dot(p - a, ab) / ab.sqrMagnitude);
            return (p - (a + t * ab)).magnitude;
        }

        private static Sprite MakePuff()
        {
            const int n = 64;
            var pixels = new Color32[n * n];
            for (int y = 0; y < n; y++)
            {
                for (int x = 0; x < n; x++)
                {
                    float d = new Vector2(x + 0.5f - n * 0.5f, y + 0.5f - n * 0.5f).magnitude / (n * 0.5f);
                    float a = Mathf.Clamp01((1f - d) / 0.75f);
                    a = a * a * (3f - 2f * a);
                    if (a > 0f) pixels[y * n + x] = new Color(1f, 0.97f, 0.88f, a);
                }
            }

            return ToSprite(pixels, n, n, new Vector2(0.5f, 0.5f), 100f);
        }

        private static Sprite MakePill()
        {
            const int w = 96, h = 64;
            var pixels = new Color32[w * h];
            for (int y = 0; y < h; y++)
            {
                for (int x = 0; x < w; x++)
                {
                    float d = SdRoundBox(new Vector2(x + 0.5f, y + 0.5f), new Vector2(w * 0.5f, h * 0.5f), new Vector2(w * 0.5f - 1f, h * 0.5f - 1f), 31f);
                    float a = Mathf.Clamp01(0.7f - d);
                    if (a > 0f) pixels[y * w + x] = new Color(0.09f, 0.13f, 0.05f, a * 0.9f);
                }
            }

            return ToSprite(pixels, w, h, new Vector2(0.5f, 0.5f), 100f, new Vector4(32f, 32f, 32f, 32f));
        }

        // ------------------------------------------------------------------ Corner arrow

        private static Sprite MakeCorner()
        {
            const int w = 72, h = 36;
            const float r = 4f;
            var tri = InsetTriangle(new Vector2(0, 0), new Vector2(w, 0), new Vector2(0, h), r);
            var pixels = new Color32[w * h];
            for (int y = 0; y < h; y++)
            {
                for (int x = 0; x < w; x++)
                {
                    float d = SdPolygon(new Vector2(x + 0.5f, y + 0.5f), tri) - r;
                    float a = Mathf.Clamp01(0.7f - d);
                    if (a <= 0f) continue;
                    float t = y / (float)h;
                    var c = Color.Lerp(new Color(0.72f, 1f, 0.1f), new Color(0.88f, 1f, 0.45f), t * 0.7f);
                    pixels[y * w + x] = new Color(c.r, c.g, c.b, a);
                }
            }

            return ToSprite(pixels, w, h, new Vector2(0f, 1f), 100f);
        }

        // ------------------------------------------------------------------ Up arrow

        private static Sprite MakeUp()
        {
            const int w = 112, h = 176;
            const int headBase = 104;
            const float r = 9f;
            var outline = new Color(0.55f, 0.3f, 0.04f);
            var tri = InsetTriangle(new Vector2(2, headBase), new Vector2(w - 2, headBase), new Vector2(w * 0.5f, h - 2), r);
            var pixels = new Color32[w * h];
            for (int y = 0; y < h; y++)
            {
                for (int x = 0; x < w; x++)
                {
                    var p = new Vector2(x + 0.5f, y + 0.5f);
                    float d = Mathf.Min(SdPolygon(p, tri) - r, SdRoundBox(p, new Vector2(w * 0.5f, 62f), new Vector2(25f, 58f), 14f));
                    float a = Mathf.Clamp01(0.7f - d);
                    if (a <= 0f) continue;

                    float t = y / (float)h;
                    var c = new Color(0.98f + 0.02f * t, 0.8f + 0.17f * t, 0.06f + 0.3f * t);
                    if (y < headBase - 4)
                    {
                        // The shaft is five rounded segments: a lighter top half and a brown line between each.
                        float local = (y - 6) % 22f;
                        if (local > 13.6f) c = new Color(Mathf.Min(1f, c.r + 0.1f), Mathf.Min(1f, c.g + 0.1f), Mathf.Min(1f, c.b + 0.1f));
                        if (local < 1.6f && y > 8 && y < headBase - 8 && Mathf.Abs(x - w * 0.5f) < 26f) c = outline;
                    }

                    if (d > -4f) c = outline;
                    pixels[y * w + x] = new Color(c.r, c.g, c.b, a);
                }
            }

            return ToSprite(pixels, w, h, new Vector2(0.5f, 0f), 160f);
        }

        // ------------------------------------------------------------------ Shadow

        private static Sprite MakeShadow()
        {
            const int w = 256, h = 128;
            var pixels = new Color32[w * h];
            for (int y = 0; y < h; y++)
            {
                for (int x = 0; x < w; x++)
                {
                    float d = Mathf.Abs(x + 0.5f - w * 0.5f) / (w * 0.5f) + Mathf.Abs(y + 0.5f - h * 0.5f) / (h * 0.5f); // 1 at the edge
                    float a = Mathf.Clamp01((1f - d) / 0.03f);
                    if (a > 0f) pixels[y * w + x] = new Color(1f, 1f, 1f, a);
                }
            }

            return ToSprite(pixels, w, h, new Vector2(0.5f, 0.5f), 100f);
        }

        // ------------------------------------------------------------------ Shape helpers

        /// <summary>Signed distance to a convex counter-clockwise polygon (negative inside).</summary>
        private static float SdPolygon(Vector2 p, Vector2[] pts)
        {
            float dmin = float.MaxValue;
            bool inside = true;
            for (int i = 0; i < pts.Length; i++)
            {
                var a = pts[i];
                var b = pts[(i + 1) % pts.Length];
                var e = b - a;
                float t = Mathf.Clamp01(Vector2.Dot(p - a, e) / e.sqrMagnitude);
                dmin = Mathf.Min(dmin, (p - (a + t * e)).magnitude);
                if (e.x * (p.y - a.y) - e.y * (p.x - a.x) < 0f) inside = false;
            }

            return inside ? -dmin : dmin;
        }

        private static float SdRoundBox(Vector2 p, Vector2 centre, Vector2 half, float radius)
        {
            var q = new Vector2(Mathf.Abs(p.x - centre.x) - half.x + radius, Mathf.Abs(p.y - centre.y) - half.y + radius);
            return new Vector2(Mathf.Max(q.x, 0f), Mathf.Max(q.y, 0f)).magnitude + Mathf.Min(Mathf.Max(q.x, q.y), 0f) - radius;
        }

        /// <summary>The triangle pulled in by <paramref name="r"/>; draw it with <c>SdPolygon - r</c> to get rounded corners.</summary>
        private static Vector2[] InsetTriangle(Vector2 a, Vector2 b, Vector2 c, float r)
        {
            float la = (b - c).magnitude, lb = (a - c).magnitude, lc = (a - b).magnitude;
            float s = (la + lb + lc) * 0.5f;
            float area = Mathf.Abs((b.x - a.x) * (c.y - a.y) - (c.x - a.x) * (b.y - a.y)) * 0.5f;
            float inRadius = area / s;
            var incentre = (la * a + lb * b + lc * c) / (2f * s);
            float k = (inRadius - r) / inRadius;
            return new[] { incentre + (a - incentre) * k, incentre + (b - incentre) * k, incentre + (c - incentre) * k };
        }

        private static Sprite ToSprite(Color32[] pixels, int w, int h, Vector2 pivot, float ppu, Vector4 border = default)
        {
            var tex = new Texture2D(w, h, TextureFormat.RGBA32, false)
            {
                filterMode = FilterMode.Bilinear,
                wrapMode = TextureWrapMode.Clamp,
                hideFlags = HideFlags.HideAndDontSave,
            };
            tex.SetPixels32(pixels);
            tex.Apply();
            return Sprite.Create(tex, new Rect(0, 0, w, h), pivot, ppu, 0, SpriteMeshType.FullRect, border);
        }
    }
}
