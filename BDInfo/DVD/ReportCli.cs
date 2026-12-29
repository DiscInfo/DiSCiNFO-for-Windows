//============================================================================
// DiSCiNFO - headless report mode
// Licensed under the GNU Lesser General Public License 2.1 (see license.txt)
//=============================================================================

using System;
using System.Collections.Generic;
using System.IO;
using System.Text;

namespace BDInfo
{
    /// <summary>
    /// DiSCiNFO.exe --report &lt;disc path or ISO&gt; [--output file] [--playlist NAME] [--all] [--no-visible-ar]
    /// Scans like the GUI (bitrate scan of the selected playlists) and writes the same report.
    /// Without --playlist / --all the longest playlist (main title) is reported.
    /// </summary>
    public static class ReportCli
    {
        private const string Usage =
            "Usage: DiSCiNFO --report <BDMV/VIDEO_TS folder, disc root or ISO> [options]\r\n" +
            "  -o, --output <file>    write the report to a file (default: standard output)\r\n" +
            "  -p, --playlist <name>  report this playlist / DVD title (can be repeated)\r\n" +
            "  -a, --all              report every playlist / title\r\n" +
            "      --no-visible-ar    do not measure the visible aspect ratio\r\n";

        public static int Run(string[] args)
        {
            string path = null, output = null;
            bool all = false;
            List<string> names = new List<string>();
            for (int i = 1; i < args.Length; i++)
            {
                switch (args[i])
                {
                    case "-o": case "--output": output = ++i < args.Length ? args[i] : null; break;
                    case "-p": case "--playlist": if (++i < args.Length) names.Add(args[i]); break;
                    case "-a": case "--all": all = true; break;
                    case "--no-visible-ar": BDInfoSettings.DetectVisibleAspectRatio = false; break;
                    default: path = args[i]; break;
                }
            }
            if (args[0] == "--help" || args[0] == "-h" || path == null)
            {
                Console.Error.Write(Usage);
                return args[0] == "--help" || args[0] == "-h" ? 0 : 2;
            }

            BDROM bdrom = null;
            try
            {
                bdrom = new BDROM(path);
                bdrom.Scan();

                List<TSPlaylistFile> sorted = new List<TSPlaylistFile>();
                foreach (TSPlaylistFile p in bdrom.PlaylistFiles.Values)
                    if (p.IsValid) sorted.Add(p);
                sorted.Sort(FormMain.ComparePlaylistFiles);

                List<TSPlaylistFile> selected = new List<TSPlaylistFile>();
                if (all) selected.AddRange(sorted);
                foreach (string name in names)
                {
                    string key = name.ToUpperInvariant();
                    if (!bdrom.PlaylistFiles.ContainsKey(key)) key = name;
                    if (!bdrom.PlaylistFiles.ContainsKey(key))
                        throw new Exception("Playlist not found: " + name);
                    selected.Add(bdrom.PlaylistFiles[key]);
                }
                if (selected.Count == 0)
                {
                    if (sorted.Count == 0) throw new Exception("No playlists found.");
                    selected.Add(sorted[0]);
                }

                ScanBDROMResult result = new ScanBDROMResult();
                if (bdrom.IsDVD) ScanDvd(bdrom, selected, result);
                else ScanBluRay(bdrom, selected, result);
                result.ScanException = null;

                string report;
                using (FormReport form = new FormReport())
                {
                    form.Generate(bdrom, selected, result);
                    report = form.ReportText;
                }

                if (output != null) File.WriteAllText(output, report, new UTF8Encoding(false));
                else Console.Out.Write(report);
                if (result.FileExceptions.Count > 0)
                {
                    Console.Error.WriteLine("Error: One or more titles or stream files failed to scan. See warnings in the report.");
                    return 1;
                }
                return 0;
            }
            catch (Exception ex)
            {
                Console.Error.WriteLine("Error: " + ex.Message);
                return 1;
            }
            finally
            {
                if (bdrom != null && bdrom.IsImage) bdrom.CloseDiscImage();
            }
        }

        private static void ScanDvd(BDROM bdrom, List<TSPlaylistFile> playlists, ScanBDROMResult result)
        {
            foreach (TSPlaylistFile playlist in playlists)
            {
                try
                {
                    new DVD.DvdTitleScanner(bdrom.Dvd, bdrom.Dvd.Titles[playlist.Name]).Scan(null);
                }
                catch (Exception ex)
                {
                    result.FileExceptions[playlist.Name] = ex;
                }
            }
        }

        private static void ScanBluRay(BDROM bdrom, List<TSPlaylistFile> playlists, ScanBDROMResult result)
        {
            List<TSStreamFile> streamFiles = new List<TSStreamFile>();
            foreach (TSPlaylistFile playlist in playlists)
                foreach (TSStreamClip clip in playlist.StreamClips)
                    if (clip.StreamFile != null && !streamFiles.Contains(clip.StreamFile))
                        streamFiles.Add(clip.StreamFile);

            Dictionary<string, List<TSPlaylistFile>> map = new Dictionary<string, List<TSPlaylistFile>>();
            foreach (TSStreamFile streamFile in streamFiles)
            {
                map[streamFile.Name] = new List<TSPlaylistFile>();
                foreach (TSPlaylistFile playlist in bdrom.PlaylistFiles.Values)
                {
                    playlist.ClearBitrates();
                    foreach (TSStreamClip clip in playlist.StreamClips)
                        if (clip.Name == streamFile.Name && !map[streamFile.Name].Contains(playlist))
                            map[streamFile.Name].Add(playlist);
                }
            }

            foreach (TSStreamFile streamFile in streamFiles)
            {
                try { streamFile.Scan(map[streamFile.Name], true); }
                catch (Exception ex) { result.FileExceptions[streamFile.Name] = ex; }
            }

            // caption counts and subtitle sizes, as FormMain.UpdateSubtitleChapterCount does
            foreach (TSPlaylistFile playlist in playlists)
            {
                foreach (TSStream stream in playlist.Streams.Values)
                {
                    if (!stream.IsGraphicsStream) continue;
                    ((TSGraphicsStream)stream).ForcedCaptions = 0;
                    ((TSGraphicsStream)stream).Captions = 0;
                }
                foreach (TSStreamClip clip in playlist.StreamClips)
                {
                    if (clip.StreamFile == null) continue;
                    foreach (TSStream stream in clip.StreamFile.Streams.Values)
                    {
                        if (!stream.IsGraphicsStream || !playlist.Streams.ContainsKey(stream.PID)) continue;
                        TSGraphicsStream pl = (TSGraphicsStream)playlist.Streams[stream.PID];
                        TSGraphicsStream cs = (TSGraphicsStream)stream;
                        pl.ForcedCaptions += cs.ForcedCaptions;
                        pl.Captions += cs.Captions;
                        if (pl.Width == 0 && cs.Width > 0) pl.Width = cs.Width;
                        if (pl.Height == 0 && cs.Height > 0) pl.Height = cs.Height;
                    }
                }
            }
        }
    }
}
