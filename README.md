DiSCiNFO
========

DiSCiNFO is a fork of [BDInfo](https://github.com/UniqProject/BDInfo) 0.7.6.2 that
reads **Blu-ray and DVD-Video** discs and also measures the **visible aspect ratio**
of the picture. The window looks and works like BDInfo, and the reports keep the
BDInfo format, so existing parsers keep working.

What is added
-------------

* **DVD-Video** (VIDEO_TS folder, drive or ISO). Titles are shown as playlists
  (`TITLE 01 (VTS_01)`), VOB files as stream files. The scan reads every sector, so
  you get the real video and audio bitrates per title. It also reports the real scan
  type (`576i`, `480p`, …, never a fixed `p`), the real frame rate (23.976 for soft
  telecine), the MPEG-2 profile, and DVD subtitles with caption counts (including
  forced ones). The bitrate is measured per title, not averaged over all VOB files.
  Chapters and the bitrate charts work as for Blu-ray.
* **Visible aspect ratio**: DiSCiNFO samples key frames across the playlist, decodes
  them with the bundled ffmpeg, and measures the black bars. The pixel aspect ratio
  of the stream (anamorphic DVDs) is taken into account. The result is an extra line:

      Aspect Ratio:           2.40:1 (1920x800)

  The line appears in the playlist report and in the quick summary. A film that
  changes ratio is shown as `2.39:1 (…) / variable 1.78:1 - 2.39:1`. The line is
  left out when there is no clear answer (black or very dark clips). You can turn
  it off under Settings, "Detect visible aspect ratio (ffmpeg)".

  When the visible ratio differs from the coded one (16:9 or 4:3), it also replaces
  that value in the main video stream's description, in the VIDEO table and in the
  quick summary. A ratio less than 0.025 away from 16:9 (1.78:1) or 4:3 (1.33:1) counts
  as that ratio.
  A 2.40:1 film on a 16:9 disc therefore shows

      Video:          MPEG-4 AVC Video / 24,990 kbps / 1080p / 23.976 fps / 2.40:1 / High Profile 4.1

  while a 1.78:1 film keeps `16:9`. Hidden streams (`* Video:`, the Dolby Vision
  layer or the second 3D eye) keep their own values.
* **Subtitles in the quick summary**: the `Subtitle:` lines also show the caption
  count, including forced captions:

      Subtitle:       English / 23.03 kbps / 1066 Captions

* **Copy Quick Summary**: a second button in the report window copies only the quick
  summary of the playlist selected there. "Copy to Clipboard" still copies everything.
  The clicked button says "Copied" for two seconds.
* **Streams without a language**: audio and subtitle streams without a language are
  listed as `Undetermined`, in the report and in the main window. BDInfo leaves the
  language empty.
* **Command line** (no window): `DiSCiNFO.exe --report <disc, folder or ISO>
  [-o report.txt] [-p PLAYLIST]... [-a] [--no-visible-ar]`. Without `-p` or `-a`
  it reports the longest playlist. Exit code 0 means OK, 1 an error, 2 bad arguments.

Report compatibility
--------------------

Apart from the lines listed here, a Blu-ray report from DiSCiNFO is byte-identical
to one from BDInfo 0.7.6.2:

* `BDInfo:         0.7.6.2 (DiSCiNFO 1.2.4)`
* two extra lines under BDINFO HOME (name and URL of DiSCiNFO)
* the `Aspect Ratio:` lines (called `Visible Aspect Ratio:` up to 1.2.1)
* the aspect ratio of the main video stream when the visible one differs (see above)
* `Undetermined` for audio and subtitle streams without a language (BDInfo leaves it empty)
* caption counts in the `Subtitle:` lines of the quick summary (`English / 23.03 kbps / 1066 Captions`)

DVD reports use the same layout. They have no `Protection:` line, and the
`Extras:` line names `DVD-Video (DVD-5)` or `DVD-Video (DVD-9)`.

Install
-------

`DiSCiNFO-<version>-setup.exe` installs to Program Files. The portable ZIP runs
from any folder. Nothing else needs installing: the .NET Framework 4.8 is part of
Windows 10 and 11, and ffmpeg is included (`ffmpeg\ffmpeg.exe`, an LGPL build that
only decodes).

Linux (command line)
--------------------

`DiSCiNFO-<version>-linux-x64.tar.gz` holds the same report engine as the
Windows app, without the window. Download it from
[DiSCiNFO for Linux](https://github.com/DiscInfo/DiSCiNFO-for-Linux/releases)
(the source is here, in `cli/`), unpack it and run:

    tar xzf DiSCiNFO-<version>-linux-x64.tar.gz
    ./discinfo-linux-x64/discinfo /path/to/disc-or-iso -o report.txt

It takes the same options as `--report` on Windows (`-p`, `-a`, `-o`,
`--no-visible-ar`, plus `--version`). `discinfo` is one self-contained file and
the static ffmpeg sits next to it, so no .NET or ffmpeg needs to be installed.
It runs on 64-bit Linux with glibc (tested on Debian 12, Ubuntu 22.04/24.04
and Fedora 40). Reports equal the Windows ones. Only when a value lies exactly
halfway between two hundredths (e.g. 3.315 kbps) can the last digit differ by
one, because .NET on Linux rounds the exact binary value.

Build
-----

`tools/build.sh` (Linux with Docker) builds DiSCiNFO with the .NET SDK, ffmpeg with
MinGW (`tools/ffmpeg/Dockerfile`), the portable ZIP, the NSIS installer and the
Linux command line (`cli/`, `tools/ffmpeg/Dockerfile.linux`) into `dist/`.
Visual Studio 2019 or later can open `BDInfo.sln` as before.

License
-------

LGPL 2.1, like BDInfo. Bundled components are listed in THIRD-PARTY-NOTICES.txt.

---

BDInfo
======

(source origin: http://www.cinemasquid.com/blu-ray/tools/bdinfo)
(I am not the original Author of this tool)

The BDInfo tool was designed to collect video and audio technical specifications from Blu-ray movie discs, including:

<ul>
<li>Disc Size</li>
<li>Playlist File Contents</li>
<li>Stream Codec and Bitrate Details</li>
</ul>

Requirements
======
<ul>
<li>Windows 7 or higher Operating System</li>
<li>Blu-ray BD-ROM Drive</li>
<li>.NET Framework 4.7.2 or Higher</li>
<li>Source Code</li>
</ul>

The BDInfo source code is licensed under the LGPL 2.1.<br>
The free tool <a href="http://www.microsoft.com/visualstudio/en-us/products/2010-editions/visual-csharp-express">Microsoft Visual C# 2010 Express</a> can be used to build the source code.


Known Issues
======

Occasionally inaccurate bit-depth measurement on Dolby TrueHD and DTS-HD Master audio streams.<br>
BDInfo will *NOT* function correctly with copy-protected discs. You will have to decrypt commercial Blu-ray movie discs before you will be able to gather any info.
