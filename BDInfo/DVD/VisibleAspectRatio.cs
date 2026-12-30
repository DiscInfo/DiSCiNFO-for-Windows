//============================================================================
// DiSCiNFO - visible (active picture) aspect ratio
// Copyright © 2026 DiSCiNFO contributors
//
// This library is free software; you can redistribute it and/or
// modify it under the terms of the GNU Lesser General Public
// License as published by the Free Software Foundation; either
// version 2.1 of the License, or (at your option) any later version.
//
// This library is distributed in the hope that it will be useful,
// but WITHOUT ANY WARRANTY; without even the implied warranty of
// MERCHANTABILITY or FITNESS FOR A PARTICULAR PURPOSE.  See the GNU
// Lesser General Public License for more details.
//=============================================================================

using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Text;
using System.Text.RegularExpressions;
using System.Threading;
using System.Threading.Tasks;

namespace BDInfo.DVD
{
    /// <summary>
    /// Measures the aspect ratio of the picture that is actually visible, i.e.
    /// without letterbox / pillarbox bars. DVDs use paired clear edges and
    /// per-picture decoder quality; Blu-rays use sampled key-frame luma bounds.
    ///
    /// The container says 16:9 (or 4:3 on DVD); a scope film on that disc is
    /// 2.40:1 on screen. This is what this class reports.
    /// </summary>
    public static class VisibleAspectRatio
    {
        private const int MaxParallel = 3;
        private static readonly object ReadLock = new object();

        private class Sample
        {
            public Func<Stream> Open;
            public long Offset;
            public int Length;
            public string Format;           // ffmpeg demuxer: mpegts / mpeg
            public byte[] Data;
            public int Width, Height, CropW, CropH;
            public double Sar;
            public PairedEdges.Vote EdgeVote;
            public string SkipFrame;        // ffmpeg -skip_frame: nokey / nointra
            public double CodedRatio;       // 4:3 or 16:9 as the IFO / clip info says, 0 = unknown

            /// <summary>Aspect ratio of an area of this picture.</summary>
            public double RatioOf(int cropW, int cropH)
            {
                // SD: the disc decides, as in a player; the pixel ratio of the stream can
                // say otherwise, or count 704 columns as the full width (H.264).
                double ratio = CodedRatio > 0 && Height <= 576 ? CodedRatio : Width * Sar / Height;
                return ratio * cropW / FullWidth(Width, cropW) * Height / cropH;
            }
        }

        /// <summary>
        /// Columns that make up the full 4:3 or 16:9 width. SD video has 720, but the
        /// picture of most transfers fills only 700 to 720 of them, and 704 are nominal.
        /// </summary>
        private static int FullWidth(int width, int cropW)
        {
            if (width != 720) return width;
            return cropW >= 700 ? cropW : 704;
        }

        public class Result
        {
            public double Ratio;
            public int Width, Height;
            public double MinRatio, MaxRatio;
            public bool Variable;
            public int Samples;
            public int AgreeingSamples;

            public override string ToString()
            {
                string s = string.Format(CultureInfo.InvariantCulture, "{0:F2}:1 ({1}x{2})", Ratio, Width, Height);
                if (Variable)
                    s += string.Format(CultureInfo.InvariantCulture, " / variable {0:F2}:1 - {1:F2}:1", MinRatio, MaxRatio);
                return s;
            }
        }

        /// <summary>Path of the bundled (or installed) ffmpeg, or null.</summary>
        public static string FindFfmpeg()
        {
            string env = Environment.GetEnvironmentVariable("DISCINFO_FFMPEG");
            if (!string.IsNullOrEmpty(env) && File.Exists(env)) return env;

            string dir = AppDomain.CurrentDomain.BaseDirectory;
            foreach (string candidate in new[]
            {
                Path.Combine(dir, "ffmpeg", "ffmpeg.exe"),
                Path.Combine(dir, "ffmpeg.exe"),
                Path.Combine(dir, "ffmpeg", "ffmpeg"),
            })
            {
                if (File.Exists(candidate)) return candidate;
            }
            string path = Environment.GetEnvironmentVariable("PATH") ?? "";
            foreach (string p in path.Split(Path.PathSeparator))
            {
                foreach (string name in new[] { "ffmpeg.exe", "ffmpeg" })   // "ffmpeg": Linux
                {
                    try
                    {
                        string exe = Path.Combine(p.Trim('"'), name);
                        if (File.Exists(exe)) return exe;
                    }
                    catch { }
                }
            }
            return null;
        }

