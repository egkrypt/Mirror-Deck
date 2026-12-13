#!/usr/bin/env bash
set -euo pipefail

if [[ $# != 2 ]]; then
    echo 'Usage: bash ffmpeg-build.sh <ffmpeg-7.1.6-source> <install-prefix>' >&2
    exit 2
fi

source_directory=$(cd "$1" && pwd)
mkdir -p "$2"
prefix=$(cd "$2" && pwd)
cd "$source_directory"

./configure --prefix="$prefix" \
    --enable-shared --disable-static --disable-gpl --disable-nonfree \
    --disable-autodetect --disable-programs --disable-doc \
    --disable-avdevice --disable-avfilter --disable-postproc --disable-swscale \
    --disable-network --disable-everything --enable-protocol=file \
    --enable-demuxer=mov,matroska,h264,hevc,aac,loas --enable-parser=h264,hevc,aac \
    --enable-decoder=h264,hevc,aac,aac_latm,alac --enable-swresample \
    --enable-d3d11va --enable-dxva2 \
    --enable-hwaccel=h264_d3d11va,h264_d3d11va2,hevc_d3d11va,hevc_d3d11va2
make -j"${NUMBER_OF_PROCESSORS:-4}"
make install
