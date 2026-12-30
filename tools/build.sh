#!/bin/sh
# Builds DiSCiNFO (Windows, .NET Framework 4.8) and the bundled ffmpeg with Docker.
# Output: dist/DiSCiNFO/  (portable folder: DiSCiNFO.exe, libraries, ffmpeg\ffmpeg.exe)
set -e
cd "$(dirname "$0")/.."
ROOT=$PWD
sh tools/test.sh
rm -rf dist/DiSCiNFO && mkdir -p dist/DiSCiNFO/ffmpeg

docker run --rm -v "$ROOT":/src:ro -v "$ROOT/dist/DiSCiNFO":/out mcr.microsoft.com/dotnet/sdk:10.0 sh -c '
  cp -r /src /b && cd /b &&
  dotnet build BDInfo/BDInfo.csproj -c Release -nologo -v:q -o /tmp/bin &&
  cd /tmp/bin && rm -f *.pdb && rm -rf de es fr hu it ja pt ru sk sv tr zh-CN zh-TW &&
  cp -r . /out/'

docker image inspect discinfo-ffmpeg:7.1.1 >/dev/null 2>&1 || docker build -t discinfo-ffmpeg:7.1.1 tools/ffmpeg
docker run --rm -v "$ROOT/dist/DiSCiNFO/ffmpeg":/out discinfo-ffmpeg:7.1.1

sh tools/frame-decoder/build.sh windows "$ROOT/dist/DiSCiNFO/ffmpeg"

cp license.txt dist/DiSCiNFO/LICENSE.txt
cp tools/THIRD-PARTY-NOTICES.txt dist/DiSCiNFO/ 2>/dev/null || true
echo "built: dist/DiSCiNFO"

# --- packages: portable ZIP and setup.exe (NSIS) ---
VERSION=$(sed -n 's/^\[assembly: AssemblyFileVersion("\([0-9]*\.[0-9]*\.[0-9]*\)\.[0-9]*")\]/\1/p' BDInfo/Properties/AssemblyInfo.cs | tr -d '\r')
PACKAGE_VERSION=$(sed -n 's/^\[assembly: AssemblyInformationalVersion("\([^"]*\)")\]/\1/p' BDInfo/Properties/AssemblyInfo.cs | tr -d '\r')
PACKAGE_VERSION=${PACKAGE_VERSION:-$VERSION}
[ -n "$VERSION" ] || { echo "no version in AssemblyInfo.cs"; exit 1; }
rm -f dist/DiSCiNFO-*-portable.zip dist/DiSCiNFO-*-setup.exe
docker image inspect discinfo-nsis:1 >/dev/null 2>&1 || printf 'FROM debian:bookworm\nRUN apt-get update && apt-get install -y --no-install-recommends nsis zip && rm -rf /var/lib/apt/lists/*\n' | docker build -q -t discinfo-nsis:1 - >/dev/null
docker run --rm -v "$ROOT":/src -w /src -e VERSION="$VERSION" -e PACKAGE_VERSION="$PACKAGE_VERSION" discinfo-nsis:1 sh -c '
  set -e
  cd dist && zip -qr9 "DiSCiNFO-$PACKAGE_VERSION-portable.zip" DiSCiNFO && cd ..
  sh tools/installer/filelist.sh /src/dist/DiSCiNFO /tmp/files.nsh /tmp/unfiles.nsh
  makensis -V2 -DVERSION=$VERSION -DPACKAGE_VERSION=$PACKAGE_VERSION -DOUT=/src/dist/DiSCiNFO-$PACKAGE_VERSION-setup.exe -DFILELIST=/tmp/files.nsh -DUNFILELIST=/tmp/unfiles.nsh tools/installer/DiSCiNFO.nsi'
ls -la dist/DiSCiNFO-$PACKAGE_VERSION-*

# --- Linux command line: one self-contained file + static LGPL ffmpeg ---
LNX=dist/discinfo-linux-x64
rm -rf "$LNX" dist/DiSCiNFO-*-linux-x64.tar.gz && mkdir -p "$LNX/ffmpeg"
docker run --rm -v "$ROOT":/src:ro -v "$ROOT/$LNX":/out mcr.microsoft.com/dotnet/sdk:10.0 sh -c '
  mkdir /b && cd /src && cp -r BDInfo cli license.txt /b/ && cd /b &&
  dotnet publish cli/DiSCiNFO.Cli.csproj -c Release -r linux-x64 -nologo -v:q -o /out'
docker image inspect discinfo-ffmpeg-linux:7.1.1 >/dev/null 2>&1 || docker build -t discinfo-ffmpeg-linux:7.1.1 -f tools/ffmpeg/Dockerfile.linux tools/ffmpeg
docker run --rm -v "$ROOT/$LNX/ffmpeg":/out discinfo-ffmpeg-linux:7.1.1
sh tools/frame-decoder/build.sh linux "$ROOT/$LNX/ffmpeg"
cp license.txt "$LNX/LICENSE.txt"
cp tools/THIRD-PARTY-NOTICES.txt "$LNX/"
tar --owner=0 --group=0 --numeric-owner -C dist -czf "dist/DiSCiNFO-$PACKAGE_VERSION-linux-x64.tar.gz" discinfo-linux-x64
ls -la "dist/DiSCiNFO-$PACKAGE_VERSION-linux-x64.tar.gz"
