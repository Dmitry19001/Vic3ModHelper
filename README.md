# Vic3ModHelper

## Experimental branch

**Vic3ModHelper 0.4** creates and edits Victoria 3 music mods on Linux and Windows. The experimental desktop app uses Avalonia 12 and .NET 10.

Choose **Settings → Interface language** to switch between **English**, **Русский** and **Suomi**. Changes take effect when the settings are saved. The [interface language](Vic3ModManager/README.md#interface-language) is independent of the mod’s default language and translations.

## System requirements

The self-contained preview packages include the **.NET 10 runtime, FFmpeg 9.1 and ffprobe**. You can edit projects, analyze audio and export mods without installing Victoria 3 or downloading separate media tools.

| Platform | System requirements | How to run |
| --- | --- | --- |
| Linux x86-64 | A glibc-based distribution with a native Wayland session. Tested on CachyOS with KDE Plasma. X11 and XWayland are unsupported. | Make the AppImage executable and launch it, or extract the `.tar.gz` archive and run `./Vic3ModManager` from the extracted application folder. |
| Windows x64 | Windows 11 is the target. Native Windows audio playback still needs a listening test. | Extract the entire ZIP and run `Vic3ModManager.exe` from the extracted folder. |

If the AppImage cannot mount because FUSE is unavailable, run it with `--appimage-extract-and-run` or use the Linux archive.

**Optional Codex chat.** Open a project, choose **Codex → Connect** and use a local Codex CLI with isolated dynamic tools. The app can also use a compatible CLI bundled with a desktop installation. Use **Codex → Settings → Browse…** to select a trusted executable manually. Standard editing, preview and export work without Codex. See the [Stage 10 guide](CODEX.md) for permissions, project instructions and external MCP setup.

**Optional game audio preview.** Playback uses the native x64 FMOD Core 2.02 library from a local Victoria 3 installation (`libfmod.so` on Linux or `fmod.dll` on Windows). Open **Settings → Game audio preview…** to use the standalone player. If the Steam or Flatpak Steam scan misses your installation, choose **Browse folder…** and select the folder containing `binaries` and `game`.

**Building from source.** The [desktop build](Vic3ModManager/README.md#run-and-build) requires the .NET 10 SDK. For media conversion and analysis, use FFmpeg with the `libvorbis` encoder and ffprobe on `PATH`, select their directory in Settings, or [bundle the tools when publishing](packaging/ffmpeg/README.md#build-and-publish).

## Experimental features

- Create, save and switch between projects or import installed music mods, including Steam Workshop mods. Home shows the selected mod’s thumbnail and the imported project’s preview image.
- Organize tracks into albums, edit titles, relink audio and choose PNG, JPEG or DDS covers. Import audio or video files including FLAC, MP3, OGG, WAV, M4A, MP4 and WebM.
- Open **Music Manager → Audio tuning…** to compare the original recording with the exact Ogg Vorbis candidate for export. Adjust quality and gain per track, view the waveform or analyze an album for high peaks.
- Edit translated titles and manage built-in and custom languages in Localization Manager.
- Ask Codex to prepare an album from selected files, compare loudness, tune converted tracks or translate titles. **Assist** previews the whole batch. Apply it to the editor, then save or undo it.
- Choose an export destination, review conversions, monitor progress and cancel an export. The app converts audio and video soundtracks to Ogg Vorbis and PNG/JPEG covers to DDS. Replacing an existing export requires confirmation.

The [desktop workflow](.github/workflows/desktop.yml) builds and checks both packages. The mod author confirmed [RadioTapok playback in Victoria 3 on Linux](AUDIO_TUNING_PLAN.md#radiotapok-in-game-test) with quality 9 and −10.5 dB applied to the seven Блицкриг tracks.

Stage 9 adds background export estimates, reuse of verified conversions and loudness measurements, parallel audio processing, FMOD loop points, virtualized translation rows, and safeguards for imported scripts and project versions. The [Stage 9 notes](Vic3ModManager/README.md#stage-9) describe cache behavior and recovery.

- [Current desktop application and build instructions](Vic3ModManager/README.md)
- [Cross-platform migration plan](CROSS_PLATFORM_PLAN.md)
- [Per-track audio tuning and FMOD preview plan](AUDIO_TUNING_PLAN.md)
- [Bundled FFmpeg build and packaging instructions](packaging/ffmpeg/README.md)
- [Original implementation inventory](IMPLEMENTATION.md)

## Original Windows release

Vic3ModManager is a tool designed to enhance the Victoria 3 gaming experience by allowing users to easily create and manage custom music mods. This tool streamlines the mod creation process, making it accessible for newcomers and those who don't want to spend much time doing routine things.

### Features
* Simple music mod generation
* Possibility to gather songs in albums
* Automatic transliteration from cyryllic for song and album titles
* PNG, JPG and  DDS cover images support (preview only and export)
* MP3 to OGG conversion (FFMPEG support)
* Project saving system
* Localization system

### WORK IN PROGRESS
* UI improving (constantly ipmroving)

### Legacy Windows requirements

Only the original WPF release requires .NET Framework 4.7.2. For MP3 conversion in that release, place `ffmpeg.exe` in `ffmpeg` or `ffmpeg/bin` beside the application. For the experimental build, see [System requirements](#system-requirements).

### Usage
- Fill starting form to create the mod
- Click "Create" button and you will be redirected to Music Manager page
- In "Albums" section click "Create new" button
- Then you are able to add new songs (you can choose multiple at the same time)
- You can write Title for your Album or Collection
- Also you can choose a cover image by pressing on vinyl disk icon (.jpeg, jpg, png and dds are supported)
- After you've done with the music you can go to Localization Manager page via navigation on the top of app
- At the Localization Manager you can add new localizations
- When you ready you can export your mod at Export page
- All you have to do is press export and wait for message that everything is done.

Done! You can find the mod in game launcher and play with it.

### Short-term plans
* FFMPEG-executable auto-download (Not started yet)
* HOW TO USE Tutorial (Not started yet)
* Ability to add mod thumbnail

### Long-term plans or brainstorm
* Agitator manager
* Event manager
* Decision manager
