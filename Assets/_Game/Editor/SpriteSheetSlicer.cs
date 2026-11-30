using System;
using System.Collections.Generic;
using System.Linq;

namespace TownBuilder.EditorTools
{
    /// <summary>
    /// Finds the frames of a packed sprite sheet whose frames have different sizes (no fixed grid), and measures how
    /// consecutive frames line up. Pure C# on an alpha array (rows top-down), so it is unit-tested with small made-up sheets.
    ///
    /// 1. Every connected blob of non-transparent pixels (8-neighbour) is a candidate frame.
    /// 2. Tiny blobs (a detached dot or paw) are joined to the nearest frame, so no pixel is lost.
    /// 3. Blobs much bigger than a typical frame are drawings that touch their neighbour: they are eroded until they fall
    ///    apart into cores, and every pixel is given back to the nearest core (grown out from the cores, breadth first).
    /// 4. Frames are put in reading order: rows by vertical centre, then left to right.
    /// 5. <see cref="Register"/> finds the shift that overlays one frame on another best (largest overlap of their shapes),
    ///    coarse then fine. Chaining it frame to frame gives each frame's position in one shared space without jitter.
    /// </summary>
    public static class SpriteSheetSlicer
    {
        /// <summary>One frame: its bounds on the sheet (top-down pixel rows, max exclusive) and its label in <see cref="Result.Labels"/>.</summary>
        public sealed class Frame
        {
            public int Index;
            public int X0, Y0, X1, Y1;
            public int Pixels;
            public int Width => X1 - X0;
            public int Height => Y1 - Y0;
            public int Label => Index + 1;
            internal float CenterY => (Y0 + Y1) * 0.5f;
        }

        public sealed class Result
        {
            public int Width, Height;
            /// <summary>Per pixel (top-down rows): 0 = transparent, otherwise <see cref="Frame.Label"/> of the frame it belongs to.</summary>
            public int[] Labels;
            public List<Frame> Frames = new List<Frame>();
            /// <summary>Blobs that held several touching drawings and were split.</summary>
            public int SplitBlobs;
            /// <summary>Tiny detached bits joined to a nearby frame.</summary>
            public int JoinedBits;
        }

        // A blob smaller than this share of a typical frame is a detached bit, not a frame.
        private const float BitShare = 0.15f;
        // A blob this much bigger than a typical frame (area, width or height) holds touching frames.
        private const float MergedShare = 1.6f;

        public static Result Detect(byte[] alpha, int width, int height)
        {
            if (alpha == null || alpha.Length != width * height) throw new ArgumentException("alpha must hold width * height values.");
            var labels = new int[alpha.Length];
            var blobs = LabelBlobs(alpha, width, height, labels);
            if (blobs.Count == 0) return new Result { Width = width, Height = height, Labels = labels };

            int maxArea = blobs.Max(b => b.Pixels);
            var typical = blobs.Where(b => b.Pixels >= maxArea * 0.1f).ToList();
            float medArea = Median(typical.Select(b => (float)b.Pixels));
            float medW = Median(typical.Select(b => (float)b.Width));
            float medH = Median(typical.Select(b => (float)b.Height));

            var result = new Result { Width = width, Height = height, Labels = labels };

            // Detached bits → nearest real frame.
            var frames = blobs.Where(b => b.Pixels >= medArea * BitShare).ToList();
            foreach (var bit in blobs.Where(b => b.Pixels < medArea * BitShare))
            {
                if (frames.Count == 0) break;
                var target = frames.OrderBy(f => Gap(f, bit)).First();
                Relabel(labels, width, bit, target);
                result.JoinedBits++;
            }

            // Touching drawings → split.
            var final = new List<Frame>();
            int nextLabel = blobs.Max(b => b.Index) + 2;
            foreach (var f in frames)
            {
                bool merged = f.Pixels > medArea * MergedShare || f.Width > medW * MergedShare || f.Height > medH * MergedShare;
                if (!merged) { final.Add(f); continue; }
                var parts = Split(labels, width, f, medArea, ref nextLabel);
                if (parts.Count > 1) result.SplitBlobs++;
                final.AddRange(parts);
            }

            // Reading order, then relabel 1..n in that order.
            final.Sort((a, b) => a.CenterY.CompareTo(b.CenterY));
            var ordered = new List<Frame>();
            int start = 0;
            while (start < final.Count)
            {
                float rowTop = final[start].CenterY;
                int end = start;
                while (end < final.Count && final[end].CenterY - rowTop < medH * 0.5f) end++;
                ordered.AddRange(final.GetRange(start, end - start).OrderBy(f => f.X0));
                start = end;
            }

            var map = new Dictionary<int, int>();
            for (int i = 0; i < ordered.Count; i++) map[ordered[i].Label] = i + 1;
            for (int p = 0; p < labels.Length; p++)
                if (labels[p] != 0) labels[p] = map.TryGetValue(labels[p], out var l) ? l : 0;
            for (int i = 0; i < ordered.Count; i++) ordered[i].Index = i;

            result.Frames = ordered;
            return result;
        }

