DiSCiNFO
========

DiSCiNFO is a fork of [BDInfo](https://github.com/UniqProject/BDInfo) 0.7.6.2 that
reads **Blu-ray and DVD-Video** discs and also measures the **visible aspect ratio**
of the picture. The window looks and works like BDInfo, and the reports keep the
BDInfo format, so existing parsers keep working.

Public test version
-------------------

[1.2.7-beta.1](https://github.com/DiscInfo/DiSCiNFO-for-Windows/releases/tag/v1.2.7-beta.1)
contains the new DVD paired-edge detector. Extract the portable ZIP into its own
folder to compare reports with stable 1.2.6. Keep the whole `ffmpeg` subfolder.
See [validation and limitations](docs/1.2.7-beta.1.md).

What is added
-------------

* **DVD-Video** (VIDEO_TS folder, drive or ISO). Titles are shown as playlists
  (`TITLE 01 (VTS_01)`), VOB files as stream files. The scan reads every sector, so
  you get the real video and audio bitrates per title. It also reports the real scan
  type (`576i`, `480p`, …, never a fixed `p`), the real frame rate (23.976 for soft
  telecine), the MPEG-2 profile, and DVD subtitles with caption counts (including
  forced ones). The bitrate is measured per title, not averaged over all VOB files.
  Chapters and the bitrate charts work as for Blu-ray.
* **Visible aspect ratio**: DiSCiNFO samples pictures across the playlist, decodes
  them with the bundled ffmpeg, and measures the black bars. The pixel aspect ratio
  (anamorphic DVDs) is taken into account. The result is an extra line:

      Aspect Ratio:           2.40:1 (1920x800)

  The line appears in the playlist report and in the quick summary. A film that
  changes ratio is shown as `2.39:1 (…) / variable 1.78:1 - 2.39:1`. The line is
  left out when there is no clear answer (black or very dark clips). You can turn
  it off under Settings, "Detect visible aspect ratio (ffmpeg)". A second, bounded
  pass checks weak sample agreement and possible format changes on Blu-ray.
  In 1.2.7-beta.1, DVDs use the full bounded sampling grid, paired clear-edge
  votes and per-picture decoder quality checks. Suspect field pictures request
  a bounded full decode of the same region; corrupt pictures do not vote.

  The `Video:` line and the VIDEO table keep the coded value (16:9 or 4:3), as in BDInfo:

      Aspect Ratio:   2.40:1 (1920x800)
      Video:          MPEG-4 AVC Video / 24,990 kbps / 1080p / 23.976 fps / 16:9 / High Profile 4.1

  Versions 1.2.0 to 1.2.4 wrote the visible ratio into the `Video:` line instead.

  On a DVD the coded value comes from the IFO, as in a DVD player, even when the video
  stream itself says something else. An SD picture rarely fills all 720 columns:
  700 to 720 columns count as the full 4:3 or 16:9 width, and a narrower picture is
  measured against 704 columns.

* **Subtitles in the quick summary**: the `Subtitle:` lines also show the caption
  count, including forced captions:

      Subtitle:       English / 23.03 kbps / 1066 Captions

  DVD subtitle bitrates use three decimals (e.g. `0.001 kbps`); Blu-rays keep
  two. Successfully scanned empty subtitle tracks show `0 Captions`. Unknown
  counts after an incomplete or failed scan are not reported as zero.

* **Copy Quick Summary**: a second button in the report window copies only the quick
  summary of the playlist selected there. "Copy to Clipboard" still copies everything.
  The clicked button says "Copied" for two seconds.
* **Streams without a language**: audio and subtitle streams without a language are
  listed as `Undetermined`, in the report and in the main window. BDInfo leaves the
  language empty.
* **Command line** (no window): `DiSCiNFO.exe --report <disc, folder or ISO>
  [-o report.txt] [-p PLAYLIST]... [-a] [--no-visible-ar]`. Without `-p` or `-a`
  it reports the longest playlist. Exit code 0 means OK, 1 an error (including
  a failed title or stream scan), 2 bad arguments. A report containing scan
  warnings is still written, but the command exits with 1.
* **DVD integrity checks** reject missing VOB sequence entries, partial sectors,
  and title references beyond the available VOB data. Unexpected EOF during a
  scan is an error. Recopy the complete VIDEO_TS folder when this occurs. These
  checks do not prove that every compressed video packet is valid.
* **DVD standard**: the quick summary identifies the selected title as PAL or NTSC.
* **Images without UDF**: mount or extract an ISO9660-only DVD image and open its
  VIDEO_TS folder. Direct image access requires a recognized UDF filesystem.

Report compatibility
--------------------

Apart from the lines listed here, a Blu-ray report from DiSCiNFO is byte-identical
to one from BDInfo 0.7.6.2:

* `BDInfo:         0.7.6.2` and a separate `DiSCiNFO:       1.2.7-beta.1` line
* two extra lines under BDINFO HOME (name and URL of DiSCiNFO)
* the `Aspect Ratio:` lines (called `Visible Aspect Ratio:` up to 1.2.1)
* `Undetermined` for audio and subtitle streams without a language (BDInfo leaves it empty)
* caption counts in the `Subtitle:` lines of the quick summary (`English / 23.03 kbps / 1066 Captions`)
* `0 Captions` for successfully scanned empty subtitle tracks
* no numeric padding inside audio descriptions, and `(+ N Forced Captions)`

DVD reports use the same layout. They have no `Protection:` line, and the
`Extras:` line names `DVD-Video (DVD-5)` or `DVD-Video (DVD-9)`. The quick summary
also contains `Standard: PAL` or `Standard: NTSC`; subtitle bitrates have three
decimal places.

Install
-------

`DiSCiNFO-<version>-setup.exe` installs to Program Files. The portable ZIP runs
from any folder. Nothing else needs installing: the .NET Framework 4.8 is part of
Windows 10 and 11, and ffmpeg is included (`ffmpeg\ffmpeg.exe`, an LGPL build that
only decodes). The bundled `ffmpeg\frame_decode.exe` provides the DVD picture-quality checks.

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
The Linux runtime bundled with builds from 1.2.6 onward is .NET 10 LTS.
It runs on 64-bit Linux with glibc. The 1.2.6 self-contained binary was smoke-tested
with a UDF DVD report on Debian 12 and Ubuntu 22.04/24.04 without an installed
.NET runtime. Fedora 40 was tested with 1.2.5 but has not been rechecked for 1.2.6.
Reports use the same code as Windows. For Blu-ray subtitle bitrates, the last
digit can differ by one when a value lies exactly halfway between two hundredths
(e.g. 3.315 kbps), because .NET on Linux rounds the exact binary value.

Build
-----

`tools/build.sh` (Linux with Docker) builds DiSCiNFO with the .NET SDK, ffmpeg with
MinGW (`tools/ffmpeg/Dockerfile`), the portable ZIP, the NSIS installer and the
Linux command line (`cli/`, `tools/ffmpeg/Dockerfile.linux`) into `dist/`.
The build uses the .NET 10 SDK; Windows still targets .NET Framework 4.8.
Run `sh tools/test.sh` for the regression suite without packaging. See
[tests/README.md](tests/README.md) for coverage and the remaining real-disc tests.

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
