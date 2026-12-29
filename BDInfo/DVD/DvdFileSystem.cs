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
using DiscUtils.Udf;

namespace BDInfo.DVD
{
    /// <summary>
    /// Read access to the files of a VIDEO_TS folder, either on a file system
    /// (folder or drive) or inside a disc image (UDF reader of BDROM).
    /// File names are matched case-insensitively.
    /// </summary>
    public class DvdFileSystem
    {
        private readonly DirectoryInfo _dir;
        private readonly UdfReader _reader;
        private readonly string _discDir;
        private readonly Dictionary<string, string> _names =
            new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);

        public DvdFileSystem(DirectoryInfo videoTs)
        {
            _dir = videoTs;
            foreach (FileInfo f in videoTs.GetFiles())
                _names[f.Name] = f.FullName;
        }

        public DvdFileSystem(UdfReader reader, string videoTsPath)
        {
            _reader = reader;
            _discDir = videoTsPath;
            foreach (string f in reader.GetFiles(videoTsPath))
                _names[LastPart(f)] = f;
        }

        /// <summary>Full path of the VIDEO_TS folder (inside the image for ISOs).</summary>
        public string FolderPath => _dir != null ? _dir.FullName : _discDir;

        public bool IsImage => _reader != null;

        public bool Exists(string name) => _names.ContainsKey(name);

        /// <summary>Path that ffmpeg can open (only for folders; null inside an image).</summary>
        public string GetPhysicalPath(string name)
        {
            if (_reader != null || !_names.ContainsKey(name)) return null;
            return _names[name];
        }

        public long GetLength(string name)
        {
            if (!_names.ContainsKey(name)) return 0;
            if (_reader != null) return _reader.GetFileLength(_names[name]);
            return new FileInfo(_names[name]).Length;
        }

        public Stream Open(string name)
        {
            if (!_names.ContainsKey(name))
                throw new FileNotFoundException("File not found in VIDEO_TS.", name);
            if (_reader != null)
                return _reader.OpenFile(_names[name], FileMode.Open, FileAccess.Read);
            return new FileStream(_names[name], FileMode.Open, FileAccess.Read, FileShare.Read, 1 << 20);
        }

        public byte[] ReadAll(string name)
        {
            using (Stream s = Open(name))
            using (MemoryStream ms = new MemoryStream())
            {
                s.CopyTo(ms);
                return ms.ToArray();
            }
        }

        /// <summary>
        /// The title VOB files of a title set (VTS_nn_1.VOB … VTS_nn_9.VOB), in order.
        /// </summary>
        public List<string> GetTitleVobs(int vts)
        {
            List<string> vobs = new List<string>();
            string missing = null;
            for (int i = 1; i <= 9; i++)
            {
                string name = string.Format("VTS_{0:D2}_{1}.VOB", vts, i);
                if (!Exists(name))
                {
                    if (missing == null) missing = name;
                    continue;
                }
                if (missing != null)
                    throw new InvalidDataException("Incomplete DVD copy: " + missing +
                        " is missing before " + name + ". Copy the complete VIDEO_TS folder again.");
                vobs.Add(name.ToUpperInvariant());
            }
            return vobs;
        }

        /// <summary>
        /// Finds a VIDEO_TS folder for a user supplied path: the folder itself,
        /// a file inside it, or a disc root that contains it.
        /// </summary>
        public static DirectoryInfo FindVideoTs(string path)
        {
            DirectoryInfo dir;
            if (File.Exists(path)) dir = new FileInfo(path).Directory;
            else if (Directory.Exists(path)) dir = new DirectoryInfo(path);
            else return null;

            if (IsVideoTsFolder(dir)) return dir;

            foreach (DirectoryInfo child in dir.GetDirectories())
            {
                if (string.Equals(child.Name, "VIDEO_TS", StringComparison.OrdinalIgnoreCase) &&
                    IsVideoTsFolder(child))
                    return child;
            }
            return null;
        }

        private static bool IsVideoTsFolder(DirectoryInfo dir)
        {
            try
            {
                foreach (FileInfo f in dir.GetFiles())
                {
                    if (string.Equals(f.Name, "VIDEO_TS.IFO", StringComparison.OrdinalIgnoreCase))
                        return true;
                }
            }
            catch { }
            return false;
        }

        /// <summary>Last part of a path inside an image (DiscUtils uses '\\' on every platform).</summary>
        private static string LastPart(string path)
        {
            string p = path.TrimEnd('\\', '/');
            int i = p.LastIndexOfAny(new[] { '\\', '/' });
            return i >= 0 ? p.Substring(i + 1) : p;
        }

        /// <summary>The VIDEO_TS path inside a disc image, or null.</summary>
        public static string FindVideoTs(UdfReader reader)
        {
            foreach (string d in reader.GetDirectories(""))
            {
                string name = LastPart(d);
                if (string.Equals(name, "VIDEO_TS", StringComparison.OrdinalIgnoreCase))
                {
                    foreach (string f in reader.GetFiles(d))
                    {
                        if (string.Equals(LastPart(f), "VIDEO_TS.IFO", StringComparison.OrdinalIgnoreCase))
                            return d;
                    }
                }
            }
            return null;
        }
    }
}
