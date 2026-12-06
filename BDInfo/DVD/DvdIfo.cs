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
using System.Text;

namespace BDInfo.DVD
{
    // Field layouts follow the DVD-Video IFO structures as documented by
    // libdvdread (ifo_types.h) and the DVD-Video information on dvd.sourceforge.net.

    public class DvdVideoAttributes
    {
        public int MpegVersion;     // 0 = MPEG-1, 1 = MPEG-2
        public bool IsPal;
        public bool Is16x9;
        public int Width;
        public int Height;
        public bool Letterboxed;
        public bool FilmMode;
    }

    public class DvdAudioAttributes
    {
        public int Format;          // 0 AC3, 2 MPEG-1, 3 MPEG-2 ext, 4 LPCM, 6 DTS
        public bool HasLanguage;
        public string Language;     // ISO 639-1
        public int Quantization;    // LPCM: 0=16, 1=20, 2=24 bit
        public int SampleRate;
        public int Channels;
        public int CodeExtension;   // 1 normal, 2 visually impaired, 3/4 director's comments
    }

    public class DvdSubpictureAttributes
    {
        public bool HasLanguage;
        public string Language;     // ISO 639-1
        public int CodeExtension;
    }

    public class DvdCell
    {
        public int BlockMode;       // 0 none, 1 first, 2 inside, 3 last
        public int BlockType;       // 0 normal, 1 angle block
        public uint FirstSector;
        public uint LastSector;
        public double Seconds;
    }

    public class DvdPgc
    {
        public double Seconds;
        public double FrameRate;
        public ushort[] AudioControl = new ushort[8];
        public uint[] SubpictureControl = new uint[32];
        public List<int> ProgramEntryCells = new List<int>();   // 1-based cell numbers
        public List<DvdCell> Cells = new List<DvdCell>();

        /// <summary>Cells a player runs through for angle 1 (other angles of an angle block are left out).</summary>
        public List<int> PlayedCellIndexes()
        {
            List<int> played = new List<int>();
            for (int i = 0; i < Cells.Count; i++)
            {
                DvdCell c = Cells[i];
                if (c.BlockType == 1 && c.BlockMode != 1 && c.BlockMode != 0) continue;
                played.Add(i);
            }
            return played;
        }
    }

    public class DvdPtt
    {
        public int Pgcn;
        public int Pgn;
    }

    public class DvdVtsIfo
    {
        public int Number;
        public DvdVideoAttributes Video = new DvdVideoAttributes();
        public List<DvdAudioAttributes> Audio = new List<DvdAudioAttributes>();
        public List<DvdSubpictureAttributes> Subpictures = new List<DvdSubpictureAttributes>();
        public List<DvdPgc> Pgcs = new List<DvdPgc>();
        public List<List<DvdPtt>> Titles = new List<List<DvdPtt>>();  // indexed by VTS_TTN - 1

        public static DvdVtsIfo Parse(int number, byte[] d)
        {
            if (d.Length < 0x400 || Encoding.ASCII.GetString(d, 0, 12) != "DVDVIDEO-VTS")
                throw new Exception(string.Format("VTS_{0:D2}_0.IFO is not a valid title set IFO.", number));

            DvdVtsIfo ifo = new DvdVtsIfo { Number = number };

            // Video attributes (0x200)
            byte v0 = d[0x200], v1 = d[0x201];
            ifo.Video.MpegVersion = (v0 >> 6) & 3;
            ifo.Video.IsPal = ((v0 >> 4) & 3) == 1;
            ifo.Video.Is16x9 = ((v0 >> 2) & 3) == 3;
            int pictureSize = (v1 >> 2) & 3;
            int fullHeight = ifo.Video.IsPal ? 576 : 480;
            switch (pictureSize)
            {
                case 0: ifo.Video.Width = 720; ifo.Video.Height = fullHeight; break;
                case 1: ifo.Video.Width = 704; ifo.Video.Height = fullHeight; break;
                case 2: ifo.Video.Width = 352; ifo.Video.Height = fullHeight; break;
                default: ifo.Video.Width = 352; ifo.Video.Height = fullHeight / 2; break;
            }
            ifo.Video.Letterboxed = ((v1 >> 1) & 1) == 1;
            ifo.Video.FilmMode = (v1 & 1) == 1;

            // Audio attributes (0x202 count, 0x204 8 x 8 bytes)
            int audioCount = Math.Min(8, (int)U16(d, 0x202));
            for (int i = 0; i < audioCount; i++)
            {
                int o = 0x204 + i * 8;
                DvdAudioAttributes a = new DvdAudioAttributes();
                a.Format = (d[o] >> 5) & 7;
                a.HasLanguage = ((d[o] >> 2) & 3) == 1;
                a.Language = Lang(d, o + 2);
                a.Quantization = (d[o + 1] >> 6) & 3;
                a.SampleRate = ((d[o + 1] >> 4) & 3) == 1 ? 96000 : 48000;
                a.Channels = (d[o + 1] & 7) + 1;
                a.CodeExtension = d[o + 5];
                ifo.Audio.Add(a);
            }

            // Sub-picture attributes (0x254 count, 0x256 32 x 6 bytes)
            int subpCount = Math.Min(32, (int)U16(d, 0x254));
            for (int i = 0; i < subpCount; i++)
            {
                int o = 0x256 + i * 6;
                DvdSubpictureAttributes s = new DvdSubpictureAttributes();
                s.HasLanguage = (d[o] & 3) == 1;
                s.Language = Lang(d, o + 2);
                s.CodeExtension = d[o + 5];
                ifo.Subpictures.Add(s);
            }

            // Program chains (VTS_PGCI)
            long pgciStart = (long)U32(d, 0xCC) * 2048;
            if (pgciStart > 0 && pgciStart + 8 <= d.Length)
            {
                int pgcCount = U16(d, (int)pgciStart);
                for (int i = 0; i < pgcCount; i++)
                {
                    long entry = pgciStart + 8 + i * 8;
                    if (entry + 8 > d.Length) break;
                    long pgcStart = pgciStart + U32(d, (int)entry + 4);
                    ifo.Pgcs.Add(ParsePgc(d, (int)pgcStart));
                }
            }

            // Chapters (VTS_PTT_SRPT)
            long pttStart = (long)U32(d, 0xC8) * 2048;
            if (pttStart > 0 && pttStart + 8 <= d.Length)
            {
                int titleCount = U16(d, (int)pttStart);
                long lastByte = pttStart + U32(d, (int)pttStart + 4);
                List<long> offsets = new List<long>();
                for (int i = 0; i < titleCount; i++)
                    offsets.Add(pttStart + U32(d, (int)pttStart + 8 + i * 4));
                for (int i = 0; i < titleCount; i++)
                {
                    long end = i + 1 < titleCount ? offsets[i + 1] : lastByte + 1;
                    List<DvdPtt> ptts = new List<DvdPtt>();
                    for (long p = offsets[i]; p + 4 <= end && p + 4 <= d.Length; p += 4)
                        ptts.Add(new DvdPtt { Pgcn = U16(d, (int)p), Pgn = U16(d, (int)p + 2) });
                    ifo.Titles.Add(ptts);
                }
            }
            return ifo;
        }

