# Cross-platform migration plan

**Status as of 2026-12-28.** The Linux AppImage passed 186 native Wayland checks, and all 74 regression tests passed on Linux. The mod author confirmed [RadioTapok playback in Victoria 3](AUDIO_TUNING_PLAN.md#radiotapok-in-game-test) after tuning the seven Блицкриг tracks. The Windows x64 build and archive checks passed. Native Windows testing and launcher thumbnail verification remain open.

Development takes place on `experimental`, using the [implementation baseline](IMPLEMENTATION.md) at commit `991862b`. See the [Wayland proof of concept](prototypes/WaylandProbe/README.md), [portable core results](Vic3ModManager.Core/README.md), and [desktop application preview](Vic3ModManager/README.md).

## Target

- **Linux:** CachyOS x86-64, KDE Plasma on Wayland (KWin), using the native Wayland protocol. Distribute a self-contained Linux executable and an `.AppImage` built from the same output.
- **Windows:** Windows 11 x64, with a self-contained `Vic3ModManager.exe` and its runtime dependencies distributed as a ZIP. Windows 10 compatibility can be assessed separately.
- **Shared source:** retain C#, XAML, the four existing pages, project data, workflow and exported mod structure. Build platform-specific executables from one desktop application project.

The Linux executable will be an ELF apphost with the .NET runtime bundled alongside the application assemblies. AppImage provides a single distributable file containing that output. Native AOT compilation can be considered later if there is a measured need.

## Framework decision

The current project targets .NET Framework 4.7.2 and uses WPF. Microsoft's modern .NET WPF implementation also requires Windows. Moving to a modern target framework is necessary, and the UI needs a cross-platform framework. [Microsoft WPF overview](https://learn.microsoft.com/en-us/dotnet/desktop-wpf/overview/index).

### Alternatives

| Framework | Fit for the existing C#/XAML project | Direct Wayland on KDE | Assessment |
| --- | --- | --- | --- |
| **Avalonia UI 12.x (12.1 or later)** | High. Familiar XAML layouts, data binding, controls, events and C# code-behind. Styles, properties, navigation and platform APIs need porting. | Official opt-in Wayland backend, still early in development. | **Preferred.** MIT-licensed core and a relatively direct migration path. [WPF migration](https://docs.avaloniaui.net/docs/migration/wpf), [Linux backend](https://docs.avaloniaui.net/docs/platform-specific-guides/linux), [license](https://github.com/AvaloniaUI/Avalonia/blob/main/licence.md). |
| Avalonia XPF | Very high. Provides a WPF-compatible runtime designed to retain existing UI code. | Desktop Linux supported. Direct Wayland and the exact application dependencies would require a compatibility trial. | Commercial licensing makes it a less attractive fit for this MIT-licensed project. [XPF documentation](https://docs.avaloniaui.net/xpf/). |
| Uno Platform | Moderate. C# and XAML are retained, but UI APIs follow WinUI, requiring a more substantial control and markup migration. | Its published Linux specifications list X11 and framebuffer. | Less suitable for the direct Wayland requirement. [WPF migration](https://platform.uno/docs/articles/wpf-migration.html), [supported platforms](https://platform.uno/docs/articles/getting-started/requirements.html). |
| Eto.Forms | Moderate. Reuses C# models and services, with a different UI abstraction over GTK on Linux and WPF/WinForms on Windows. | GTK can run under Wayland. Verify the actual backend, dialogs and custom controls. | Practical fallback if the Avalonia native backend cannot meet the requirements. The UI would need substantial rewriting. [Supported platforms](https://eto.picoe.ca/docs/quickstart/supported-platforms/), [GTK Wayland support](https://docs.gtk.org/gtk3/wayland.html). |
| Qt 6 / PySide6 | Low. Qt Widgets or QML can implement this workflow with strong Linux desktop integration, but adoption through C++ or Python would require rewriting or bridging the existing C# application logic. | Qt has a Wayland platform backend. | An alternative if direct Wayland integration outweighs source reuse. [Qt platforms](https://doc.qt.io/qt-6/supported-platforms.html), [Qt Wayland client](https://doc.qt.io/qt-6/qtwaylandclient-index.html), [Qt for Python](https://doc.qt.io/qtforpython-6/). |
| .NET MAUI | Moderate for C# but uses its own XAML and controls. | Linux desktop is outside Microsoft's supported platform list. | Unsuitable for the chosen desktop targets. [MAUI platform support](https://learn.microsoft.com/en-us/dotnet/maui/supported-platforms). |

### Recommended stack

Use **Avalonia UI 12.x** with **.NET 10 LTS** (`net10.0`), pinned to matching stable Avalonia package versions with direct Wayland support. Avalonia 12 recommends .NET 10, and Microsoft's LTS support extends to November 2028. Basic WPF XAML concepts transfer, which suits the existing application's relatively small UI (15 XAML files, including its app and shared theme). [Avalonia 12 migration notes](https://docs.avaloniaui.net/docs/avalonia12-breaking-changes), [.NET support policy](https://dotnet.microsoft.com/en-us/platform/support/policy).

**Native Wayland is the first technical checkpoint.** Avalonia 12.1 introduced `Avalonia.Wayland` and `UseWayland()`. The backend is explicitly selected on Linux, while Windows uses standard platform detection. The current Wayland implementation has gaps, including KDE window icons and global menus. CachyOS is Arch-based and falls outside Avalonia's regularly tested Linux distributions. Actual testing on CachyOS/KWin is required before committing to the full migration. A failure of an essential native Wayland capability should prompt evaluation of the GTK-based Eto.Forms or Qt alternatives. [Avalonia Linux guide](https://docs.avaloniaui.net/docs/platform-specific-guides/linux), [support tiers](https://docs.avaloniaui.net/docs/supported-platforms).

## Proposed solution structure

Keep the existing solution and application project names, page names, control names and assets wherever practical. The portable code can move into one small class library so it builds and can be tested independently of the desktop UI. Reuse existing classes first and introduce view models incrementally where state management benefits from them.

```text
Vic3ModHelper/
├── Vic3ModManager.sln
├── Vic3ModManager/              # Shared Avalonia desktop app (net10.0)
│   ├── Vic3ModManager.csproj
│   ├── Program.cs               # Desktop startup and backend selection
│   ├── App.axaml(.cs)
│   ├── Windows/
│   ├── Pages/                   # Home, MusicManager, LocalizationManager, Export
│   ├── Controls/
│   ├── Themes/
│   └── Icons/
├── Vic3ModManager.Core/         # Shared C# library (net10.0)
│   ├── Mod.cs, MusicAlbum.cs, Song.cs, ModData.cs
│   ├── LocalizableTextEntry.cs, Translation.cs, GameLanguages.cs
│   ├── ModManager.cs, AppConfig.cs
│   └── Essentials/             # Export, media conversion, string formatting
├── Vic3ModManager.Tests/        # Cross-platform core regression tests
└── packaging/                  # AppDir/AppImage and Windows ZIP packaging
```

The desktop project will reference Core. Keep WPF-dependent preview rendering and dialog controls in the desktop project. Move file storage, audio metadata reading, DDS encoding and export generation into Core with ordinary .NET inputs and results. The existing model and JSON property names should remain compatible with saved projects. A full MVVM conversion can follow incrementally as new features require it.

## Required changes

### UI migration

Port the existing layout and interaction design as closely as possible using Avalonia equivalents.

| Existing WPF API or pattern | Migration approach |
| --- | --- |
| `.xaml` and WPF SDK | `.axaml`, Avalonia Desktop packages, modern .NET SDK, a `Program.cs` entry point and `IClassicDesktopStyleApplicationLifetime`. |
| `Window`, `UserControl`, `Grid`, `StackPanel`, `TextBox`, `Button` | Avalonia equivalents. Reuse grid structure, labels and existing interaction design. |
| `Page` / `Frame`, `RequestPageChange` | A shared page host using `ContentControl` with the existing page factories or navigation state. |
| `DependencyProperty` | Avalonia `StyledProperty` or `DirectProperty`. |
| Mouse events, routed events, `Dispatcher` | Avalonia pointer events, routed events and `Dispatcher.UIThread`. |
| WPF resource styles, triggers and storyboards | Avalonia style selectors, pseudoclasses, transitions and animations. |
| `pack://application:,,,/Icons/...` | Bundled `AvaloniaResource` assets and `avares://` URIs. Preserve the PNG icon files. |
| WPF `MessageBox` and `CustomMessageBox` | A small reusable owner-modal Avalonia dialog, using the existing conversion choices. |
| `Microsoft.Win32.OpenFileDialog`, `Ookii.Dialogs.Wpf` | Avalonia `StorageProvider` async file and folder pickers. Validate native KDE portal behavior and local file selection. |
| WPF `BitmapImage`, `BitmapSource`, `WriteableBitmap` | Avalonia bitmap types or a shared pixel-buffer conversion, respecting the DDS decoder's pixel format and stride. |

Follow the [WPF-to-Avalonia migration guide](https://docs.avaloniaui.net/docs/migration/wpf) and [storage picker documentation](https://docs.avaloniaui.net/docs/services/storage/storage-provider).

### Dependency and media migration

| Existing dependency | Plan |
| --- | --- |
| Newtonsoft.Json 13.0.3 | Retain Json.NET, since it supports modern .NET. Preserve JSON behavior, test legacy data and choose a supported package release. [Package](https://www.nuget.org/packages/Newtonsoft.Json/13.0.3). |
| TagLibSharp 2.3.0 | Retained for audio metadata, with NVorbis 0.10.5 used for OGG Vorbis durations after an actual TagLibSharp failure in RadioTapok. Both work with modern .NET without requiring external FFmpeg for this metadata operation. [TagLibSharp](https://www.nuget.org/packages/TagLibSharp/2.3.0), [NVorbis](https://www.nuget.org/packages/NVorbis/0.10.5). |
| FFMpegCore 5.1.0 | Milestone 4.4 replaces the wrapper with an asynchronous .NET process adapter for the existing FFmpeg command. The adapter passes each argument separately, captures diagnostics, checks exit codes, and terminates the child process on cancellation. It uses platform-specific executable names and supports configured, bundled and PATH installations. [Package](https://www.nuget.org/packages/FFMpegCore/5.1.0). |
| Pfim 0.11.2 | Retain DDS decoding. Replace the WPF-specific bitmap construction with a portable preview adapter. [Pfim](https://github.com/nickbabcock/Pfim). |
| CSharpImageLibrary 4.2.0 | Milestone 4.4 uses SkiaSharp 3.119.4 for PNG/JPEG decoding and BCnEncoder.Net 2.3.0 for single-level, uncompressed BGRA DDS encoding. The resulting legacy ARGB8888 header matches the original RadioTapok covers, preserves alpha and dimensions, and is readable by Pfim. In-game verification continues in milestone 6. [Current package](https://www.nuget.org/packages/CSharpImageLibrary/4.2.0), [BCnEncoder.NET](https://github.com/Nominom/BCnEncoder.NET). |
| Ookii.Dialogs.Wpf 5.0.1 | Remove following the migration to Avalonia's storage picker. |

FFmpeg discovery accepts a configured binary directory (or its `bin` subdirectory), application and legacy `ffmpeg` folders, and executables on `PATH`. It checks `ffmpeg` and `ffprobe` on Linux and their `.exe` counterparts on Windows, including availability of `libvorbis`. A configured directory is treated as an explicit choice and errors are reported in Settings and by the core exporter. Vorbis conversion now uses an adjustable VBR quality setting (default 9) and fixed gain (default −2 dB), discards non-audio streams and source metadata, and verifies that the output contains a readable Vorbis stream. Existing Vorbis tracks are copied byte-for-byte. The development previews currently use an optional system/user-supplied FFmpeg. OGG copying and PNG/JPEG/DDS cover preparation work independently of FFmpeg.

### Bundle FFmpeg in release packages

The FFmpeg bundling portion of milestone 7 is implemented with platform-specific `ffmpeg` and `ffprobe` executables in the Linux AppImage, Linux binary archive and Windows ZIP. The existing `FfmpegTools` discovery already checks the application's `ffmpeg/` and `ffmpeg/bin/` directories before PATH when automatic discovery is enabled. Keep the configured directory override for users who supply their own build.

The [bundled FFmpeg recipe](packaging/ffmpeg/README.md) builds pinned FFmpeg 9.1 with libvorbis 1.3.7 and libogg 1.3.6 from checksummed upstream source archives. The LGPL configuration now enables native audio decoders, local media demuxers and parsers, and the libvorbis encoder, with GPL, nonfree and network components disabled. It supports FLAC and other audio formats and extracts audio from video containers. The Linux executables use glibc and libm, and the Windows executables use standard Windows system DLLs. Both include the codec libraries statically. [FFmpeg downloads](https://ffmpeg.org/download.html), [Vorbis encoder documentation](https://ffmpeg.org/ffmpeg-codecs.html#libvorbis).

The package includes applicable license notices and build configuration. The corresponding source archive `Vic3ModHelper-FFmpeg-9.1-source.tar.gz` accompanies the release binaries. [FFmpeg licensing guidance](https://ffmpeg.org/legal.html).

The local converter remains an offline child process, preserving the existing cancellation, diagnostics and source-file workflow. Direct FFmpeg library bindings would also require native libraries for both operating systems. A hosted conversion API would require sending audio over the network and would add a service dependency. The packaged native Wayland smoke test passed with PATH set to a nonexistent directory and an empty FFmpeg preference. All 51 core tests passed using the bundled Linux converter. The Windows converter completed an MP3-to-Vorbis conversion under Wine in an isolated container. Native Windows app acceptance and automated release jobs remain pending.

### Files, settings and paths

Keep the logical `Mods` project collection and `config.json` formats while placing writable files in OS-appropriate user directories. AppImage's mounted application resources are read-only.

| Purpose | Linux | Windows |
| --- | --- | --- |
| Settings | `${XDG_CONFIG_HOME:-~/.config}/Vic3ModHelper/config.json` | `%APPDATA%/Vic3ModHelper/config.json` |
| Saved projects | `${XDG_DATA_HOME:-~/.local/share}/Vic3ModHelper/Mods/` | `%APPDATA%/Vic3ModHelper/Mods/` |
| Conversion cache | `${XDG_CACHE_HOME:-~/.cache}/Vic3ModHelper/` | `%LOCALAPPDATA%/Vic3ModHelper/Cache/` |
| Game export directory | Detect the native installation's local user data, initially look for `~/.local/share/Paradox Interactive/Victoria 3/mod`, and allow browsing or a remembered custom path. Verify the detected location against the installed launcher. | Preserve the existing default under the user's Documents folder and allow custom destinations. |

Use `Path.Combine` for filesystem paths and explicit forward slashes where Victoria 3's scripts require them. Handle case-sensitive file extensions and filename/ID collisions. Keep the existing game export tree and content rules as the baseline, using generated files and game-launcher testing to verify compatibility. [XDG base directory specification](https://specifications.freedesktop.org/basedir/latest/).

Support importing the legacy `./Mods/*.json` and `./config.json` files. Preserve existing project structure iteration 5 where possible, and verify migrations against fixtures. For projects copied between operating systems, provide a way to locate missing original tracks and cover files, including legacy Windows absolute paths. Save changes safely after successful migration and retain original files.

### KDE Wayland integration

Use `Avalonia.Wayland` in the same project, selected by the Linux startup path in `Program.cs`. Start the Windows app with `UsePlatformDetect()`. Keep the rest of the pages and backend services shared. The Linux target uses direct Wayland and requires a working Wayland session. XWayland is outside the requested release scope.

- Validate window startup, resize, maximize and close behavior, keyboard focus, tooltips, context menus and modal dialogs under KWin.
- Confirm `StorageProvider` reads audio, cover, project and destination selections through the KDE desktop portal (`xdg-desktop-portal` and `xdg-desktop-portal-kde`). Test canceled selections and files on external or mounted drives.
- Test fractional KDE scaling (100%, 125%, 150% and 200%), mixed-DPI displays where available, long filenames, Cyrillic and other localization text, clipboard input and scrollable lists.
- Verify AppImage launch from Dolphin and an application-menu desktop entry in addition to terminal launch. Test `.desktop` icon integration separately from the native backend's window-icon limitation.

## Implementation milestones

Complete each milestone on `experimental` with a runnable build or a concrete verification result. The first milestone reduces the largest framework uncertainty before the full UI port.

| Milestone | Work | Completion condition |
| --- | --- | --- |
| 1. Native Wayland proof of concept | Install or provision the .NET 10 SDK. Create a minimal Avalonia window using the Wayland backend. Include a text field, scrolling list, modal dialog, open/save/folder pickers and preview image. Publish for both RIDs and package a basic Linux AppImage. | App launches directly in the actual KDE Wayland session and essential controls/dialogs work. Windows build succeeds and launches in Windows. Choose the framework only after this check. |
| 2. Portable project logic | Extract models, JSON handling, language and string helpers, configuration paths and the portable portions of export. Add regression fixtures covering existing project JSON and representative exported files. Remove WPF calls from Core; report errors to the UI. Implement an existing music-mod importer, validated using RadioTapok (see below). | Core builds and fixture tests pass on Linux and Windows. Legacy projects and existing music mods can be loaded into the shared model. |
| 3. Application shell and Home | Convert startup, shared styles, main window, navigation, project chooser, save/load, metadata form, settings overlay and confirmation dialog. Add an existing-mod folder import action. | The same Avalonia application creates, saves, opens, imports and switches projects on both systems. |
| 4.1. Album management and Music Manager layout | Port the album list, editor and read-only track list. Create, select, rename and delete albums, preserve game identifiers and track metadata, and track unsaved project edits. | RadioTapok's three albums and 33 tracks appear correctly; creating, renaming, deleting, saving and discarding albums work. |
| 4.2. Track management | Add multi-file OGG/MP3 import, title editing, duration/format display, track removal and relinking of missing audio. Preserve the existing playback properties and create collision-free identifiers. | New tracks can be added to RadioTapok and edited, removed, saved and reopened independently of media conversion. |
| 4.3. Album covers | Port cover selection, replacement and previews for PNG/JPEG/DDS, including correct pixel formats and stride. Update album thumbnails and handle missing cover files. | Existing DDS covers display and image selection updates the saved project on Linux and Windows. |
| 4.4. Portable media conversion | Implement FFmpeg discovery and MP3-to-Vorbis conversion, portable PNG/JPEG-to-DDS encoding, conversion diagnostics and core exporter integration. | OGG/MP3 and PNG/JPEG/DDS inputs can be prepared for export on both systems and converted DDS is readable and game-compatible. |
| 5. Localization | Port editable language columns and fix the deletion/indexing problems documented in the baseline. Ensure keys and YAML are valid across languages. | Language add, rename, delete, save/reload and export produce consistent translations. |
| 6. Export | Port destination selection and progress UI. Await stages in order, validate inputs before producing files, handle conversion skips/errors, calculate completion from successful stage execution and restore UI after cancellation/failure. Verify matching references and output between platforms. | A complete mod with multiple albums, audio formats, covers and languages exports and works in Victoria 3. Repeated export and cancellation work correctly. |
| 7. Release builds | Create packaging scripts and automated Linux/Windows build jobs. Bundle pinned FFmpeg and ffprobe builds with Vorbis encoding and applicable source and license materials. Generate Linux binary archive, AppImage and Windows ZIP from self-contained publish directories with versioned filenames. | Clean-machine startup, offline bundled MP3 conversion and regression checks pass for both platform artifacts, including the primary KDE Wayland environment. |

The [per-track audio tuning and FMOD preview plan](AUDIO_TUNING_PLAN.md) covers steps 8.1–8.5. Stage 8 implemented per-track overrides, verified preview reuse, a draggable A/B player using the game's own FMOD Core library, waveform and loudness analysis, and selective batch recommendations. The Linux package passed native Wayland tests. Windows x64 packaging passed. The [Stage 9 listening test](AUDIO_TUNING_PLAN.md#radiotapok-in-game-test) passed on Linux. Native Windows game-library playback and release licensing confirmation remain open.

[Stage 9](Vic3ModManager/README.md#stage-9) implements the performance and data-preservation work. The workflow at `.github/workflows/desktop.yml` builds the pinned FFmpeg bundles and runs the desktop checks on Linux and Windows. The separate AppImage packaging script still uses local appimagetool and runtime inputs.

The parts with the highest uncertainty are direct Wayland integration, DDS encoding compatibility and export stability. The existing model and serializer code are substantially more reusable than the UI. Defer unrelated expansion into other mod types and major visual redesign until music-mod parity is reached.

## Existing music-mod import and RadioTapok test fixture

The legacy `ModManager.LoadMod` reads the application's own JSON project format. `ModExporter` generates a complete Victoria 3 mod folder. Importing an existing game mod folder is a new feature needed to recover an editable project from an already exported or subscribed music mod.

RadioTapok is an existing mod created by the user with Vic3ModManager and subscribed through Steam Workshop. Inspected on 2026-12-20, its workshop ID is `3104105914` and its mod metadata version is `1.5`. On the current CachyOS installation, Steam uses the Flatpak data directory. The mod is located at:

```text
~/.var/app/com.valvesoftware.Steam/.local/share/Steam/steamapps/workshop/content/529340/3104105914/
```

The actual native game user-data directory for this installation is `~/.var/app/com.valvesoftware.Steam/.local/share/Paradox Interactive/Victoria 3/`. Include Flatpak Steam locations in detection alongside standard Steam and user-selected directories.

| Album ID | Track count | Cover |
| --- | ---: | --- |
| `Epoch_of_Empires` | 8 | `Epoch_of_Empires.dds` |
| `Legacy` | 9 | `Legacy.dds` |
| `Covers` | 16 | `Covers.dds` |
| Total | 33 | 3 DDS files |

The source contains `.metadata/metadata.json`, `music/RadioTapok_music.txt`, `music/music_player_categories/RadioTapok_categories.txt`, 33 OGG files, three DDS covers, an English and a Russian localization file, and `thumbnail.png`. The two text scripts contain the Vic3ModManager generation marker. All 33 category references resolve to distinct music definitions and existing audio files. Each localization file contains all 36 expected keys (three albums and 33 tracks), with no missing or extra keys in this fixture. The source is approximately 109 MiB including the media.

Importer requirements:

- Read mod metadata from `.metadata/metadata.json` and preserve existing name, version and description.
- Parse Paradox-style music definitions and category blocks, including BOMs, comments, quoted values and multiple entries. Resolve ordered album/category membership, localization keys, audio paths and playback properties. The album and track identifiers must be retained for re-export.
- Read language headers and translated album/track names from the localization files. Support the UTF-8 BOM and line endings found in the existing export. Handle valid differences between a music definition ID and its display-name localization key.
- Locate DDS covers by category ID, read track durations from the actual audio, and report missing or inconsistent references. Preserve additional mod resources such as the existing thumbnail during round-trip export.
- Build an editable `Mod` project and save it in the application's JSON format. Import the subscribed folder as a source and export edits to a separate local mod directory so the subscribed Workshop copy can continue to be managed by Steam.

Acceptance for RadioTapok: import all three albums, 33 tracks, two languages and three covers, preserving order and existing identifiers. Add a new track through the music manager, save/reload the project, then export to a separate destination. Check that the original 33 tracks and their localization remain present, the new track is referenced correctly, and the mod appears in the Victoria 3 launcher. Use the existing Workshop installation for local integration tests and small synthetic text/media fixtures for automated repository tests.

## Build and packaging design

After the Avalonia migration, standard .NET CLI publishing should produce both platform payloads using the same project. These are intended commands for the future converted project.

```bash
dotnet publish Vic3ModManager/Vic3ModManager.csproj -c Release -r linux-x64 --self-contained true -o artifacts/linux-x64
dotnet publish Vic3ModManager/Vic3ModManager.csproj -c Release -r win-x64 --self-contained true -o artifacts/win-x64
```

Publish self-contained directory builds first, leaving assembly trimming disabled while JSON reflection and UI bindings are verified. Preserve all runtime/native libraries. Users should be able to launch the distributed application without installing the .NET SDK or runtime. Some Linux system libraries and a suitable desktop environment remain necessary. [Microsoft publish command](https://learn.microsoft.com/en-us/dotnet/core/tools/dotnet-publish), [Avalonia Linux deployment](https://docs.avaloniaui.net/docs/deployment/linux).

### Linux AppImage

Stage the self-contained Linux publish output into `AppDir/usr/bin/` together with its native libraries in their expected relative locations. Add a relocatable `AppRun` launcher, the `Vic3ModHelper.desktop` file and an application icon, then use `appimagetool` to generate `Vic3ModHelper-<version>-linux-x86_64.AppImage`.

Build on a reproducible Linux environment with a suitable glibc baseline, such as a supported Ubuntu LTS release, and perform acceptance testing on CachyOS. Check shared library resolution, permissions on the apphost, native Wayland libraries, and normal AppImage startup. Test FUSE availability and the AppImage's extraction/run fallback. Keep a versioned `.tar.gz` of the same publish directory as a second Linux distribution option. [AppDir specification](https://docs.appimage.org/reference/appdir.html), [AppImage packaging best practices](https://docs.appimage.org/reference/best-practices.html), [FUSE troubleshooting](https://docs.appimage.org/user-guide/troubleshooting/fuse.html).

### Windows binaries

Zip the full `artifacts/win-x64/` directory into `Vic3ModHelper-<version>-win-x64.zip`, including `Vic3ModManager.exe`, DLLs and native dependencies. Verify launch on a Windows machine without the .NET SDK. The first release can use this portable directory format. A Windows installer or single-file executable can be added later if wanted.

### Automated builds

Use an ordinary GitHub Actions build matrix for Linux and Windows with the pinned .NET SDK, `dotnet restore`, `dotnet build`, `dotnet test`, and RID-specific publishing. Produce the versioned platform archives and AppImage from a dedicated packaging job. Keep actual KDE Wayland session testing as an explicit acceptance step, because a successful headless build cannot validate KWin-specific behavior.

## Release acceptance checks

- Linux binary and AppImage launch in CachyOS KDE Wayland with native Wayland confirmed. Windows x64 executable launches independently with the bundled runtime.
- Home, Music Manager, Localization Manager and Export are usable with the same workflow and feature coverage as the baseline.
- Existing iteration-5 projects load and preserve album, song, language and playback fields. Settings and saved projects survive restart and moving the application installation.
- Missing media, invalid projects, an empty mod, missing FFmpeg and conversion failures produce actionable messages. Missing sources can be relinked.
- OGG copying, MP3-to-Vorbis conversion, DDS previews, PNG/JPEG-to-DDS export, multilingual localization and export cancellation succeed. Re-exporting does not leave stale references.
- Exported mod files have matching paths, categories, IDs and localization values on both platforms. Validate in the Victoria 3 launcher and in-game music player.
- Opening dialogs, entering text, scrolling, window management and fractional scaling work under KWin in the packaged application.

## Earlier verification through milestone 7

The framework alternatives and package compatibility were researched against official documentation and package metadata. On CachyOS, the [Wayland prototype](prototypes/WaylandProbe/README.md) validated direct Wayland startup, core UI controls, picker cancellation and AppImage launch. The [portable core](Vic3ModManager.Core/README.md) passed the 51 regression tests available at milestone 6, including the real RadioTapok import, project persistence, byte-preserving media round-trip, disposable add-track export and album editing. The [main Avalonia app](Vic3ModManager/README.md) connects project discovery and folder import to the Home page and displays the actual album and track data in Music Manager. Native Wayland smoke tests verified album creation, selection, renaming, save, delete/cancel, final-album deletion and discard/cancel on project switching. Milestone 4.2 adds batch OGG/MP3 import, unique identifiers and export paths, localized title edits, audio relinking and track removal. Native Wayland smoke tests exercised these operations in a temporary RadioTapok project, including save and reload, missing audio, confirmation dialogs and discarding title edits. The original 33 tracks were retained. Milestone 4.3 adds PNG/JPEG/DDS cover selection, album thumbnails, selected-cover previews with original dimensions, replacement and removal, plus missing and unreadable-cover placeholders. Tests verify RGB24 row padding, RGB32 and DX10 alpha, RGB565, DXT1 and truncated input. All three original RadioTapok DDS covers rendered in the native Wayland application. The temporary project passed PNG/JPEG replacement, save/reload, discard, missing and corrupt cover handling and restoration of the original DDS. Milestone 4.4 adds FFmpeg discovery and settings, async MP3-to-Vorbis conversion, portable PNG/JPEG-to-DDS conversion, per-file preparation progress and transactional staging. The mixed RadioTapok integration export contains five albums and 35 tracks, preserves the original 33 audio files and three DDS covers byte-for-byte, and includes the two temporary test tracks and two generated DDS covers. FFprobe identifies the converted MP3 as Vorbis (2.2 seconds), and file inspection and Pfim confirm the legacy ARGB8888 DDS layout. Tests exercise missing FFmpeg, invalid media and cancellation of an active converter, including removal of staged exports. The packaged native Wayland application passed the FFmpeg settings and conversion smoke tests. Milestone 5 ports Localization Manager with editable language columns, add/rename/delete dialogs, the union of album, track and extra localization keys, and consistent translation edits across shared references. Language identity uses the canonical game ID, and named custom languages and empty columns persist in iteration-5 project JSON. Missing localization values export with the key as fallback. Conflicting shared values require an edit before export, duplicate language IDs are rejected, and translated quotes, backslashes, line breaks and Unicode round-trip through YAML. RadioTapok displays 36 keys in its two original languages. The native Wayland smoke test verified adding a language, changing translations, renaming, save/reload, default-language synchronization, deletion/cancellation, discard, and a separate localized export of all 33 tracks. Milestone 6 connects the export page with native folder selection, remembered destination, current project metadata and title edits, MP3 conversion choices, per-file and stage progress, cancellation, and explicit confirmation before replacing an older export. The core validates source paths, game-ready audio and covers, identifiers and output collisions before staging. Skipping MP3 omits its category references, definitions and unreferenced localization keys. Repeat export publishes a complete new folder and removes stale files. A separate RadioTapok test mod exported by the native Wayland AppImage contains five albums, 35 tracks, two languages and five 800 × 450 DDS covers. The original 33 OGG files and three DDS covers match the Workshop source byte-for-byte, and both test tracks are verified as five-second Vorbis files. The 51 regression tests and packaged export smoke test passed, including failure/cancellation recovery and replacement. The local test mod was installed separately, but Victoria 3 startup was blocked by Vulkan and Steam runtime library errors before the launcher scan or in-game playback. Windows x64 packaging succeeded. The later Stage 9 test confirmed Linux playback in Victoria 3.

The FFmpeg bundling portion of milestone 7 is complete. `artifacts/step7/` contains the Linux AppImage (42.74 MiB), Linux binary archive (45.77 MiB), Windows ZIP (75.09 MiB) and matching FFmpeg source archive. Compared with milestone 6, the bundled MP3 conversion tools add 1.74 MiB to the AppImage and 1.92 MiB to the Windows ZIP. The actual AppImage passed the full RadioTapok import and mixed-media export smoke test using only its packaged FFmpeg executables.
