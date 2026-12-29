//============================================================================
// DiSCiNFO - DVD-Video support for BDInfo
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
using System.Globalization;
using System.IO;

namespace BDInfo.DVD
{
    /// <summary>A contiguous run of sectors of one title inside one VOB file.</summary>
    public class DvdSegment
    {
        public string VobName;
        public long FileSector;     // first sector inside the VOB file
        public long SectorCount;
        public TSStreamClip Clip;
    }

    /// <summary>What the scanner needs to know about one DVD title (= one BDInfo playlist).</summary>
    public class DvdTitle
    {
        public int Number;
        public int Vts;
        public int Angles;
        public DvdVtsIfo Ifo;
        public List<DvdSegment> Segments = new List<DvdSegment>();
        public TSPlaylistFile Playlist;
        public long TotalBytes
        {
            get
            {
                long b = 0;
                foreach (DvdSegment s in Segments) b += s.SectorCount * 2048;
                return b;
            }
        }
    }

    /// <summary>
    /// Maps a DVD-Video disc onto BDInfo's data model: every title becomes a
    /// playlist, every run of the title through a VOB file becomes a stream clip.
    /// </summary>
    public class DvdDisc
    {
        public const ushort VideoPid = 0xE0;

        public DvdFileSystem Files;
        public DvdVmgIfo Vmg;
        public Dictionary<int, DvdVtsIfo> TitleSets = new Dictionary<int, DvdVtsIfo>();
        public Dictionary<string, DvdTitle> Titles = new Dictionary<string, DvdTitle>();
        public bool IsPal;

        public DvdDisc(DvdFileSystem files)
        {
            Files = files;
        }

        public static string PlaylistName(int title, int vts) =>
            string.Format(CultureInfo.InvariantCulture, "TITLE {0:D2} (VTS_{1:D2})", title, vts);

        public void Scan(BDROM bdrom)
        {
            Vmg = DvdVmgIfo.Parse(Files.ReadAll("VIDEO_TS.IFO"));

            foreach (DvdTitleEntry entry in Vmg.Titles)
            {
                DvdVtsIfo ifo = GetTitleSet(entry.Vts);
                if (ifo == null || entry.VtsTitle < 1 || entry.VtsTitle > ifo.Titles.Count) continue;

                DvdTitle title = BuildTitle(bdrom, entry, ifo);
                if (title == null) continue;

                Titles[title.Playlist.Name] = title;
                bdrom.PlaylistFiles[title.Playlist.Name] = title.Playlist;
                if (ifo.Video.IsPal) IsPal = true;
            }
        }

        private DvdVtsIfo GetTitleSet(int vts)
        {
            if (TitleSets.ContainsKey(vts)) return TitleSets[vts];
            DvdVtsIfo ifo = null;
            string name = string.Format(CultureInfo.InvariantCulture, "VTS_{0:D2}_0.IFO", vts);
            try
            {
                if (Files.Exists(name)) ifo = DvdVtsIfo.Parse(vts, Files.ReadAll(name));
            }
            catch { ifo = null; }
            TitleSets[vts] = ifo;
            return ifo;
        }