        /// <summary>
        /// v0.44.7: frames on a grid where one frame is several separate figures (people and a dog): every blob belongs to the grid
        /// cell holding its centre; frames are the cells in reading order (empty cells skipped). Pixels are relabelled per frame.
        /// </summary>
        public static Result DetectGrid(byte[] alpha, int width, int height, int columns, int rows)
        {
            if (alpha == null || alpha.Length != width * height) throw new ArgumentException("alpha must hold width * height values.");
            var labels = new int[alpha.Length];
            var blobs = LabelBlobs(alpha, width, height, labels);
            var cellOf = new Dictionary<int, int>();
            var frames = new Dictionary<int, Frame>();
            foreach (var b in blobs)
            {
                if (b.Pixels < 12) { cellOf[b.Label] = -1; continue; } // specks left by the background edge
                int col = Math.Min(columns - 1, (int)((b.X0 + b.X1) * 0.5f * columns / width));
                int row = Math.Min(rows - 1, (int)((b.Y0 + b.Y1) * 0.5f * rows / height));
                int cell = row * columns + col;
                cellOf[b.Label] = cell;
                if (!frames.TryGetValue(cell, out var f))
                    frames[cell] = f = new Frame { X0 = int.MaxValue, Y0 = int.MaxValue, X1 = -1, Y1 = -1 };
                f.X0 = Math.Min(f.X0, b.X0);
                f.Y0 = Math.Min(f.Y0, b.Y0);
                f.X1 = Math.Max(f.X1, b.X1);
                f.Y1 = Math.Max(f.Y1, b.Y1);
                f.Pixels += b.Pixels;
            }

            var ordered = frames.OrderBy(p => p.Key).ToList();
            var labelOfCell = new Dictionary<int, int>();
            for (int i = 0; i < ordered.Count; i++)
            {
                ordered[i].Value.Index = i;
                labelOfCell[ordered[i].Key] = i + 1;
            }

            for (int p = 0; p < labels.Length; p++)
            {
                if (labels[p] == 0) continue;
                int cell = cellOf.TryGetValue(labels[p], out var c) ? c : -1;
                labels[p] = cell >= 0 && labelOfCell.TryGetValue(cell, out var l) ? l : 0;
            }

            return new Result { Width = width, Height = height, Labels = labels, Frames = ordered.Select(p => p.Value).ToList() };
        }

        // ------------------------------------------------------------------ Registration

        /// <summary>
        /// Where <paramref name="b"/>'s top-left corner goes, relative to <paramref name="a"/>'s, so that the two shapes overlap best.
        /// <paramref name="overlap"/> is the intersection over union at that shift (1 = identical shapes).
        /// </summary>
        public static (int dx, int dy) Register(Result sheet, Frame a, Frame b, out float overlap, int searchPx = 120)
        {
            const int coarse = 6, fine = 2;
            var ca = Mask(sheet, a, coarse);
            var cb = Mask(sheet, b, coarse);
            int range = Math.Max(1, searchPx / coarse);
            var best = BestShift(ca, cb, -range, range, -range, range, out _);

            var fa = Mask(sheet, a, fine);
            var fb = Mask(sheet, b, fine);
            int k = coarse / fine;
            int cx = best.dx * k, cy = best.dy * k;
            var refined = BestShift(fa, fb, cx - k - 1, cx + k + 1, cy - k - 1, cy + k + 1, out overlap);
            return (refined.dx * fine, refined.dy * fine);
        }

        /// <summary>How well two frames match when overlaid at their best shift (0..1).</summary>
        public static float Similarity(Result sheet, Frame a, Frame b)
        {
            Register(sheet, a, b, out var overlap);
            return overlap;
        }

        private sealed class CellMask
        {
            public int W, H;
            public bool[] Cells;
            public int[] Points; // packed x | y << 16 of the filled cells
        }

