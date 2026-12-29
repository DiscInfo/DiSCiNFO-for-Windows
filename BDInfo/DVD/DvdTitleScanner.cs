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
using System.IO;

namespace BDInfo.DVD
{
    /// <summary>
    /// Reads the VOB sectors of one DVD title (program stream, 2048-byte packs)
    /// and fills the BDInfo stream objects of its playlist: payload sizes and
    /// bitrates per stream, per-frame diagnostics for the chapter table, the
    /// real scan type and frame rate of the video, audio codec details and
    /// subtitle caption counts.
    /// </summary>
    public class DvdTitleScanner
    {
        private const int SectorSize = 2048;
        private const int ReadSectors = 512;

        private readonly DvdDisc _disc;
        private readonly DvdTitle _title;
        private readonly TSPlaylistFile _playlist;
        private readonly TSStreamBuffer _codecBuffer = new TSStreamBuffer();

        /// <summary>Bytes of the title read so far (for progress display).</summary>
        public long BytesDone;

        // segment being scanned
        private DvdSegment _segment;
        private List<TSStreamDiagnostics> _diag;

        // MPEG video elementary stream state
        private uint _parse = 0xFFFFFFFF;
        private int _hdrKind;               // 1 picture, 2 sequence, 3 extension
        private int _hdrNeed;
        private readonly byte[] _hdr = new byte[8];
        private int _hdrLen;
        private TSStreamDiagnostics _frame;
        private bool _frameIsSecondField;
        private int _lastPictureStructure = 3;
        private ulong _frameBytes;
        private double _timeline;
        private double _frameDuration;
        private int _frameRateCode;
        private int _profileLevel = -1;
        private bool _progressiveSequence;
        private long _frames, _progressiveFrames, _rffFrames;
        private bool _pictureOpen;

        // sub-picture units being assembled, per PID
        private readonly Dictionary<ushort, MemoryStream> _spu = new Dictionary<ushort, MemoryStream>();
        private readonly Dictionary<ushort, int> _spuSize = new Dictionary<ushort, int>();

        public DvdTitleScanner(DvdDisc disc, DvdTitle title)
        {
            _disc = disc;
            _title = title;
            _playlist = title.Playlist;
        }

        public void Scan(Func<bool> isCancelled)
        {
            _playlist.ClearBitrates();
            foreach (TSStream s in _playlist.SortedStreams)
            {
                if (s is TSGraphicsStream g) { g.Captions = 0; g.ForcedCaptions = 0; }
            }

            TSVideoStream video = _playlist.VideoStreams.Count > 0 ? _playlist.VideoStreams[0] : null;
            _frameDuration = video != null && video.FrameRateEnumerator > 0
                ? (double)video.FrameRateDenominator / video.FrameRateEnumerator
                : 1.0 / 25;

            byte[] buffer = new byte[SectorSize * ReadSectors];
            Dictionary<string, Stream> open = new Dictionary<string, Stream>();
            try
            {
                foreach (DvdSegment segment in _title.Segments)
                {
                    _segment = segment;
                    TSStreamFile file = segment.Clip.StreamFile;
                    file.Streams.Clear();
                    file.StreamDiagnostics.Clear();
                    _diag = new List<TSStreamDiagnostics>();
                    file.StreamDiagnostics[DvdDisc.VideoPid] = _diag;
                    segment.Clip.PayloadBytes = 0;
                    segment.Clip.PacketCount = 0;
                    segment.Clip.SectorBytes = 0;

                    Stream vob;
                    if (!open.TryGetValue(segment.VobName, out vob))
                    {
                        vob = _disc.Files.Open(segment.VobName);
                        open[segment.VobName] = vob;
                    }
                    vob.Seek(segment.FileSector * SectorSize, SeekOrigin.Begin);

                    long left = segment.SectorCount;
                    while (left > 0)
                    {
                        if (isCancelled != null && isCancelled()) return;

                        int want = (int)Math.Min(left, ReadSectors) * SectorSize;
                        int got = 0;
                        while (got < want)
                        {
                            int n = vob.Read(buffer, got, want - got);
                            if (n <= 0) break;
                            got += n;
                        }
                        if (got != want)
                            throw new EndOfStreamException("Incomplete DVD copy: " + segment.VobName +
                                " ended before all sectors referenced by the title could be read. " +
                                "Copy the complete VIDEO_TS folder again.");
                        int sectors = got / SectorSize;

                        for (int s = 0; s < sectors; s++)
                        {
                            ParsePack(buffer, s * SectorSize);
                        }
                        segment.Clip.SectorBytes += (ulong)(sectors * SectorSize);
                        file.Size += sectors * SectorSize;
                        BytesDone += sectors * SectorSize;
                        left -= sectors;
                    }

                    CloseFrame();
                    if (_diag.Count > 0) segment.Clip.TimeIn = _diag[0].Marker;
                    segment.Clip.TimeOut = segment.Clip.TimeIn + segment.Clip.Length;
                    segment.Clip.PacketSeconds = segment.Clip.Length;
                    file.Length = segment.Clip.Length;
                }
            }
            finally
            {
                foreach (Stream s in open.Values) s.Dispose();
            }

            Finish(video);
        }