        /// <summary>
        /// Report text for the playlist ("2.40:1 (1920x800)"), cached per disc;
        /// null when it cannot be measured (no ffmpeg, no video, too few samples).
        /// </summary>
        public static string Get(BDROM bdrom, TSPlaylistFile playlist)
        {
            lock (bdrom.VisibleAspectRatios)
            {
                if (bdrom.VisibleAspectRatios.ContainsKey(playlist.Name))
                    return bdrom.VisibleAspectRatios[playlist.Name];
            }
            string text = null;
            try
            {
                Result r = Measure(bdrom, playlist);
                if (r != null) text = r.ToString();
            }
            catch
            {
                text = null;
            }
            lock (bdrom.VisibleAspectRatios)
            {
                bdrom.VisibleAspectRatios[playlist.Name] = text;
            }
            return text;
        }

        public static Result Measure(BDROM bdrom, TSPlaylistFile playlist)
        {
            string ffmpeg = FindFfmpeg();
            if (ffmpeg == null || playlist.VideoStreams.Count == 0) return null;

            List<Sample> samples = PlanSamples(bdrom, playlist, false);
            if (samples.Count == 0) return null;
            if (bdrom.IsDVD)
            {
                string decoder = DvdFrameDecoder.Find();
                if (decoder == null) return null;
                // The validated fixed grid covers all three positions per section.
                samples.AddRange(PlanSamples(bdrom, playlist, true));
                RunSamples(decoder, samples);
                var measured = PairedEdges.Aggregate(samples.Select(s => s.EdgeVote));
                return measured == null ? null : new Result {
                    Width = measured.Width, Height = measured.Height, Ratio = measured.Ratio,
                    MinRatio = measured.MinRatio, MaxRatio = measured.MaxRatio, Variable = measured.Variable,
                    Samples = measured.Samples, AgreeingSamples = measured.Joint };
            }
            RunSamples(ffmpeg, samples);
            Result result = Aggregate(samples, false);
            if (!NeedsMoreSamples(result, samples.Count)) return result;

            // Too few usable pictures, weak agreement or possible format changes:
            // look at twice as many other places, at most once.
            List<Sample> more = PlanSamples(bdrom, playlist, true);
            RunSamples(ffmpeg, more);
            samples.AddRange(more);
            return Aggregate(samples, true);
        }

        private static bool NeedsMoreSamples(Result result, int plannedSamples)
        {
            return result == null || result.Variable ||
                result.Samples < Math.Ceiling(plannedSamples * 0.5) ||
                result.AgreeingSamples < Math.Ceiling(result.Samples * 0.75);
        }

        private static void RunSamples(string ffmpeg, List<Sample> samples)
        {
            // Disc reads stay sequential (the image reader is not thread safe),
            // ffmpeg runs in parallel.
            using (SemaphoreSlim slots = new SemaphoreSlim(MaxParallel))
            {
                List<Task> tasks = new List<Task>();
                foreach (Sample sample in samples)
                {
                    lock (ReadLock)
                    {
                        sample.Data = ReadChunk(sample);
                    }
                    if (sample.Data == null || sample.Data.Length == 0) continue;
                    slots.Wait();
                    tasks.Add(Task.Run(() =>
                    {
                        try
                        {
                            if (sample.Format == "mpeg") sample.EdgeVote = DvdFrameDecoder.Measure(ffmpeg, sample.Data, sample.CodedRatio);
                            else RunCropDetect(ffmpeg, sample);
                        }
                        finally { sample.Data = null; slots.Release(); }
                    }));
                }
                Task.WaitAll(tasks.ToArray());
            }
        }

