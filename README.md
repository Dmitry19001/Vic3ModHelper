# Vic3ModHelper

## Experimental branch

The desktop application has moved to Avalonia 12 and .NET 10. The Linux target is native Wayland on CachyOS/KDE, and the same project builds for Windows x64. The current preview supports creating, saving, opening, switching and importing music-mod projects, including installed Workshop mods. Home displays the selected installed mod’s thumbnail and the imported project’s preview image. Music Manager supports creating, renaming and deleting albums, importing multiple audio or video files (including FLAC, MP3, OGG, WAV, M4A, MP4 and WebM), editing their titles, relinking audio, removing tracks, and selecting, displaying and replacing PNG/JPEG/DDS album covers. The core export service now converts non-Vorbis audio and video soundtracks to Ogg Vorbis and PNG/JPEG to DDS with portable media preparation, FFmpeg discovery and cancellation. Localization Manager supports editing translated titles, adding built-in and custom languages, renaming and deleting languages, and saving and exporting localized projects. The Export page supports destination selection, audio conversion choices, progress and cancellation, and confirmed replacement of existing exports. The Linux native Wayland and Windows x64 previews include a compact FFmpeg 9.1 bundle for offline media conversion. The [desktop workflow](.github/workflows/desktop.yml) builds and checks both packages. The mod author confirmed [RadioTapok playback in Victoria 3 on Linux](AUDIO_TUNING_PLAN.md#radiotapok-in-game-test) with quality 9 and −10.5 dB applied to the seven Блицкриг tracks. Native Windows acceptance remains pending.

Select **Music Manager → Audio tuning…** to compare the original recording with the exact Ogg Vorbis candidate for export. Adjust quality and gain for each track, view the waveform, or analyze an album for high peaks. The player uses FMOD from your Victoria 3 installation. **Settings → Game audio preview…** opens a standalone player. Editing, FFmpeg analysis and export work without the game.

Stage 9 adds background export estimates, reuse of verified conversions and loudness measurements, parallel audio processing, FMOD loop points, virtualized translation rows, and safeguards for imported scripts and project versions. The [Stage 9 notes](Vic3ModManager/README.md#stage-9) describe cache behavior and recovery.

- [Current desktop application and build instructions](Vic3ModManager/README.md)
- [Cross-platform migration plan](CROSS_PLATFORM_PLAN.md)
- [Per-track audio tuning and FMOD preview plan](AUDIO_TUNING_PLAN.md)
- [Bundled FFmpeg build and packaging instructions](packaging/ffmpeg/README.md)
- [Original implementation inventory](IMPLEMENTATION.md)

## Original Windows release

Vic3ModManager is a tool designed to enhance the Victoria 3 gaming experience by allowing users to easily create and manage custom music mods. This tool streamlines the mod creation process, making it accessible for newcomers and those who don't want to spend much time doing routine things.

## Features
* Simple music mod generation
* Possibility to gather songs in albums
* Automatic transliteration from cyryllic for song and album titles
* PNG, JPG and  DDS cover images support (preview only and export)
* MP3 to OGG conversion (FFMPEG support)
* Project saving system
* Localization system

## WORK IN PROGRESS
* UI improving (constantly ipmroving)

## Installation and Setup
Currently you can clone the repository and build it yourself or download one of the releases.
Requirements for launch:
- .NET Framework 4.7.2
- [FFMPEG](https://ffbinaries.com/downloads) executable either in the ./ffmpeg or ./ffmpeg/bin directory for MP3 to OGG conversion (optional, but the game supports only .ogg music).

## Usage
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

## Short-term plans
* Multiple language support (Not started yet)
* FFMPEG-executable auto-download (Not started yet)
* HOW TO USE Tutorial (Not started yet)
* Ability to add mod thumbnail

## Long-term plans or brainstorm
* Agitator manager
* Event manager
* Decision manager