        private void ParsePack(byte[] b, int p)
        {
            int end = p + SectorSize;
            if (b[p] != 0 || b[p + 1] != 0 || b[p + 2] != 1 || b[p + 3] != 0xBA) return;
            _segment.Clip.PacketCount++;

            int pos;
            if ((b[p + 4] & 0xC0) == 0x40) pos = p + 14 + (b[p + 13] & 7);   // MPEG-2 pack header
            else pos = p + 12;                                                   // MPEG-1 pack header

            while (pos + 6 <= end)
            {
                if (b[pos] != 0 || b[pos + 1] != 0 || b[pos + 2] != 1) return;
                byte sid = b[pos + 3];
                int len = (b[pos + 4] << 8) | b[pos + 5];
                int next = pos + 6 + len;
                if (next > end) next = end;

                if (sid == 0xBB || sid == 0xBE || sid == 0xBF || sid < 0xBA)
                {
                    pos = next;
                    continue;
                }

                int payload;
                bool hasPts;
                if ((b[pos + 6] & 0xC0) == 0x80)
                {
                    hasPts = (b[pos + 7] & 0x80) != 0;
                    payload = pos + 9 + b[pos + 8];
                }
                else
                {
                    // MPEG-1 style PES header: stuffing, optional STD buffer, PTS/DTS
                    int q = pos + 6;
                    while (q < next && b[q] == 0xFF) q++;
                    if (q < next && (b[q] & 0xC0) == 0x40) q += 2;
                    hasPts = q < next && (b[q] & 0xE0) == 0x20;
                    if (q < next && (b[q] & 0xF0) == 0x20) q += 5;
                    else if (q < next && (b[q] & 0xF0) == 0x30) q += 10;
                    else q += 1;
                    payload = q;
                }
                if (payload > next) { pos = next; continue; }

                if (sid >= 0xE0 && sid <= 0xEF)
                {
                    if (sid == 0xE0) Video(b, payload, next - payload);
                }
                else if (sid >= 0xC0 && sid <= 0xDF)
                {
                    Audio(sid, b, payload, next - payload, payload);
                }
                else if (sid == 0xBD && payload < next)
                {
                    byte sub = b[payload];
                    if (sub >= 0x20 && sub <= 0x3F)
                        Subpicture(sub, b, payload + 1, next - payload - 1, hasPts);
                    else if (sub >= 0x80 && sub <= 0x8F && payload + 4 <= next)
                    {
                        int pointer = (b[payload + 2] << 8) | b[payload + 3];
                        int frame = payload + 3 + pointer;
                        Audio(sub, b, payload + 4, next - payload - 4, frame);
                    }
                    else if (sub >= 0xA0 && sub <= 0xA7 && payload + 7 <= next)
                    {
                        Audio(sub, b, payload + 7, next - payload - 7, -1);
                    }
                }
                pos = next;
            }
        }

        private TSStream Count(ushort pid, int bytes)
        {
            TSStream stream;
            if (!_playlist.Streams.TryGetValue(pid, out stream)) return null;
            stream.PayloadBytes += (ulong)bytes;
            stream.PacketCount++;

            TSStreamFile file = _segment.Clip.StreamFile;
            TSStream fileStream;
            if (!file.Streams.TryGetValue(pid, out fileStream))
            {
                fileStream = stream.Clone();
                fileStream.PayloadBytes = 0;
                fileStream.PacketCount = 0;
                if (fileStream is TSGraphicsStream g) { g.Captions = 0; g.ForcedCaptions = 0; }
                file.Streams[pid] = fileStream;
            }
            fileStream.PayloadBytes += (ulong)bytes;
            fileStream.PacketCount++;
            _segment.Clip.PayloadBytes += (ulong)bytes;
            return fileStream;
        }

        #region Video

