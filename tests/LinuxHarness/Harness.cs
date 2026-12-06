using System;
using System.Globalization;
using System.Linq;
using System.Text;

namespace BDInfo
{
    public static class BDInfoSettings
    {
        public static bool DetectVisibleAspectRatio = true;
        public static bool EnableSSIF = false;
        public static bool ExtendedStreamDiagnostics = false;
        public static bool FilterLoopingPlaylists = true;
        public static bool FilterShortPlaylists = true;
        public static int FilterShortPlaylistsValue = 20;
        public static bool KeepStreamOrder = true;
        public static bool MainFormHRSizeFormat = false;
    }

    public static class Harness
    {
        public static int Main(string[] args)
        {
            Encoding.RegisterProvider(CodePagesEncodingProvider.Instance);
            BDROM bd = new BDROM(args[0]);
            bd.Scan();
            Console.WriteLine($"IsDVD={bd.IsDVD} Label={bd.VolumeLabel} Size={bd.Size:N0} 50Hz={bd.Is50Hz} Layer={(bd.IsDVD ? bd.DvdLayerType : "")}");
            var pls = bd.PlaylistFiles.Values.Where(p => p.IsValid).OrderByDescending(p => p.TotalLength).ToList();
            foreach (var p in pls)
                Console.WriteLine($"  {p.Name,-22} {TimeSpan.FromSeconds(p.TotalLength):hh\\:mm\\:ss\\.fff} chapters={p.Chapters.Count} clips={p.StreamClips.Count} size={p.FileSize:N0}");
            if (args.Length > 1 && args[1] == "--list") return 0;

            var main = args.Length > 1 ? bd.PlaylistFiles[args[1]] : pls[0];
            var t0 = DateTime.Now;
            if (bd.IsDVD) new DVD.DvdTitleScanner(bd.Dvd, bd.Dvd.Titles[main.Name]).Scan(null);
            Console.WriteLine($"\nSCAN {main.Name} in {(DateTime.Now - t0).TotalSeconds:F1}s");
            Console.WriteLine($"Length {TimeSpan.FromSeconds(main.TotalLength):hh\\:mm\\:ss\\.fff}  Size {main.TotalSize:N0}  Total {main.TotalBitRate / 1000.0:F0} kbps");
            foreach (var s in main.SortedStreams)
                Console.WriteLine($"  {s.CodecName,-24} {s.LanguageName,-12} {Math.Round(s.BitRate / 1000.0),6} kbps  {s.Description}");
            foreach (var c in main.StreamClips)
                Console.WriteLine($"  FILE {c.DisplayName,-14} in {c.RelativeTimeIn,9:F3} len {c.Length,9:F3} size {c.PacketSize,14:N0} {Math.Round(c.PacketBitRate / 1000.0),6} kbps diag={c.StreamFile?.StreamDiagnostics.Values.Sum(l => l.Count)} timeIn={c.TimeIn:F3}");
            Console.WriteLine("  Chapters: " + string.Join(" ", main.Chapters.Select(x => TimeSpan.FromSeconds(x).ToString(@"h\:mm\:ss"))));
            if (Environment.GetEnvironmentVariable("AR") == "1")
                Console.WriteLine("  Visible AR: " + DVD.VisibleAspectRatio.Get(bd, main));
            return 0;
        }
    }
}
