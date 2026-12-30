// Copyright © 2026 DiSCiNFO contributors. LGPL-2.1-or-later.
// Paired-edge model v0.1 and field-quality gate v0.3, ported from the frozen
// numerical prototype. Opposite boundaries vote together; axes must coexist.
using System;
using System.Collections.Generic;
using System.Linq;

namespace BDInfo.DVD
{
    internal static class PairedEdges
    {
        internal sealed class Pair
        {
            public int A, B;
            public Pair(int a, int b) { A = a; B = b; }
        }
        internal sealed class Picture
        {
            public int Index, Width, Height;
            public double Sar;
            public double[][] Rows, Columns;
            public bool Suspect;
        }
        internal sealed class Vote
        {
            public int Width, Height;
            public double Sar, Coded;
            public Pair X, Y;
        }
        internal sealed class Measurement
        {
            public int Width, Height, Samples, Joint;
            public double Ratio, MinRatio, MaxRatio;
            public bool Variable;
        }
        internal static double Percentile(IEnumerable<double> values, double fraction)
        {
            double[] v = values.OrderBy(x => x).ToArray();
            if (v.Length == 0) throw new ArgumentException("Empty profile");
            double p = (v.Length - 1) * fraction;
            int a = (int)p;
            return v[a] + (v[Math.Min(a + 1, v.Length - 1)] - v[a]) * (p - a);
        }
        private static int Median(IEnumerable<int> values)
        { return (int)Percentile(values.Select(x => (double)x), .5); }