        private void Video(byte[] b, int start, int length)
        {
            if (length <= 0) return;
            if (Count(DvdDisc.VideoPid, length) == null) return;

            int end = start + length;
            for (int i = start; i < end; i++)
            {
                byte x = b[i];
                if (_pictureOpen) _frameBytes++;

                if (_hdrNeed > 0)
                {
                    _hdr[_hdrLen++] = x;
                    if (--_hdrNeed == 0) Header();
                }

                _parse = (_parse << 8) | x;
                if ((_parse & 0xFFFFFF00) != 0x00000100) continue;

                switch (x)
                {
                    case 0x00: _hdrKind = 1; _hdrNeed = 2; _hdrLen = 0; break;   // picture
                    case 0xB3: _hdrKind = 2; _hdrNeed = 4; _hdrLen = 0; break;   // sequence header
                    case 0xB5: _hdrKind = 3; _hdrNeed = 5; _hdrLen = 0; break;   // extension
                    default: _hdrNeed = 0; break;
                }
            }
        }

        private void Header()
        {
            switch (_hdrKind)
            {
                case 1:
                {
                    int type = (_hdr[1] >> 3) & 7;
                    string tag = type == 1 ? "I" : type == 2 ? "P" : type == 3 ? "B" : null;
                    bool secondField = _lastPictureStructure != 3 && !_frameIsSecondField && _frame != null;
                    if (secondField)
                    {
                        // second field of a field-picture pair: belongs to the same frame
                        _frameIsSecondField = true;
                    }
                    else
                    {
                        CloseFrame();
                        _frame = new TSStreamDiagnostics
                        {
                            Marker = _timeline,
                            Interval = _frameDuration,
                            Tag = tag
                        };
                        _frameIsSecondField = false;
                        _frameBytes = 6;   // start code + header bytes read so far
                        _pictureOpen = true;
                        _frames++;
                    }
                    _lastPictureStructure = 3;
                    break;
                }
                case 2:
                    _frameRateCode = _hdr[3] & 0xF;
                    break;
                case 3:
                {
                    int id = _hdr[0] >> 4;
                    if (id == 1)
                    {
                        _profileLevel = ((_hdr[0] & 0xF) << 4) | (_hdr[1] >> 4);
                        _progressiveSequence = (_hdr[1] & 0x08) != 0;
                    }
                    else if (id == 8 && _frame != null)
                    {
                        int structure = _hdr[2] & 3;
                        bool rff = (_hdr[3] & 0x02) != 0;
                        bool progressiveFrame = (_hdr[4] & 0x80) != 0;
                        _lastPictureStructure = structure;
                        if (!_frameIsSecondField)
                        {
                            if (progressiveFrame) _progressiveFrames++;
                            if (rff && structure == 3)
                            {
                                _rffFrames++;
                                if (!_progressiveSequence) _frame.Interval = _frameDuration * 1.5;
                            }
                        }
                    }
                    break;
                }
            }
        }

        private void CloseFrame()
        {
            if (_frame == null) return;
            _frame.Bytes = _frameBytes;
            _frame.Packets = 1;
            _diag.Add(_frame);
            _timeline += _frame.Interval;
            _frame = null;
            _pictureOpen = false;
            _frameBytes = 0;
            _frameIsSecondField = false;
        }

        #endregion

        #region Audio

        // AC-3 sync info + bit stream info, with room to spare
        private const int AC3HeaderBytes = 16;

        private void Audio(ushort pid, byte[] b, int start, int length, int frameStart)
        {
            if (length <= 0) return;
            if (Count(pid, length) == null) return;
            TSAudioStream stream = (TSAudioStream)_playlist.Streams[pid];
            if (stream.IsInitialized) return;

            int end = start + length;
            int from = frameStart >= start && frameStart < end ? frameStart : start;

            // align on the codec's sync word where BDInfo's scanners expect it
            if (stream.StreamType == TSStreamType.AC3_AUDIO)
            {
                // the header behind the sync word must lie in this packet as well,
                // otherwise TSCodecAC3.Scan reads past the end (null header)
                while (from + AC3HeaderBytes <= end && !(b[from] == 0x0B && b[from + 1] == 0x77)) from++;
                if (from + AC3HeaderBytes > end) return;
            }
            else if (stream.StreamType == TSStreamType.MPEG1_AUDIO || stream.StreamType == TSStreamType.MPEG2_AUDIO)
            {
                while (from + 1 < end && !(b[from] == 0xFF && (b[from + 1] & 0xE0) == 0xE0)) from++;
                if (from + 1 >= end) return;
            }

            string tag = null;
            _codecBuffer.Reset();
            _codecBuffer.Add(b, from, end - from);
            _codecBuffer.BeginRead();
            switch (stream.StreamType)
            {
                case TSStreamType.AC3_AUDIO:
                    TSCodecAC3.Scan(stream, _codecBuffer, ref tag);
                    break;
                case TSStreamType.DTS_AUDIO:
                    TSCodecDTS.Scan(stream, _codecBuffer, 0, ref tag);
                    break;
                case TSStreamType.MPEG1_AUDIO:
                case TSStreamType.MPEG2_AUDIO:
                    TSCodecMPA.Scan(stream, _codecBuffer, ref tag);
                    break;
                default:
                    stream.IsInitialized = true;
                    break;
            }
            _codecBuffer.EndRead();
        }