        private DvdTitle BuildTitle(BDROM bdrom, DvdTitleEntry entry, DvdVtsIfo ifo)
        {
            List<DvdPtt> ptts = ifo.Titles[entry.VtsTitle - 1];
            if (ptts.Count == 0) return null;

            // PGCs in the order the chapters reach them.
            List<int> pgcOrder = new List<int>();
            foreach (DvdPtt ptt in ptts)
                if (ptt.Pgcn >= 1 && ptt.Pgcn <= ifo.Pgcs.Count && !pgcOrder.Contains(ptt.Pgcn))
                    pgcOrder.Add(ptt.Pgcn);
            if (pgcOrder.Count == 0) return null;

            DvdTitle title = new DvdTitle
            {
                Number = entry.Number,
                Vts = entry.Vts,
                Angles = entry.Angles,
                Ifo = ifo
            };
            TSPlaylistFile playlist = new TSPlaylistFile(bdrom, PlaylistName(entry.Number, entry.Vts));
            title.Playlist = playlist;

            // VOB files of the title set and their first sector in the VOB set.
            List<string> vobs = Files.GetTitleVobs(entry.Vts);
            List<long> vobFirstSector = new List<long>();
            List<long> vobSectors = new List<long>();
            long sum = 0;
            foreach (string vob in vobs)
            {
                long bytes = Files.GetLength(vob);
                if (bytes == 0 || bytes % 2048 != 0)
                    throw new InvalidDataException("Incomplete DVD copy: " + vob +
                        " is empty or ends inside a 2048-byte sector. Copy the complete VIDEO_TS folder again.");
                long sectors = bytes / 2048;
                vobFirstSector.Add(sum);
                vobSectors.Add(sectors);
                sum += sectors;
            }

            double pgcOffset = 0;
            DvdSegment current = null;
            double currentStart = 0;
            double timeline = 0;
            foreach (int pgcn in pgcOrder)
            {
                DvdPgc pgc = ifo.Pgcs[pgcn - 1];
                List<int> played = pgc.PlayedCellIndexes();

                // Cell start times inside this PGC (played cells only).
                Dictionary<int, double> cellStart = new Dictionary<int, double>();
                double t = 0;
                foreach (int ci in played)
                {
                    cellStart[ci] = t;
                    t += pgc.Cells[ci].Seconds;
                }

                foreach (DvdPtt ptt in ptts)
                {
                    if (ptt.Pgcn != pgcn || ptt.Pgn < 1 || ptt.Pgn > pgc.ProgramEntryCells.Count) continue;
                    int entryCell = pgc.ProgramEntryCells[ptt.Pgn - 1] - 1;
                    double start = 0;
                    foreach (int ci in played)
                    {
                        if (ci >= entryCell) { start = cellStart[ci]; break; }
                        start = cellStart[ci] + pgc.Cells[ci].Seconds;
                    }
                    playlist.Chapters.Add(pgcOffset + start);
                }

                foreach (int ci in played)
                {
                    DvdCell cell = pgc.Cells[ci];
                    long first = cell.FirstSector, last = cell.LastSector;
                    if (last < first) continue;
                    double secondsPerSector = cell.Seconds / (last - first + 1);

                    long sector = first;
                    while (sector <= last)
                    {
                        int fi = vobFirstSector.Count - 1;
                        while (fi > 0 && vobFirstSector[fi] > sector) fi--;
                        if (fi < 0 || sector >= vobFirstSector[fi] + vobSectors[fi])
                            throw new InvalidDataException(string.Format(CultureInfo.InvariantCulture,
                                "Incomplete DVD copy: {0} references sector {1}, beyond the available VOB data. " +
                                "Copy the complete VIDEO_TS folder again.", playlist.Name, sector));

                        long inFile = sector - vobFirstSector[fi];
                        long count = Math.Min(last - sector + 1, vobSectors[fi] - inFile);

                        if (current != null && current.VobName == vobs[fi] &&
                            current.FileSector + current.SectorCount == inFile)
                        {
                            current.SectorCount += count;
                        }
                        else
                        {
                            if (current != null) CloseSegment(title, current, currentStart, timeline);
                            current = new DvdSegment { VobName = vobs[fi], FileSector = inFile, SectorCount = count };
                            currentStart = timeline;
                        }
                        timeline += count * secondsPerSector;
                        sector += count;
                    }
                }
                pgcOffset += t;
            }
            if (current != null) CloseSegment(title, current, currentStart, timeline);
            if (title.Segments.Count == 0) return null;

            // Merge chapters that collapsed to the same time and keep them sorted.
            playlist.Chapters.Sort();
            for (int i = playlist.Chapters.Count - 1; i > 0; i--)
                if (Math.Abs(playlist.Chapters[i] - playlist.Chapters[i - 1]) < 0.001)
                    playlist.Chapters.RemoveAt(i);
            if (playlist.Chapters.Count == 0) playlist.Chapters.Add(0);

            AddStreams(title, ifo, ifo.Pgcs[pgcOrder[0] - 1]);
            playlist.AngleCount = 0;
            playlist.IsInitialized = true;
            return title;
        }

        private static void CloseSegment(DvdTitle title, DvdSegment seg, double start, double end)
        {
            TSStreamFile file = new TSStreamFile(seg.VobName);
            TSStreamClip clip = new TSStreamClip(null, null)
            {
                Name = seg.VobName,
                StreamFile = file,
                FileSize = (ulong)(seg.SectorCount * 2048),
                TimeIn = start,
                TimeOut = end,
                RelativeTimeIn = start,
                RelativeTimeOut = end,
                Length = end - start,
                RelativeLength = end - start
            };
            file.Length = clip.Length;
            seg.Clip = clip;
            title.Segments.Add(seg);
            title.Playlist.StreamClips.Add(clip);
        }

