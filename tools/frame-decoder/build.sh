#!/bin/sh
# Same static LGPL FFmpeg libraries as the bundled decoder. Rebuilding this
# source against replacement libraries produces a drop-in helper (protocol 1).
set -eu
ROOT=$(CDPATH= cd -- "$(dirname "$0")/../.." && pwd)
case "$1" in
 windows) IMAGE=discinfo-ffmpeg:7.1.1; COMPILER=x86_64-w64-mingw32-gcc; NAME=frame_decode.exe; EXTRA='-luser32 -lbcrypt -latomic' ;;
 linux) IMAGE=discinfo-ffmpeg-linux:7.1.1; COMPILER=cc; NAME=frame_decode; EXTRA='' ;;
 *) echo 'Usage: build.sh windows|linux output-directory' >&2; exit 2 ;;
esac
mkdir -p "$2"
OUT=$(CDPATH= cd -- "$2" && pwd)
docker run --rm --network none -v "$ROOT/tools/frame-decoder":/src:ro -v "$OUT":/out \
 -e COMPILER="$COMPILER" -e NAME="$NAME" -e EXTRA="$EXTRA" "$IMAGE" sh -c '
 set -eu
 $COMPILER -std=c11 -O2 -Wall -Wextra -Werror -I/build/out/include /src/frame_decode.c \
   -o /out/$NAME -L/build/out/lib -lavformat -lavcodec -lswscale -lavutil -lm -pthread -static $EXTRA'