        #endregion

        #region Sub-pictures

        private void Subpicture(ushort pid, byte[] b, int start, int length, bool hasPts)
        {
            if (length <= 0) return;
            TSStream counted = Count(pid, length);
            if (counted == null) return;

            MemoryStream ms;
            if (hasPts || !_spu.TryGetValue(pid, out ms))
            {
                ms = new MemoryStream();
                _spu[pid] = ms;
                _spuSize[pid] = 0;
            }
            ms.Write(b, start, length);
            if (_spuSize[pid] == 0 && ms.Length >= 2)
            {
                byte[] head = ms.GetBuffer();
                _spuSize[pid] = (head[0] << 8) | head[1];
            }
            if (_spuSize[pid] > 0 && ms.Length >= _spuSize[pid])
            {
                ParseSpu((TSGraphicsStream)counted, ms.GetBuffer(), _spuSize[pid]);
                _spu.Remove(pid);
                _spuSize.Remove(pid);
            }
        }

        private static void ParseSpu(TSGraphicsStream stream, byte[] d, int size)
        {
            if (size < 4) return;
            int table = (d[2] << 8) | d[3];
            bool shown = false, forced = false;
            int guard = 0;
            int dcsq = table;
            while (dcsq + 4 <= size && guard++ < 64)
            {
                int nextDcsq = (d[dcsq + 2] << 8) | d[dcsq + 3];
                int i = dcsq + 4;
                while (i < size)
                {
                    byte cmd = d[i++];
                    if (cmd == 0xFF) break;
                    switch (cmd)
                    {
                        case 0x00: forced = true; break;
                        case 0x01: shown = true; break;
                        case 0x02: break;
                        case 0x03: case 0x04: i += 2; break;
                        case 0x05: i += 6; break;
                        case 0x06: i += 4; break;
                        case 0x07:
                            if (i + 1 < size) i += (d[i] << 8) | d[i + 1];
                            else i = size;
                            break;
                        default: i = size; break;
                    }
                }
                if (nextDcsq == dcsq || nextDcsq <= table) break;
                dcsq = nextDcsq;
            }
            if (forced) stream.ForcedCaptions++;
            else if (shown) stream.Captions++;
        }

        #endregion

