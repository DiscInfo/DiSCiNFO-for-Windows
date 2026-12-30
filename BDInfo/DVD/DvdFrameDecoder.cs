// Copyright © 2026 DiSCiNFO contributors. LGPL-2.1-or-later.
using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Text;
using System.Text.RegularExpressions;
using System.Threading.Tasks;

namespace BDInfo.DVD
{
    internal static class DvdFrameDecoder
    {
        internal static string Find()
        {
            string root = AppDomain.CurrentDomain.BaseDirectory;
            return new[] { Path.Combine(root, "ffmpeg", "frame_decode.exe"),
                Path.Combine(root, "ffmpeg", "frame_decode") }.FirstOrDefault(File.Exists);
        }
        internal static PairedEdges.Vote Measure(string executable, byte[] data, double coded)
        {
            var first = Decode(executable, data, "nokey");
            if (first == null) return null;
            // Some field-coded I pictures need neighbouring P/B pictures to become
            // complete. Retry the same bounded region, retaining original indices.
            if (first.Count == 0 || first.Any(p => p.Suspect))
            {
                var full = Decode(executable, data, "default");
                return full == null ? null : PairedEdges.Sample(PairedEdges.RetainFullDecode(full), coded);
            }
            return PairedEdges.Sample(first, coded);
        }
        private static List<PairedEdges.Picture> Decode(string executable, byte[] data, string mode)
        {
            if (string.IsNullOrEmpty(executable)) return null;
            using (var p = new Process { StartInfo = new ProcessStartInfo(executable, mode) {
                UseShellExecute = false, CreateNoWindow = true, RedirectStandardInput = true,
                RedirectStandardOutput = true, RedirectStandardError = true } })
            {
                try
                {
                    p.Start();
                    // Consume all three pipes concurrently. The timeout includes input
                    // writing; an unresponsive decoder cannot block the report forever.
                    Task stderr = Task.Run(() => { var b = new char[4096]; while (p.StandardError.Read(b, 0, b.Length) > 0) { } });
                    Task writer = Task.Run(() => {
                        try { p.StandardInput.BaseStream.Write(data, 0, data.Length); }
                        catch (IOException) { /* Decoder may reach its frame cap first. */ }
                        finally { p.StandardInput.Close(); }
                    });
                    Task<List<PairedEdges.Picture>> reader = Task.Run(() => ReadRecords(p.StandardOutput.BaseStream));
                    if (!Task.WaitAll(new Task[] { writer, reader, stderr }, 120000) || !p.WaitForExit(1000))
                        throw new IOException("DVD frame decoder timed out");
                    return p.ExitCode == 0 ? reader.Result : null;
                }
                catch (Exception e)
                {
                    Trace.WriteLine("DVD aspect measurement unavailable: " + e.GetType().Name);
                    return null;
                }
                finally
                {
                    try { if (!p.HasExited) { p.Kill(); p.WaitForExit(5000); } } catch (InvalidOperationException) { }
                }
            }
        }
        // Small, deliberately strict protocol parser. This avoids mixing a buffered
        // text reader with raw binary data and bounds allocation before reading pixels.
        private static readonly Regex Record = new Regex("^\\{(?:\"[a-z_]+\":(?:[0-9]+|true|false),?)+\\}$");
        private static readonly Regex Field = new Regex("\"([a-z_]+)\":([0-9]+|true|false)");
        private static Dictionary<string, string> Header(Stream stream)
        {
            var line = new StringBuilder();
            for (int i = 0; i <= 4096; i++)
            {
                int b = stream.ReadByte();
                if (b == 10)
                {
                    string text = line.ToString();
                    if (!Record.IsMatch(text)) throw new InvalidDataException("Invalid frame header");
                    var fields = new Dictionary<string, string>();
                    foreach (Match m in Field.Matches(text)) fields.Add(m.Groups[1].Value, m.Groups[2].Value);
                    return fields;
                }
                if (b < 32 || b > 126) throw new InvalidDataException("Truncated frame header");
                line.Append((char)b);
            }
            throw new InvalidDataException("Oversized frame header");
        }
        private static int Number(Dictionary<string, string> h, string key)
        { return int.Parse(h[key], NumberStyles.None, CultureInfo.InvariantCulture); }
        internal static List<PairedEdges.Picture> ReadRecords(Stream stream)
        {
            var pictures = new List<PairedEdges.Picture>();
            int count = 0, width = 0, height = 0; double sar = 0;
            while (true)
            {
                var h = Header(stream);
                if (h.ContainsKey("end"))
                {
                    if (h["end"] != "true" || Number(h, "protocol") != 1 || Number(h, "decoded") != count ||
                        stream.ReadByte() != -1) throw new InvalidDataException("Incomplete decoder result");
                    return pictures;
                }
                int index = Number(h, "index"), w = Number(h, "w"), y = Number(h, "h");
                int sn = Number(h, "sar_num"), sd = Number(h, "sar_den"), bytes = Number(h, "bytes");
                if (index != count++ || count > 180 || w < 16 || w > 4096 || y < 16 || y > 2160 || sn <= 0 || sd <= 0)
                    throw new InvalidDataException("Invalid decoder geometry");
                double currentSar = (double)sn / sd;
                if (width != 0 && (width != w || height != y || sar != currentSar)) throw new InvalidDataException("Changing decoder geometry");
                width = w; height = y; sar = currentSar;
                bool bad = (Number(h, "flags") & 5) != 0 || Number(h, "decode_error_flags") != 0;
                if (bytes != (bad ? 0 : w * y)) throw new InvalidDataException("Invalid decoder payload");
                if (bad) continue;
                var pixels = new byte[bytes];
                for (int offset = 0; offset < bytes;)
                {
                    int n = stream.Read(pixels, offset, bytes - offset);
                    if (n == 0) throw new EndOfStreamException();
                    offset += n;
                }
                pictures.Add(PairedEdges.Profile(pixels, w, y, index, sar));
            }
        }
    }
}