        private static CellMask Mask(Result sheet, Frame f, int scale)
        {
            int w = (f.Width + scale - 1) / scale, h = (f.Height + scale - 1) / scale;
            var cells = new bool[w * h];
            for (int y = f.Y0; y < f.Y1; y++)
            {
                int row = y * sheet.Width;
                int cy = (y - f.Y0) / scale;
                for (int x = f.X0; x < f.X1; x++)
                    if (sheet.Labels[row + x] == f.Label) cells[cy * w + (x - f.X0) / scale] = true;
            }

            var points = new List<int>();
            for (int i = 0; i < cells.Length; i++)
                if (cells[i]) points.Add((i % w) | ((i / w) << 16));
            return new CellMask { W = w, H = h, Cells = cells, Points = points.ToArray() };
        }

        // Shift d so that b's cell p lands on a's cell p + d.
        private static (int dx, int dy) BestShift(CellMask a, CellMask b, int dx0, int dx1, int dy0, int dy1, out float bestIou)
        {
            bestIou = -1f;
            (int, int) best = (0, 0);
            int total = a.Points.Length + b.Points.Length;
            for (int dy = dy0; dy <= dy1; dy++)
            for (int dx = dx0; dx <= dx1; dx++)
            {
                int inter = 0;
                foreach (int p in b.Points)
                {
                    int x = (p & 0xFFFF) + dx, y = (p >> 16) + dy;
                    if (x >= 0 && y >= 0 && x < a.W && y < a.H && a.Cells[y * a.W + x]) inter++;
                }

                float iou = inter / (float)Math.Max(1, total - inter);
                // Ties go to the smallest shift, so identical shapes report (0, 0).
                if (iou > bestIou + 1e-6f || (Math.Abs(iou - bestIou) <= 1e-6f && Math.Abs(dx) + Math.Abs(dy) < Math.Abs(best.Item1) + Math.Abs(best.Item2)))
                {
                    bestIou = iou;
                    best = (dx, dy);
                }
            }

            return best;
        }

        // ------------------------------------------------------------------ Blobs

        private static List<Frame> LabelBlobs(byte[] alpha, int width, int height, int[] labels)
        {
            var blobs = new List<Frame>();
            var stack = new Stack<int>();
            for (int start = 0; start < alpha.Length; start++)
            {
                if (alpha[start] == 0 || labels[start] != 0) continue;
                var blob = new Frame { Index = blobs.Count, X0 = int.MaxValue, Y0 = int.MaxValue, X1 = -1, Y1 = -1 };
                labels[start] = blob.Label;
                stack.Push(start);
                while (stack.Count > 0)
                {
                    int p = stack.Pop();
                    int x = p % width, y = p / width;
                    Grow(blob, x, y);
                    for (int ny = Math.Max(0, y - 1); ny <= Math.Min(height - 1, y + 1); ny++)
                    for (int nx = Math.Max(0, x - 1); nx <= Math.Min(width - 1, x + 1); nx++)
                    {
                        int n = ny * width + nx;
                        if (alpha[n] == 0 || labels[n] != 0) continue;
                        labels[n] = blob.Label;
                        stack.Push(n);
                    }
                }

                blobs.Add(blob);
            }

            return blobs;
        }

        private static void Grow(Frame f, int x, int y)
        {
            if (x < f.X0) f.X0 = x;
            if (y < f.Y0) f.Y0 = y;
            if (x + 1 > f.X1) f.X1 = x + 1;
            if (y + 1 > f.Y1) f.Y1 = y + 1;
            f.Pixels++;
        }

        private static void Relabel(int[] labels, int width, Frame from, Frame to)
        {
            for (int y = from.Y0; y < from.Y1; y++)
            for (int x = from.X0; x < from.X1; x++)
            {
                int p = y * width + x;
                if (labels[p] != from.Label) continue;
                labels[p] = to.Label;
                to.X0 = Math.Min(to.X0, x);
                to.Y0 = Math.Min(to.Y0, y);
                to.X1 = Math.Max(to.X1, x + 1);
                to.Y1 = Math.Max(to.Y1, y + 1);
                to.Pixels++;
            }
        }

        // Distance between two boxes (0 when they touch or overlap).
        private static float Gap(Frame a, Frame b)
        {
            int dx = Math.Max(0, Math.Max(a.X0 - b.X1, b.X0 - a.X1));
            int dy = Math.Max(0, Math.Max(a.Y0 - b.Y1, b.Y0 - a.Y1));
            return (float)Math.Sqrt(dx * dx + dy * dy);
        }

