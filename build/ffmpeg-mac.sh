#!/bin/bash
# Builds ffmpeg and ffprobe for the kind of Mac this runs on, with only the parts Whirlkit needs. The ready-made
# builds for Mac hold parts that may not be passed on.
#
#   build/ffmpeg-mac.sh <folder for the result>
#
# Next to the programs it leaves the licences, the versions, and an archive with all the source.
set -euo pipefail

out=$(mkdir -p "$1" && cd "$1" && pwd)
work=$(mktemp -d)
deps=$work/deps
jobs=$(sysctl -n hw.ncpu)
cpu=$(uname -m)
export MACOSX_DEPLOYMENT_TARGET=14.0
# Only find what is built here, never what happens to be installed on this Mac.
export PKG_CONFIG_LIBDIR=$deps/lib/pkgconfig PKG_CONFIG_PATH=

mkdir -p "$out/licenses" "$work/source"
: > "$out/versions-ffmpeg.txt"
cd "$work/source"

get() { # name, address, tag or branch, licence file
    git clone -q --depth 1 --branch "$3" "$2" "$1"
    echo "$1 $3 $(git -C "$1" rev-parse HEAD) $2" >> "$out/versions-ffmpeg.txt"
    cp "$1/$4" "$out/licenses/$1.txt"
}

cmake_build() { # name, options
    local name=$1; shift
    cmake -S "$name" -B "$work/$name" -DCMAKE_INSTALL_PREFIX="$deps" -DCMAKE_PREFIX_PATH="$deps" -DCMAKE_BUILD_TYPE=Release \
        -DBUILD_SHARED_LIBS=OFF -DBUILD_TESTING=OFF -DCMAKE_POLICY_VERSION_MINIMUM=3.5 "$@"
    cmake --build "$work/$name" -j "$jobs"
    cmake --install "$work/$name"
}

get FFmpeg https://github.com/FFmpeg/FFmpeg n9.1 COPYING.GPLv3
get x264 https://code.videolan.org/videolan/x264.git stable COPYING
get dav1d https://code.videolan.org/videolan/dav1d.git 1.6.0 COPYING
get libvpx https://github.com/webmproject/libvpx v1.17.0 LICENSE
get opus https://github.com/xiph/opus v1.6.1 COPYING
get ogg https://github.com/xiph/ogg v1.3.6 COPYING
get vorbis https://github.com/xiph/vorbis v1.3.7 COPYING

lame=https://downloads.sourceforge.net/project/lame/lame/3.100/lame-3.100.tar.gz
curl -fsSL --retry 3 "$lame" -o lame.tar.gz
echo "ddfe36cab873794038ae2c1210557ad34857a4b6bdc515785d1da9e175b1da1e  lame.tar.gz" | shasum -a 256 -c -
tar xf lame.tar.gz && rm lame.tar.gz && mv lame-3.100 lame
echo "lame 3.100 $lame" >> "$out/versions-ffmpeg.txt"
cp lame/COPYING "$out/licenses/lame.txt"

tar --exclude .git -cJf "$out/ffmpeg-mac-source.tar.xz" -- * &
packing=$!

(cd x264 && ./configure --prefix="$deps" --enable-static --enable-pic --disable-cli --disable-opencl && make -j "$jobs" && make install)
(cd lame && ./configure --prefix="$deps" --build="${cpu/arm64/aarch64}-apple-darwin" --disable-shared --disable-frontend --disable-decoder && make -j "$jobs" && make install)
meson setup "$work/dav1d" dav1d --prefix="$deps" --libdir=lib --buildtype=release --default-library=static -Denable_tools=false -Denable_tests=false
ninja -C "$work/dav1d" install
mkdir "$work/libvpx"
(cd "$work/libvpx" && "$work/source/libvpx/configure" --prefix="$deps" --target="$cpu-darwin23-gcc" --disable-examples --disable-tools --disable-docs \
    --disable-unit-tests --disable-vp8 --enable-vp9-highbitdepth --enable-pic && make -j "$jobs" && make install)
cmake_build opus -DOPUS_BUILD_PROGRAMS=OFF -DOPUS_BUILD_TESTING=OFF
cmake_build ogg
cmake_build vorbis

wait "$packing"
mkdir "$work/ffmpeg"
(cd "$work/ffmpeg" && "$work/source/FFmpeg/configure" --cc=clang --extra-cflags="-I$deps/include" --extra-ldflags="-L$deps/lib" --pkg-config-flags=--static \
    --enable-gpl --enable-version3 --disable-autodetect --enable-zlib --enable-bzlib --enable-videotoolbox --enable-audiotoolbox \
    --disable-doc --disable-debug --disable-ffplay --disable-devices --enable-indev=lavfi --disable-network \
    --enable-libx264 --enable-libmp3lame --enable-libdav1d --enable-libvpx --enable-libopus --enable-libvorbis \
    && make -j "$jobs" ffmpeg ffprobe) || { tail -40 "$work/ffmpeg/ffbuild/config.log"; exit 1; }

strip -x "$work/ffmpeg/ffmpeg" "$work/ffmpeg/ffprobe"
cp "$work/ffmpeg/ffmpeg" "$work/ffmpeg/ffprobe" "$out/"
rm -rf "$work"

# Nothing may point at a library that other Macs do not have.
if otool -L "$out/ffmpeg" "$out/ffprobe" | grep -vE '^/|^\s+/(usr/lib|System)/'; then echo "Uses a library from this Mac"; exit 1; fi
ls -la "$out"
"$out/ffmpeg" -hide_banner -version
