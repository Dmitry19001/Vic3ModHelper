#!/usr/bin/env bash
set -euo pipefail

rid=${1:?Specify linux-x64 or win-x64}
jobs=${2:-$(nproc)}
work_dir=$(mktemp -d)
trap 'rm -rf -- "$work_dir"' EXIT
prefix="$work_dir/prefix"
output_dir="/output/$rid"

case "$rid" in
    linux-x64)
        compiler_prefix=""
        host_options=()
        target_options=(--enable-pthreads)
        executable_suffix=""
        link_flags="-L$prefix/lib"
        ;;
    win-x64)
        compiler_prefix=x86_64-w64-mingw32-
        host_options=(--build=x86_64-linux-gnu --host=x86_64-w64-mingw32)
        target_options=(--arch=x86_64 --target-os=mingw32 --cross-prefix="$compiler_prefix" --enable-w32threads --disable-pthreads)
        executable_suffix=.exe
        link_flags="-L$prefix/lib -static"
        ;;
    *) echo "Unsupported target: $rid" >&2; exit 2 ;;
esac

(cd /sources && sha256sum -c /recipe/SOURCES.sha256)
for archive in ffmpeg-9.1 libogg-1.3.6 libvorbis-1.3.7; do
    tar -xJf "/sources/$archive.tar.xz" -C "$work_dir"
done

export CC="${compiler_prefix}gcc" AR="${compiler_prefix}ar" RANLIB="${compiler_prefix}ranlib"
export PKG_CONFIG_LIBDIR="$prefix/lib/pkgconfig" PKG_CONFIG_PATH="$prefix/lib/pkgconfig"
export CFLAGS="-O2" CPPFLAGS="-I$prefix/include" LDFLAGS="$link_flags"
for library in libogg-1.3.6 libvorbis-1.3.7; do
    (
        cd "$work_dir/$library"
        ./configure --prefix="$prefix" --disable-shared --enable-static "${host_options[@]}"
        make -j"$jobs"
        make install
    )
done

cd "$work_dir/ffmpeg-9.1"
# Enable the native audio decoders, including PCM and ADPCM, from the pinned
# FFmpeg release. Video files only need their audio stream decoded.
audio_decoders=$(sed -n '/^\/\* audio codecs \*\//,/^\/\* subtitles \*\//p' libavcodec/allcodecs.c \
    | sed -n 's/^extern const FFCodec ff_\(.*\)_decoder;$/\1/p' | paste -sd, -)
configure_options=(
    --prefix="$prefix" --disable-autodetect --disable-everything
    --disable-network --disable-doc --disable-debug --disable-ffplay --disable-avdevice
    --disable-gpl --disable-nonfree --disable-version3
    --enable-small --enable-static --disable-shared --enable-ffmpeg --enable-ffprobe
    --enable-protocol=file,pipe --enable-demuxers --enable-muxer=ogg,wav,pcm_f32le,null
    --enable-parsers --enable-decoder="$audio_decoders,mjpeg,png"
    --enable-libvorbis --enable-encoder=libvorbis,pcm_s16le,pcm_f32le
    --enable-filter=aresample,aformat,anull,abuffer,abuffersink,volume,ebur128,astats
    --pkg-config=pkg-config --pkg-config-flags=--static --extra-cflags="-I$prefix/include" --extra-ldflags="$link_flags"
    "${target_options[@]}"
)
if ! ./configure "${configure_options[@]}"; then
    tail -n 100 ffbuild/config.log >&2
    exit 1
fi
make -j"$jobs"

mkdir -p "$output_dir/bin" "$output_dir/licenses"
install -m 755 "ffmpeg$executable_suffix" "ffprobe$executable_suffix" "$output_dir/bin/"
cp COPYING.LGPLv2.1 "$output_dir/licenses/FFmpeg-LGPL-2.1.txt"
cp LICENSE.md "$output_dir/licenses/FFmpeg-LICENSE.md"
cp "$work_dir/libogg-1.3.6/COPYING" "$output_dir/licenses/libogg.txt"
cp "$work_dir/libvorbis-1.3.7/COPYING" "$output_dir/licenses/libvorbis.txt"
cp /recipe/NOTICE.txt "$output_dir/NOTICE.txt"
{
    echo "FFmpeg 9.1, libogg 1.3.6, libvorbis 1.3.7 ($rid)"
    echo "Source archive checksums"
    cat /recipe/SOURCES.sha256
    echo "Compiler"
    "$CC" --version
    echo "Build dependencies"
    dpkg-query -W build-essential gcc gcc-mingw-w64-x86-64-win32 binutils-mingw-w64-x86-64 pkg-config nasm xz-utils
    echo "FFmpeg configuration"
    printf '%q ' ./configure "${configure_options[@]}"
    printf '\n'
    echo "FFmpeg binary checksums"
    (cd "$output_dir/bin" && sha256sum "ffmpeg$executable_suffix" "ffprobe$executable_suffix")
} > "$output_dir/BUILD-INFO.txt"