        private static DvdPgc ParsePgc(byte[] d, int o)
        {
            DvdPgc pgc = new DvdPgc();
            int programCount = d[o + 2];
            int cellCount = d[o + 3];
            pgc.Seconds = BcdTime(d, o + 4, out pgc.FrameRate);
            for (int i = 0; i < 8; i++) pgc.AudioControl[i] = U16(d, o + 0x0C + i * 2);
            for (int i = 0; i < 32; i++) pgc.SubpictureControl[i] = U32(d, o + 0x1C + i * 4);

            int programMap = U16(d, o + 0xE6);
            int cellPlayback = U16(d, o + 0xE8);
            if (programMap > 0)
                for (int i = 0; i < programCount; i++) pgc.ProgramEntryCells.Add(d[o + programMap + i]);
            if (cellPlayback > 0)
            {
                for (int i = 0; i < cellCount; i++)
                {
                    int c = o + cellPlayback + i * 24;
                    double rate;
                    pgc.Cells.Add(new DvdCell
                    {
                        BlockMode = (d[c] >> 6) & 3,
                        BlockType = (d[c] >> 4) & 3,
                        Seconds = BcdTime(d, c + 4, out rate),
                        FirstSector = U32(d, c + 8),
                        LastSector = U32(d, c + 0x14)
                    });
                }
            }
            return pgc;
        }

        public static double BcdTime(byte[] d, int o, out double frameRate)
        {
            int h = Bcd(d[o]), m = Bcd(d[o + 1]), s = Bcd(d[o + 2]);
            int rateBits = (d[o + 3] >> 6) & 3;
            int frames = Bcd((byte)(d[o + 3] & 0x3F));
            frameRate = rateBits == 1 ? 25.0 : rateBits == 3 ? 30000.0 / 1001.0 : 0;
            double t = h * 3600 + m * 60 + s;
            if (frameRate > 0) t += frames / frameRate;
            return t;
        }

        private static int Bcd(byte b) => ((b >> 4) & 0xF) * 10 + (b & 0xF);

        public static ushort U16(byte[] d, int o) => (ushort)((d[o] << 8) | d[o + 1]);

        public static uint U32(byte[] d, int o) =>
            (uint)((d[o] << 24) | (d[o + 1] << 16) | (d[o + 2] << 8) | d[o + 3]);

        private static string Lang(byte[] d, int o)
        {
            char a = (char)d[o], b = (char)d[o + 1];
            if (!char.IsLetter(a) || !char.IsLetter(b)) return null;
            return new string(new[] { char.ToLowerInvariant(a), char.ToLowerInvariant(b) });
        }
    }

    public class DvdTitleEntry
    {
        public int Number;          // 1-based title number on the disc
        public int Angles;
        public int Chapters;
        public int Vts;
        public int VtsTitle;        // VTS_TTN
    }

    public class DvdVmgIfo
    {
        public List<DvdTitleEntry> Titles = new List<DvdTitleEntry>();
        public string ProviderId;