        internal static Picture Profile(byte[] data, int w, int h, int index, double sar)
        {
            if (w < 16 || h < 16 || data.Length != w * h) throw new ArgumentException("Invalid picture");
            var p = new Picture { Index = index, Width = w, Height = h, Sar = sar,
                Rows = new double[3][], Columns = new double[3][] };
            int x0 = (int)(w * .1), x3 = (int)(w * .9);
            int y0 = (int)(h * .1), y3 = (int)(h * .9);
            for (int band = 0; band < 3; band++)
            {
                int xa = x0 + (x3 - x0) * band / 3, xb = x0 + (x3 - x0) * (band + 1) / 3;
                int ya = y0 + (y3 - y0) * band / 3, yb = y0 + (y3 - y0) * (band + 1) / 3;
                p.Rows[band] = new double[h]; p.Columns[band] = new double[w];
                for (int y = 0; y < h; y++)
                {
                    long sum = 0;
                    for (int x = xa; x < xb; x++) sum += data[y * w + x];
                    p.Rows[band][y] = (double)sum / (xb - xa);
                }
                for (int x = 0; x < w; x++)
                {
                    long sum = 0;
                    for (int y = ya; y < yb; y++) sum += data[y * w + x];
                    p.Columns[band][x] = (double)sum / (yb - ya);
                }
            }
            p.Suspect = SuspectFields(p.Rows);
            return p;
        }
        internal static bool SuspectFields(double[][] rows)
        {
            int h = rows[0].Length, start = (int)(h * .15) & ~1, stop = (int)(h * .85) & ~1;
            if (stop - start < 8) return false;
            int evenDark = 0, oddDark = 0;
            foreach (double[] band in rows)
            {
                var even = new List<double>(); var odd = new List<double>();
                for (int y = start; y < stop; y += 2) { even.Add(band[y]); odd.Add(band[y + 1]); }
                if (Percentile(even, .90) <= 1 && Percentile(odd, .75) >= 8) evenDark++;
                if (Percentile(odd, .90) <= 1 && Percentile(even, .75) >= 8) oddDark++;
            }
            return evenDark >= 2 || oddDark >= 2;
        }
        private static int? Edge(double[] profile, bool reverse)
        {
            double[] p = reverse ? profile.Reverse().ToArray() : profile;
            int k = Array.FindIndex(p, x => x > 24);
            if (k < 0 || k > p.Length * .375) return null;
            double[] inside = p.Skip(k).Take(8).ToArray();
            if (inside.Length < 4) return null;
            double black = k == 0 ? 0 : Percentile(p.Skip(Math.Max(0, k - 8)).Take(Math.Min(k, 8)), .5);
            double bright = Percentile(inside, .5);
            if (bright < 32 || bright - black < 12 || inside.Count(x => x > 24) < inside.Length * .75) return null;
            return k;
        }
        private static int? ClearEdge(double[][] bands, bool reverse)
        {
            var votes = bands.Select(b => Edge(b, reverse)).Where(x => x.HasValue).Select(x => x.Value).ToList();
            if (votes.Count < 2) return null;
            var group = votes.Select(a => votes.Where(v => Math.Abs(v - a) <= 2).ToList())
                .OrderByDescending(g => g.Count).ThenBy(g => g.Min()).First();
            return group.Count < 2 ? (int?)null : Median(group);
        }
        internal static Pair GetPair(double[][] bands)
        {
            int? a = ClearEdge(bands, false), b = ClearEdge(bands, true);
            int n = bands[0].Length;
            if (!a.HasValue || !b.HasValue || n - a.Value - b.Value < n * .25) return null;
            return new Pair(a.Value, b.Value);
        }
        internal static List<List<Pair>> Clusters(IEnumerable<Pair> votes, int tolerance)
        {
            var groups = new List<List<Pair>>();
            foreach (Pair v in votes.Where(v => v != null).OrderBy(v => v.A + v.B).ThenBy(v => v.A).ThenBy(v => v.B))
            {
                var home = groups.FirstOrDefault(g => Near(g[0], v, tolerance));
                if (home == null) groups.Add(new List<Pair> { v }); else home.Add(v);
            }
            return groups.OrderByDescending(g => g.Count).ThenBy(g => g[0].A + g[0].B).ToList();
        }
        private static bool Near(Pair a, Pair b, int tolerance)
        { return a != null && b != null && Math.Abs(a.A - b.A) <= tolerance && Math.Abs(a.B - b.B) <= tolerance; }
        private static Pair Middle(List<Pair> group)
        { return new Pair(Median(group.Select(v => v.A)), Median(group.Select(v => v.B))); }
        private static Pair SamplePair(IEnumerable<Pair> pairs)
        {
            var groups = Clusters(pairs, 4);
            return groups.Count == 0 ? null : Middle(groups[0]);
        }
        internal static Vote Sample(List<Picture> pictures, double coded)
        {
            if (pictures.Count == 0) return null;
            Picture first = pictures[0];
            if (pictures.Any(p => p.Width != first.Width || p.Height != first.Height || p.Sar != first.Sar)) return null;
            return new Vote { Width = first.Width, Height = first.Height, Sar = first.Sar, Coded = coded,
                X = SamplePair(pictures.Select(p => GetPair(p.Columns))), Y = SamplePair(pictures.Select(p => GetPair(p.Rows))) };
        }
        internal static List<Picture> RetainFullDecode(List<Picture> frames)
        {
            var good = frames.Where(p => p.Index >= 16 && !p.Suspect).ToList();
            if (good.Count < 3) return new List<Picture>();
            int count = Math.Min(8, good.Count);
            return Enumerable.Range(0, count).Select(i => good[i * (good.Count - 1) / (count - 1)]).ToList();
        }
        private static double Ratio(Vote s, int w, int h)
        {
            double dar = s.Coded > 0 && s.Height <= 576 ? s.Coded : s.Width * s.Sar / s.Height;
            int full = s.Width == 720 ? (w >= 700 ? w : 704) : s.Width;
            return dar * w / full * s.Height / h;
        }
        internal static Measurement Aggregate(IEnumerable<Vote> source)
        {
            var samples = source.Where(s => s != null).ToList();
            if (samples.Count == 0) return null;
            Vote first = samples[0];
            if (samples.Any(s => s.Width != first.Width || s.Height != first.Height || s.Coded != first.Coded || s.Sar != first.Sar)) return null;
            int tx = Math.Max(4, first.Width / 160), ty = Math.Max(4, first.Height / 160);
            var xs = Clusters(samples.Select(s => s.X), tx); var ys = Clusters(samples.Select(s => s.Y), ty);
            int nx = samples.Count(s => s.X != null), ny = samples.Count(s => s.Y != null);
            if (xs.Count == 0 || ys.Count == 0 || xs[0].Count < Math.Max(3, Math.Ceiling(nx * .35)) ||
                ys[0].Count < Math.Max(3, Math.Ceiling(ny * .35))) return null;
            Pair x = Middle(xs[0]), y = Middle(ys[0]);
            int w = (first.Width - x.A - x.B) & ~1, h = (first.Height - y.A - y.B) & ~1;
            if (w < first.Width * .9 && h < first.Height * .9) return null;
            int joint = samples.Count(s => Near(s.X, x, tx) && Near(s.Y, y, ty));
            if (joint < 3) return null;
            var r = new Measurement { Width = w, Height = h, Samples = samples.Count, Joint = joint, Ratio = Ratio(first, w, h) };
            r.MinRatio = r.MaxRatio = r.Ratio;
            // Report only alternative rectangles supported together at actual sample
            // locations, never the Cartesian product of unrelated edge votes.
            foreach (var gx in xs.Where(g => g == xs[0] || g.Count >= Math.Max(3, nx * .2)))
            foreach (var gy in ys.Where(g => g == ys[0] || g.Count >= Math.Max(3, ny * .2)))
            {
                Pair ax = Middle(gx), ay = Middle(gy);
                if (samples.Count(s => Near(s.X, ax, tx) && Near(s.Y, ay, ty)) < Math.Max(3, samples.Count * .2)) continue;
                int aw = (first.Width - ax.A - ax.B) & ~1, ah = (first.Height - ay.A - ay.B) & ~1;
                if (aw < first.Width * .9 && ah < first.Height * .9) continue;
                double ar = Ratio(first, aw, ah);
                if (Math.Abs(ar - r.Ratio) < .05) continue;
                r.Variable = true; r.MinRatio = Math.Min(r.MinRatio, ar); r.MaxRatio = Math.Max(r.MaxRatio, ar);
            }
            return r;
        }
    }
}