        // first pass: the middle of each of count sections; more: one and three quarters into each
        private static List<Sample> PlanSamples(BDROM bdrom, TSPlaylistFile playlist, bool more)
        {
            List<Sample> samples = new List<Sample>();
            double total = playlist.TotalLength;
            if (total <= 0) return samples;

            int count = (int)Math.Round(total / 240.0);
            if (count < 6) count = 6;
            if (count > 30) count = 30;

            TSVideoStream video = playlist.VideoStreams[0];
            // H.264 discs do not mark every I picture as an entry point, so "key frames only"
            // can leave a sample empty: take every I picture. For VC-1 and MPEG-2, nointra
            // would decode P pictures too, and those are broken after a mid-GOP start.
            string skipFrame = video.StreamType == TSStreamType.AVC_VIDEO ? "nointra" : "nokey";
            double codedRatio = video.AspectRatio == TSAspectRatio.ASPECT_16_9 ? 16.0 / 9 :
                                video.AspectRatio == TSAspectRatio.ASPECT_4_3 ? 4.0 / 3 : 0;

            List<TSStreamClip> clips = playlist.StreamClips.Where(c => c.AngleIndex == 0 && c.Length > 0).ToList();
            for (int i = 0; i < (more ? 2 * count : count); i++)
            {
                double position = more ? (0.5 * i + 0.25) / count : (i + 0.5) / count;
                double t = total * (0.03 + 0.94 * position);
                TSStreamClip clip = clips.FirstOrDefault(c => t >= c.RelativeTimeIn && t < c.RelativeTimeIn + c.Length)
                                    ?? clips.LastOrDefault();
                if (clip == null) break;
                double frac = Math.Max(0, Math.Min(1, (t - clip.RelativeTimeIn) / clip.Length));

                Sample s = new Sample { SkipFrame = skipFrame, CodedRatio = codedRatio };
                if (bdrom.IsDVD)
                {
                    DvdTitle title;
                    if (!bdrom.Dvd.Titles.TryGetValue(playlist.Name, out title)) break;
                    DvdSegment seg = title.Segments.First(x => x.Clip == clip);
                    long sector = seg.FileSector + (long)(frac * seg.SectorCount);
                    long bytesPerSecond = (long)(seg.SectorCount * 2048 / Math.Max(1.0, clip.Length));
                    s.Open = () => bdrom.Dvd.Files.Open(seg.VobName);
                    s.Offset = sector * 2048;
                    s.Length = ChunkLength(bytesPerSecond, 2048);
                    s.Format = "mpeg";
                }
                else
                {
                    TSStreamFile file = clip.StreamFile;
                    if (file == null) continue;
                    long size = file.FileInfo != null ? file.FileInfo.Length : file.DFileInfo.Length;
                    long bytesPerSecond = (long)(size / Math.Max(1.0, clip.Length));
                    if (file.FileInfo != null)
                    {
                        string path = file.FileInfo.FullName;
                        s.Open = () => new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.Read, 1 << 20);
                    }
                    else
                    {
                        DiscUtils.DiscFileInfo dfi = file.DFileInfo;
                        s.Open = () => dfi.OpenRead();
                    }
                    s.Offset = ((long)(frac * size) / 192) * 192;
                    s.Length = ChunkLength(bytesPerSecond, 192);
                    s.Format = "mpegts";
                }
                samples.Add(s);
            }
            return samples;
        }

        // About three seconds of the stream: enough for a few key frames.
        private static int ChunkLength(long bytesPerSecond, int align)
        {
            long len = bytesPerSecond * 3;
            if (len < 2L << 20) len = 2L << 20;
            if (len > 48L << 20) len = 48L << 20;
            return (int)(len / align * align);
        }