        private void Finish(TSVideoStream video)
        {
            RetimeSegments();
            double length = _playlist.TotalLength;

            foreach (TSStream stream in _playlist.SortedStreams)
            {
                if (length <= 0) break;
                bool payloadRate = stream.IsVideoStream || stream.IsGraphicsStream ||
                                   (stream.IsAudioStream && stream.BitRate <= 0);
                if (payloadRate)
                    stream.BitRate = (long)Math.Round(stream.PayloadBytes * 8.0 / length);
                stream.ActiveBitRate = stream.BitRate;
                stream.PacketSeconds = length;
                if (stream.IsAudioStream && stream.PayloadBytes > 0) stream.IsInitialized = true;
            }

            // per-file stream copies (STREAM DIAGNOSTICS) and caption totals
            foreach (DvdSegment segment in _title.Segments)
            {
                Dictionary<ushort, TSStream> found = segment.Clip.StreamFile.Streams;
                Dictionary<ushort, TSStream> ordered = new Dictionary<ushort, TSStream>();
                foreach (TSStream s in _playlist.SortedStreams)
                    if (found.ContainsKey(s.PID)) ordered[s.PID] = found[s.PID];
                segment.Clip.StreamFile.Streams = ordered;

                foreach (TSStream fileStream in segment.Clip.StreamFile.Streams.Values)
                {
                    TSStream main = _playlist.Streams[fileStream.PID];
                    if (fileStream is TSGraphicsStream g && main is TSGraphicsStream mg)
                    {
                        mg.Captions += g.Captions;
                        mg.ForcedCaptions += g.ForcedCaptions;
                        if (video != null) { g.Width = video.Width; g.Height = video.Height; }
                    }
                    if (fileStream is TSAudioStream fa && main is TSAudioStream ma)
                    {
                        fa.ChannelCount = ma.ChannelCount; fa.LFE = ma.LFE; fa.BitRate = ma.BitRate;
                        fa.SampleRate = ma.SampleRate; fa.AudioMode = ma.AudioMode; fa.DialNorm = ma.DialNorm;
                    }
                }
            }
            foreach (TSGraphicsStream g in _playlist.GraphicsStreams)
            {
                if (video != null) { g.Width = video.Width; g.Height = video.Height; }
            }

            if (video == null || _frames == 0) return;

            // Scan type as the pictures say it, not as the container suggests.
            bool progressive = _progressiveSequence || _progressiveFrames >= _frames * 0.9;
            video.IsInterlaced = !progressive;
            if (video.Height == 576)
                video.VideoFormat = progressive ? TSVideoFormat.VIDEOFORMAT_576p : TSVideoFormat.VIDEOFORMAT_576i;
            else if (video.Height == 480)
                video.VideoFormat = progressive ? TSVideoFormat.VIDEOFORMAT_480p : TSVideoFormat.VIDEOFORMAT_480i;
            else
                video.IsInterlaced = !progressive;

            // NTSC film with soft pulldown: 23.976 fps coded as 29.97 with repeat_first_field.
            if (_frameRateCode == 1 ||
                (_frameRateCode == 4 && progressive && _rffFrames >= _frames * 0.35 && _rffFrames <= _frames * 0.65))
            {
                video.FrameRate = TSFrameRate.FRAMERATE_23_976;
            }

            string profile = MpegProfile(_profileLevel);
            if (profile != null) video.EncodingProfile = profile;
            video.IsInitialized = true;
        }

        /// <summary>
        /// Before the scan, a cell that crosses a VOB file boundary is split by
        /// sector count, which is only as good as a constant bitrate. The frame
        /// count gives the real position of each file boundary; it is scaled to
        /// the IFO playback time so that the title length stays the player's.
        /// </summary>
        private void RetimeSegments()
        {
            double ifoTotal = _playlist.TotalLength;
            double frameTotal = _timeline;
            if (ifoTotal <= 0 || frameTotal <= 0 || Math.Abs(frameTotal - ifoTotal) > ifoTotal * 0.05) return;
            double scale = ifoTotal / frameTotal;

            int n = _title.Segments.Count;
            double[] start = new double[n];
            double previous = 0;
            for (int i = 0; i < n; i++)
            {
                List<TSStreamDiagnostics> diag;
                TSStreamFile file = _title.Segments[i].Clip.StreamFile;
                if (file.StreamDiagnostics.TryGetValue(DvdDisc.VideoPid, out diag) && diag.Count > 0)
                    previous = Math.Max(previous, diag[0].Marker * scale);
                start[i] = i == 0 ? 0 : previous;
            }
            for (int i = 0; i < n; i++)
            {
                TSStreamClip clip = _title.Segments[i].Clip;
                double end = i + 1 < n ? start[i + 1] : ifoTotal;
                clip.RelativeTimeIn = start[i];
                clip.Length = Math.Max(0, end - start[i]);
                clip.RelativeLength = clip.Length;
                clip.RelativeTimeOut = clip.RelativeTimeIn + clip.Length;
                clip.TimeOut = clip.TimeIn + clip.Length;
                clip.PacketSeconds = clip.Length;
                clip.StreamFile.Length = clip.Length;
            }
        }

        private static string MpegProfile(int pl)
        {
            if (pl < 0) return null;
            if ((pl & 0x80) != 0) return null;
            string profile;
            switch ((pl >> 4) & 7)
            {
                case 1: profile = "High"; break;
                case 2: profile = "Spatial"; break;
                case 3: profile = "SNR"; break;
                case 4: profile = "Main"; break;
                case 5: profile = "Simple"; break;
                default: return null;
            }
            string level;
            switch (pl & 0xF)
            {
                case 4: level = "High"; break;
                case 6: level = "High 1440"; break;
                case 8: level = "Main"; break;
                case 10: level = "Low"; break;
                default: return profile + " Profile";
            }
            return profile + "@" + level;
        }
    }
}