        /// <summary>Splits a blob of touching drawings: erode until it falls apart into big cores, then grow the cores back.</summary>
        private static List<Frame> Split(int[] labels, int width, Frame blob, float medArea, ref int nextLabel)
        {
            int w = blob.Width, h = blob.Height;
            var inside = new bool[w * h];
            for (int y = 0; y < h; y++)
            for (int x = 0; x < w; x++)
                inside[y * w + x] = labels[(blob.Y0 + y) * width + blob.X0 + x] == blob.Label;

            var eroded = inside;
            List<List<int>> cores = null;
            for (int pass = 1; pass <= 16; pass++)
            {
                eroded = Erode(eroded, w, h);
                if (pass < 3) continue; // a couple of pixels never separates two drawings
                cores = Cores(eroded, w, h, medArea * 0.3f);
                if (cores.Count > 1) break;
            }

            if (cores == null || cores.Count < 2) return new List<Frame> { blob };

            // Grow every core back over the blob's pixels, breadth first (each pixel goes to the nearest core).
            var owner = new int[w * h];
            var queue = new Queue<int>();
            for (int c = 0; c < cores.Count; c++)
                foreach (int p in cores[c]) { owner[p] = c + 1; queue.Enqueue(p); }
            while (queue.Count > 0)
            {
                int p = queue.Dequeue();
                int x = p % w, y = p / w;
                for (int ny = Math.Max(0, y - 1); ny <= Math.Min(h - 1, y + 1); ny++)
                for (int nx = Math.Max(0, x - 1); nx <= Math.Min(w - 1, x + 1); nx++)
                {
                    int n = ny * w + nx;
                    if (!inside[n] || owner[n] != 0) continue;
                    owner[n] = owner[p];
                    queue.Enqueue(n);
                }
            }

            var parts = new List<Frame>();
            for (int c = 0; c < cores.Count; c++)
                parts.Add(new Frame { Index = nextLabel - 1 + c, X0 = int.MaxValue, Y0 = int.MaxValue, X1 = -1, Y1 = -1 });
            nextLabel += cores.Count;
            for (int y = 0; y < h; y++)
            for (int x = 0; x < w; x++)
            {
                int o = owner[y * w + x];
                if (!inside[y * w + x]) continue;
                if (o == 0) o = 1; // unreachable bit (cannot happen in a connected blob): keep it with the first part
                var part = parts[o - 1];
                labels[(blob.Y0 + y) * width + blob.X0 + x] = part.Label;
                Grow(part, blob.X0 + x, blob.Y0 + y);
            }

            return parts.Where(p => p.Pixels > 0).ToList();
        }

        private static bool[] Erode(bool[] m, int w, int h)
        {
            var o = new bool[m.Length];
            for (int y = 1; y < h - 1; y++)
            for (int x = 1; x < w - 1; x++)
            {
                int p = y * w + x;
                o[p] = m[p] && m[p - 1] && m[p + 1] && m[p - w] && m[p + w] && m[p - w - 1] && m[p - w + 1] && m[p + w - 1] && m[p + w + 1];
            }

            return o;
        }

        private static List<List<int>> Cores(bool[] m, int w, int h, float minArea)
        {
            var seen = new bool[m.Length];
            var cores = new List<List<int>>();
            var stack = new Stack<int>();
            for (int s = 0; s < m.Length; s++)
            {
                if (!m[s] || seen[s]) continue;
                var core = new List<int>();
                seen[s] = true;
                stack.Push(s);
                while (stack.Count > 0)
                {
                    int p = stack.Pop();
                    core.Add(p);
                    int x = p % w, y = p / w;
                    for (int ny = Math.Max(0, y - 1); ny <= Math.Min(h - 1, y + 1); ny++)
                    for (int nx = Math.Max(0, x - 1); nx <= Math.Min(w - 1, x + 1); nx++)
                    {
                        int n = ny * w + nx;
                        if (!m[n] || seen[n]) continue;
                        seen[n] = true;
                        stack.Push(n);
                    }
                }

                if (core.Count >= minArea) cores.Add(core);
            }

            return cores;
        }

        private static float Median(IEnumerable<float> values)
        {
            var v = values.OrderBy(x => x).ToList();
            if (v.Count == 0) return 0f;
            return v.Count % 2 == 1 ? v[v.Count / 2] : (v[v.Count / 2 - 1] + v[v.Count / 2]) * 0.5f;
        }
    }
}