        private static byte[] ReadChunk(Sample s)
        {
            try
            {
                using (Stream stream = s.Open())
                {
                    if (s.Offset >= stream.Length) return null;
                    stream.Seek(s.Offset, SeekOrigin.Begin);
                    int len = (int)Math.Min(s.Length, stream.Length - s.Offset);
                    byte[] data = new byte[len];
                    int got = 0;
                    while (got < len)
                    {
                        int n = stream.Read(data, got, len - got);
                        if (n <= 0) break;
                        got += n;
                    }
                    if (got < len) Array.Resize(ref data, got);
                    return data;
                }
            }
            catch
            {
                return null;
            }
        }

        private static readonly Regex StreamLine = new Regex(@"Video: .*?(\d{2,5})x(\d{2,5})(?: \[SAR (\d+):(\d+) DAR (\d+):(\d+)\])?", RegexOptions.Compiled);

        // Luma mean at or below this counts as black (8-bit, same rule and default as ffmpeg's cropdetect).
        private const int BlackLimit = 24;

        private static void RunCropDetect(string ffmpeg, Sample s)
        {
            // ffmpeg only decodes: I pictures only (cheap, and never the grey
            // half-decoded pictures a mid-GOP start gives, VC-1 in particular),
            // converted to 8-bit luma and handed over raw. The bar detection is ours.
            string args = "-hide_banner -nostdin -loglevel info -skip_frame " + s.SkipFrame +
                          " -f " + s.Format + " -i pipe:0 -map 0:v:0 -an -sn -dn" +
                          " -vf format=gray -fps_mode passthrough -c:v rawvideo -f rawvideo pipe:1";

            ProcessStartInfo psi = new ProcessStartInfo(ffmpeg, args)
            {
                UseShellExecute = false,
                CreateNoWindow = true,
                RedirectStandardInput = true,
                RedirectStandardError = true,
                RedirectStandardOutput = true
            };
            StringBuilder err = new StringBuilder();
            MemoryStream frames = new MemoryStream();
            using (Process p = new Process { StartInfo = psi })
            {
                p.ErrorDataReceived += (o, e) => { if (e.Data != null) lock (err) err.AppendLine(e.Data); };
                p.Start();
                p.BeginErrorReadLine();
                Task reader = Task.Run(() => p.StandardOutput.BaseStream.CopyTo(frames));
                try
                {
                    p.StandardInput.BaseStream.Write(s.Data, 0, s.Data.Length);
                    p.StandardInput.Close();
                }
                catch (IOException) { }   // ffmpeg may stop reading early
                if (!p.WaitForExit(120000))
                {
                    try { p.Kill(); } catch { }
                    return;
                }
                reader.Wait(10000);
                p.WaitForExit();
            }

            string log;
            lock (err) log = err.ToString();
            Match stream = StreamLine.Match(log);
            if (!stream.Success) return;
            int w = int.Parse(stream.Groups[1].Value, CultureInfo.InvariantCulture);
            int h = int.Parse(stream.Groups[2].Value, CultureInfo.InvariantCulture);
            s.Sar = 1.0;
            if (stream.Groups[3].Success)
            {
                double num = double.Parse(stream.Groups[3].Value, CultureInfo.InvariantCulture);
                double den = double.Parse(stream.Groups[4].Value, CultureInfo.InvariantCulture);
                if (num > 0 && den > 0) s.Sar = num / den;
            }

            byte[] data = frames.GetBuffer();
            long frameSize = (long)w * h;
            int count = frameSize > 0 ? (int)(frames.Length / frameSize) : 0;
            if (count == 0) return;

            // union of the picture areas of the key frames in this sample
            int x1 = w, x2 = -1, y1 = h, y2 = -1;
            for (int f = 0; f < count; f++)
            {
                long o = f * frameSize;
                int fy1 = 0, fy2 = h - 1, fx1 = 0, fx2 = w - 1;
                while (fy1 < h && RowMean(data, o, w, fy1) <= BlackLimit) fy1++;
                if (fy1 == h) continue;                       // black frame
                while (fy2 > fy1 && RowMean(data, o, w, fy2) <= BlackLimit) fy2--;
                while (fx1 < w && ColumnMean(data, o, w, h, fx1) <= BlackLimit) fx1++;
                while (fx2 > fx1 && ColumnMean(data, o, w, h, fx2) <= BlackLimit) fx2--;
                x1 = Math.Min(x1, fx1); x2 = Math.Max(x2, fx2);
                y1 = Math.Min(y1, fy1); y2 = Math.Max(y2, fy2);
            }
            if (x2 < x1 || y2 < y1) return;

            s.Width = w;
            s.Height = h;
            s.CropW = (x2 - x1 + 1) & ~1;
            s.CropH = (y2 - y1 + 1) & ~1;
        }

