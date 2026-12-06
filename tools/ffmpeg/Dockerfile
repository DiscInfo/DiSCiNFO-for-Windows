# Minimal LGPL ffmpeg.exe for DiSCiNFO (visible aspect ratio detection).
# Only a decoder: MPEG-TS/PS demuxing, MPEG-1/2, H.264, HEVC and VC-1 decoding,
# conversion to 8-bit luma and raw output. The black bar detection is done by
# DiSCiNFO itself (ffmpeg's cropdetect filter is GPL and therefore not used).
#   docker build -t discinfo-ffmpeg tools/ffmpeg
#   docker run --rm -v $PWD/dist:/out discinfo-ffmpeg
FROM debian:bookworm
ARG FFMPEG_VERSION=7.1.1
RUN apt-get update && apt-get install -y --no-install-recommends \
        gcc libc6-dev mingw-w64 make nasm pkg-config curl ca-certificates xz-utils \
    && rm -rf /var/lib/apt/lists/*
WORKDIR /build
RUN curl -fsSL https://ffmpeg.org/releases/ffmpeg-${FFMPEG_VERSION}.tar.xz | tar xJ
WORKDIR /build/ffmpeg-${FFMPEG_VERSION}
RUN ./configure \
        --prefix=/build/out --arch=x86_64 --target-os=mingw32 --cross-prefix=x86_64-w64-mingw32- \
        --enable-static --disable-shared --pkg-config-flags=--static \
        --extra-ldflags="-static" \
        --disable-everything --disable-doc --disable-network --disable-autodetect \
        --disable-ffplay --disable-ffprobe --disable-debug \
        --enable-protocol=file,pipe \
        --enable-demuxer=mpegts,mpegps,mpegvideo \
        --enable-parser=mpegvideo,h264,hevc,vc1 \
        --enable-decoder=mpeg1video,mpeg2video,h264,hevc,vc1 \
        --enable-bsf=extract_extradata \
        --enable-filter=format,scale,buffer,buffersink \
        --enable-encoder=rawvideo \
        --enable-muxer=rawvideo \
        --enable-swscale \
    && make -j"$(nproc)" && make install && x86_64-w64-mingw32-strip /build/out/bin/ffmpeg.exe \
    && cp LICENSE.md COPYING.LGPLv2.1 /build/out/ && echo "${FFMPEG_VERSION}" > /build/out/VERSION
CMD ["sh", "-c", "mkdir -p /out && cp /build/out/bin/ffmpeg.exe /build/out/LICENSE.md /build/out/COPYING.LGPLv2.1 /build/out/VERSION /out/"]
