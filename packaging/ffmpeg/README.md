# Bundled FFmpeg

The preview packages include FFmpeg 9.1 and ffprobe built from the official release archive, with libogg 1.3.6 and libvorbis 1.3.7 linked into the executables. The configuration enables FFmpeg’s native audio decoders (including FLAC, AAC, ALAC, Opus, MP3, PCM, WMA and others), native demuxers and parsers, and Vorbis audio encoding in Ogg containers. The build reads audio from common video containers such as MP4, MOV, Matroska, WebM and AVI. It includes JPEG and PNG decoders for embedded cover art. GPL, nonfree and network components are disabled. Linux targets the Ubuntu 22.04 glibc baseline, and Windows targets x86-64 using MinGW-w64.

Stage 8 includes the volume, ebur128 and astats filters, PCM encoders, WAV, raw float and null output, and a pipe for streaming decoded samples. The app restricts media input to the local file protocol. The analysis pipeline reads the first audio stream and reduces samples to 50 ms waveform windows while FFmpeg measures integrated loudness and true peak.

## Build and publish

On an x86-64 Linux host with Docker, curl, tar and sha256sum installed, run from the repository root:

```bash
bash packaging/ffmpeg/build-bundled-ffmpeg.sh artifacts/step7
```

Source archives are downloaded from the official FFmpeg and Xiph release servers and checked against `SOURCES.sha256`. The pinned Docker base image provides the native and Windows cross-compilers. Compilation runs without network access. The resulting `ffmpeg/linux-x64` and `ffmpeg/win-x64` directories contain the two executables, license notices and build information.

For a self-contained app publish, supply the matching bundle directory to MSBuild:

```bash
dotnet publish Vic3ModManager/Vic3ModManager.csproj -c Release -r linux-x64 --self-contained true \
  -p:FfmpegBundleDirectory="$PWD/artifacts/step7/ffmpeg/linux-x64" -o artifacts/step7/linux-x64
dotnet publish Vic3ModManager/Vic3ModManager.csproj -c Release -r win-x64 --self-contained true \
  -p:FfmpegBundleDirectory="$PWD/artifacts/step7/ffmpeg/win-x64" -o artifacts/step7/win-x64
```

The full publish directories include `ffmpeg/bin/`, `ffmpeg/licenses/`, `ffmpeg/NOTICE.txt` and `ffmpeg/BUILD-INFO.txt`. Package the full directory in the AppImage, Linux archive or Windows ZIP. Distribute `Vic3ModHelper-FFmpeg-9.1-source.tar.gz` alongside the application packages. The source archive includes the matching upstream archives, checksums, build scripts and build information for both targets.

When rebuilding from that source archive, place its `sources/` contents in the output directory's `ffmpeg-sources/` folder and execute `build/build-bundled-ffmpeg.sh` with that output directory. With the verified archives present, the script reuses them.

## Runtime

Automatic FFmpeg discovery checks the application's bundled binaries before PATH. Leave the FFmpeg directory blank in Settings to use this default. An explicit directory continues to support a user-provided compatible installation. The app probes the first audio stream, extracts it from audio or video files, and converts it to Ogg Vorbis using the selected quality and fixed gain. The defaults are quality 9 (approximately 320 kbps nominal for 44.1 kHz stereo) and −2 dB gain for headroom. The `volume` filter applies a uniform level reduction when requested. Existing valid Ogg Vorbis files are copied. The file picker includes an all-files filter for other local media supported by the bundled codecs and demuxers. Conversion uses local subprocesses, including cancellation and process diagnostics.

- [Official FFmpeg releases](https://ffmpeg.org/download.html)
- [FFmpeg licensing](https://ffmpeg.org/legal.html)
- [Xiph source downloads and checksums](https://www.xiph.org/downloads/)