        public static DvdVmgIfo Parse(byte[] d)
        {
            if (d.Length < 0x400 || Encoding.ASCII.GetString(d, 0, 12) != "DVDVIDEO-VMG")
                throw new Exception("VIDEO_TS.IFO is not a valid video manager IFO.");

            DvdVmgIfo vmg = new DvdVmgIfo();
            vmg.ProviderId = Encoding.GetEncoding("ISO-8859-1").GetString(d, 0x40, 32).TrimEnd('\0', ' ');

            long ttStart = (long)DvdVtsIfo.U32(d, 0xC4) * 2048;
            if (ttStart > 0 && ttStart + 8 <= d.Length)
            {
                int count = DvdVtsIfo.U16(d, (int)ttStart);
                for (int i = 0; i < count; i++)
                {
                    int o = (int)ttStart + 8 + i * 12;
                    if (o + 12 > d.Length) break;
                    vmg.Titles.Add(new DvdTitleEntry
                    {
                        Number = i + 1,
                        Angles = d[o + 1],
                        Chapters = DvdVtsIfo.U16(d, o + 2),
                        Vts = d[o + 6],
                        VtsTitle = d[o + 7]
                    });
                }
            }
            return vmg;
        }
    }

    /// <summary>ISO 639-1 (DVD) to ISO 639-2/B (as used by BDInfo's language table).</summary>
    public static class DvdLanguage
    {
        private static readonly Dictionary<string, string> Map = new Dictionary<string, string>
        {
            {"aa","aar"},{"ab","abk"},{"af","afr"},{"ak","aka"},{"am","amh"},{"ar","ara"},{"as","asm"},
            {"ay","aym"},{"az","aze"},{"ba","bak"},{"be","bel"},{"bg","bul"},{"bh","bih"},{"bi","bis"},
            {"bn","ben"},{"bo","tib"},{"br","bre"},{"bs","bos"},{"ca","cat"},{"co","cos"},{"cs","cze"},
            {"cy","wel"},{"da","dan"},{"de","ger"},{"dz","dzo"},{"el","gre"},{"en","eng"},{"eo","epo"},
            {"es","spa"},{"et","est"},{"eu","baq"},{"fa","per"},{"fi","fin"},{"fj","fij"},{"fo","fao"},
            {"fr","fre"},{"fy","fry"},{"ga","gle"},{"gd","gla"},{"gl","glg"},{"gn","grn"},{"gu","guj"},
            {"ha","hau"},{"he","heb"},{"iw","heb"},{"hi","hin"},{"hr","hrv"},{"hu","hun"},{"hy","arm"},
            {"ia","ina"},{"id","ind"},{"in","ind"},{"ie","ile"},{"ik","ipk"},{"is","ice"},{"it","ita"},
            {"iu","iku"},{"ja","jpn"},{"jw","jav"},{"jv","jav"},{"ka","geo"},{"kk","kaz"},{"kl","kal"},
            {"km","khm"},{"kn","kan"},{"ko","kor"},{"ks","kas"},{"ku","kur"},{"ky","kir"},{"la","lat"},
            {"lb","ltz"},{"ln","lin"},{"lo","lao"},{"lt","lit"},{"lv","lav"},{"mg","mlg"},{"mi","mao"},
            {"mk","mac"},{"ml","mal"},{"mn","mon"},{"mo","mol"},{"mr","mar"},{"ms","may"},{"mt","mlt"},
            {"my","bur"},{"na","nau"},{"ne","nep"},{"nl","dut"},{"no","nor"},{"nb","nob"},{"nn","nno"},
            {"oc","oci"},{"om","orm"},{"or","ori"},{"pa","pan"},{"pl","pol"},{"ps","pus"},{"pt","por"},
            {"qu","que"},{"rm","roh"},{"rn","run"},{"ro","rum"},{"ru","rus"},{"rw","kin"},{"sa","san"},
            {"sd","snd"},{"se","sme"},{"sg","sag"},{"sh","scr"},{"si","sin"},{"sk","slo"},{"sl","slv"},
            {"sm","smo"},{"sn","sna"},{"so","som"},{"sq","alb"},{"sr","srp"},{"ss","ssw"},{"st","sot"},
            {"su","sun"},{"sv","swe"},{"sw","swa"},{"ta","tam"},{"te","tel"},{"tg","tgk"},{"th","tha"},
            {"ti","tir"},{"tk","tuk"},{"tl","tgl"},{"tn","tsn"},{"to","ton"},{"tr","tur"},{"ts","tso"},
            {"tt","tat"},{"tw","twi"},{"ug","uig"},{"uk","ukr"},{"ur","urd"},{"uz","uzb"},{"vi","vie"},
            {"vo","vol"},{"wo","wol"},{"xh","xho"},{"yi","yid"},{"ji","yid"},{"yo","yor"},{"za","zha"},
            {"zh","chi"},{"zu","zul"}
        };

        public static string ToBDInfoCode(bool hasLanguage, string iso6391)
        {
            if (!hasLanguage || string.IsNullOrEmpty(iso6391)) return null;
            string code;
            return Map.TryGetValue(iso6391, out code) ? code : iso6391;
        }
    }
}