        private static double RowMean(byte[] d, long frame, int w, int y)
        {
            long o = frame + (long)y * w, sum = 0;
            for (int x = 0; x < w; x++) sum += d[o + x];
            return (double)sum / w;
        }

        private static double ColumnMean(byte[] d, long frame, int w, int h, int x)
        {
            long o = frame + x, sum = 0;
            for (int y = 0; y < h; y++) sum += d[o + (long)y * w];
            return (double)sum / h;
        }

        // strict: after the second look, at a title without a clear answer
        private static Result Aggregate(List<Sample> samples, bool strict)
        {
            List<Sample> valid = samples.Where(s =>
                s.Width > 0 && s.Height > 0 &&
                s.CropW >= s.Width * 0.25 && s.CropH >= s.Height * 0.25 &&
                s.CropW <= s.Width && s.CropH <= s.Height).ToList();
            if (valid.Count < 3) return null;

            // Cluster equal picture areas (a few pixels of tolerance).
            int tolW = Math.Max(4, valid[0].Width / 160);
            int tolH = Math.Max(4, valid[0].Height / 120);
            List<List<Sample>> clusters = new List<List<Sample>>();
            foreach (Sample s in valid.OrderByDescending(x => x.CropW * x.CropH))
            {
                List<Sample> home = clusters.FirstOrDefault(c =>
                    Math.Abs(c[0].CropW - s.CropW) <= tolW && Math.Abs(c[0].CropH - s.CropH) <= tolH);
                if (home == null) clusters.Add(new List<Sample> { s });
                else home.Add(s);
            }

            // Most frequent area wins; dark scenes give scattered smaller areas.
            List<Sample> main = clusters
                .OrderByDescending(c => c.Count)
                .ThenByDescending(c => c[0].CropW * c[0].CropH)
                .First();
            if (main.Count < 2) return null;
            // A film fills the width or the height; a small lit area in the dark is no picture.
            if (strict && (main.Count < 3 ||
                (main[0].CropW < main[0].Width * 0.9 && main[0].CropH < main[0].Height * 0.9))) return null;

            int w = Median(main.Select(x => x.CropW));
            int h = Median(main.Select(x => x.CropH));

            Result r = new Result
            {
                Width = w,
                Height = h,
                Ratio = main[0].RatioOf(w, h),
                Samples = valid.Count,
                AgreeingSamples = main.Count
            };
            r.MinRatio = r.MaxRatio = r.Ratio;

            // Other picture shapes that make up a real share of the film (IMAX scenes ...)
            foreach (List<Sample> c in clusters)
            {
                if (c == main || c.Count < Math.Max(2, valid.Count * 0.2)) continue;
                double ratio = c[0].RatioOf(Median(c.Select(x => x.CropW)), Median(c.Select(x => x.CropH)));
                if (Math.Abs(ratio - r.Ratio) < 0.05) continue;
                r.Variable = true;
                r.MinRatio = Math.Min(r.MinRatio, ratio);
                r.MaxRatio = Math.Max(r.MaxRatio, ratio);
            }
            return r;
        }

        private static int Median(IEnumerable<int> values)
        {
            List<int> v = values.OrderBy(x => x).ToList();
            return v[v.Count / 2];
        }
    }
}