        private static void AddStreams(DvdTitle title, DvdVtsIfo ifo, DvdPgc pgc)
        {
            TSPlaylistFile playlist = title.Playlist;

            TSVideoStream video = new TSVideoStream
            {
                PID = VideoPid,
                StreamType = ifo.Video.MpegVersion == 0 ? TSStreamType.MPEG1_VIDEO : TSStreamType.MPEG2_VIDEO,
                IsVBR = true,
                IsInitialized = false,
                AspectRatio = ifo.Video.Is16x9 ? TSAspectRatio.ASPECT_16_9 : TSAspectRatio.ASPECT_4_3,
            };
            video.VideoFormat = ifo.Video.IsPal ? TSVideoFormat.VIDEOFORMAT_576i : TSVideoFormat.VIDEOFORMAT_480i;
            video.FrameRate = ifo.Video.IsPal ? TSFrameRate.FRAMERATE_25 : TSFrameRate.FRAMERATE_29_97;
            video.Width = ifo.Video.Width;
            video.Height = ifo.Video.Height;
            AddStream(playlist, video);

            for (int i = 0; i < ifo.Audio.Count && i < 8; i++)
            {
                ushort control = pgc.AudioControl[i];
                if ((control & 0x8000) == 0) continue;
                int streamNumber = (control >> 8) & 7;
                DvdAudioAttributes a = ifo.Audio[i];

                TSAudioStream audio = new TSAudioStream { IsInitialized = false, SampleRate = a.SampleRate };
                switch (a.Format)
                {
                    case 0:
                        audio.StreamType = TSStreamType.AC3_AUDIO;
                        audio.PID = (ushort)(0x80 + streamNumber);
                        break;
                    case 6:
                        audio.StreamType = TSStreamType.DTS_AUDIO;
                        audio.PID = (ushort)(0x88 + streamNumber);
                        break;
                    case 4:
                        audio.StreamType = TSStreamType.LPCM_AUDIO;
                        audio.PID = (ushort)(0xA0 + streamNumber);
                        audio.BitDepth = a.Quantization == 2 ? 24 : a.Quantization == 1 ? 20 : 16;
                        audio.BitRate = (long)a.Channels * a.SampleRate * audio.BitDepth;
                        audio.IsInitialized = true;
                        break;
                    case 2:
                    case 3:
                        audio.StreamType = a.Format == 2 ? TSStreamType.MPEG1_AUDIO : TSStreamType.MPEG2_AUDIO;
                        audio.PID = (ushort)(0xC0 + streamNumber);
                        audio.ExtendedData = "MPEG Audio";
                        break;
                    default:
                        continue;
                }
                audio.ChannelCount = a.Channels >= 6 ? a.Channels - 1 : a.Channels;
                audio.LFE = a.Channels >= 6 ? 1 : 0;
                audio.LanguageCode = DvdLanguage.ToBDInfoCode(a.HasLanguage, a.Language);
                if (!playlist.Streams.ContainsKey(audio.PID)) AddStream(playlist, audio);
            }

            for (int i = 0; i < ifo.Subpictures.Count && i < 32; i++)
            {
                uint control = pgc.SubpictureControl[i];
                if ((control & 0x80000000) == 0) continue;
                int streamNumber = ifo.Video.Is16x9 ? (int)((control >> 16) & 0x1F) : (int)((control >> 24) & 0x1F);
                DvdSubpictureAttributes s = ifo.Subpictures[i];

                TSGraphicsStream sub = new TSGraphicsStream
                {
                    PID = (ushort)(0x20 + streamNumber),
                    StreamType = TSStreamType.DVD_SUBTITLE,
                    IsInitialized = true
                };
                sub.LanguageCode = DvdLanguage.ToBDInfoCode(s.HasLanguage, s.Language);
                if (!playlist.Streams.ContainsKey(sub.PID)) AddStream(playlist, sub);
            }
        }

        private static void AddStream(TSPlaylistFile playlist, TSStream stream)
        {
            playlist.Streams[stream.PID] = stream;
            playlist.PlaylistStreams[stream.PID] = stream;
            playlist.SortedStreams.Add(stream);
            if (stream is TSVideoStream) playlist.VideoStreams.Add((TSVideoStream)stream);
            else if (stream is TSAudioStream) playlist.AudioStreams.Add((TSAudioStream)stream);
            else if (stream is TSGraphicsStream) playlist.GraphicsStreams.Add((TSGraphicsStream)stream);
        }
    }
}
