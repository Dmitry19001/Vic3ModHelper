# Portable application core

Milestone 2 of the [cross-platform migration plan](../CROSS_PLATFORM_PLAN.md) introduced `Vic3ModManager.Core`, a .NET 10 class library for Linux and Windows. In milestone 3, the [Avalonia desktop application](../Vic3ModManager/README.md) references this library directly for all active project and configuration workflows.

## Implemented services

| Component | Responsibility |
| --- | --- |
| `UiText` | Loads [English, Russian and Finnish messages](Interface.json) from the assembly. Each message uses the same numbered format fields in every language. The desktop app and FMOD helper share the selected interface language. |
| `AudioTuning` | Resolves per-field quality and gain inheritance, synchronizes shared game paths, and estimates output sizes. Optional `Mod.AudioDefaults` and `Song.Tuning` preserve compatibility with iteration-5 projects. |
| `AudioRenderCache` | Identifies full Vorbis renders by source contents, encoder binary, stream and effective settings. Verifies the rendered file digest before reuse. Prunes cached renders to 512 MiB after export or when the player closes. |
| `AudioAnalysis` | Streams floating-point PCM into 50 ms waveform windows, measures true peak and LUFS via FFmpeg, requests offline game decoder measurements, and suggests fixed gain. |
| `VictoriaGameDiscovery`, `FmodPreviewClient`, `FmodHost` | Finds installed game runtimes, checks the x64 binary and FMOD API, and isolates real-time playback and offline decoding in child processes. |
| Models | Existing `Mod`, `MusicAlbum`, `Song`, `LocalizableTextEntry`, `Translation`, language and game metadata classes. The iteration-5 JSON property names are retained. Optional properties preserve imported game definition IDs, relative music paths, metadata, extra files, extra localization entries, registered languages and a named custom default language. |
| `ApplicationPaths` | OS-specific configuration, projects and cache paths. Victoria 3's native and Flatpak Steam game-data directory detection on Linux, and the Documents-based default on Windows. |
| `ProjectStore`, `ModManager` | Project listing, JSON load/save, legacy directory lookup, migration backup, safe file writes, active project and switching state. Errors are returned as exceptions for the UI to present. |
| `AppConfig` | JSON settings in the user's configuration directory with legacy settings migration and optional `FfmpegDirectory` and `ExportDirectory` preferences. |
| `ModImporter` | Read existing music-mod folders, parse Paradox music/category scripts and localization, resolve source audio and cover paths, extract durations, retain metadata and additional files, and produce an editable project plus diagnostics. |
| `ModExporter`, `ExportDestination` | Validate project references, game-ready media and safe destination paths, write metadata, definitions, categories and localization, and prepare audio/video sources, PNG/JPEG/DDS and additional resources in staging. Supports skipping tracks that require audio conversion, cancellation, per-stage progress and explicitly authorized full replacement of an existing destination. |
| `FfmpegTools`, `AudioConverter` | Locate and check FFmpeg and ffprobe from configured/bundled/PATH locations, verify `libvorbis`, asynchronously extract and convert audio streams to Vorbis, report process errors, and terminate conversion on cancellation. |
| `CoverConverter` | Decode the original PNG/JPEG pixels using SkiaSharp and encode single-level legacy ARGB8888 DDS with BCnEncoder.Net, retaining original dimensions and alpha. |
| `AudioMetadata` | Read Ogg Vorbis durations with NVorbis and ordinary MP3 durations with TagLibSharp. FFprobe identifies the first audio stream and duration of other media files. |
| `DdsCoverDecoder` | Decode the top-level DDS cover into a portable BGRA pixel buffer using Pfim 0.11.2. Handles common RGB/RGBA, packed RGB, decoded compressed surfaces, padded rows and opaque or alpha-bearing DX10 layouts. |
| `MusicAlbumEditor` | Create albums with unique category and localization identifiers, rename the title translation for the project's default language, and remove an album from the project. Its original IDs, other translations, sources and track fields are retained during title edits. |
| `MusicTrackEditor` | Import supported local audio and video files with unique definition IDs, localization keys and game audio paths, report per-file failures, rename track titles, relink audio and remove category membership. Shared localization keys and audio references are updated consistently across albums. |
| `LocalizationEditor`, `GameLanguages` | Collect unique keys and the union of project languages, edit translations across all references to a key, manage language columns by canonical game identifier, and retain project-default language selection. |

The core has no WPF dependency. The active Avalonia application uses `ProjectStore`, `AppConfig`, `ModManager`, `InstalledModDiscovery` and `ModImporter`. The portable exporter prepares game-ready media, including converting non-Vorbis audio and PNG/JPEG sources, in staging. FFmpeg and ffprobe handle other audio codecs and audio streams in video containers. The milestone-7 application previews include compatible FFmpeg and ffprobe executables, discovered automatically from the application directory. See the [bundle recipe](../packaging/ffmpeg/README.md). Milestone 6 connects the desktop export page, conversion confirmation, progress display, cancellation and safe repeat export.

## Use the importer

```csharp
using Vic3ModManager;
using Vic3ModManager.Essentials;

var importer = new ModImporter();
ModImportResult result = importer.Import(existingModFolder);

foreach (string warning in result.Warnings)
    Console.WriteLine(warning);

var store = new ProjectStore(ApplicationPaths.ForCurrentUser().ProjectsDirectory);
store.Save(result.Project);
await new ModExporter().ExportAsync(result.Project, separateExportFolder,
    ffmpegDirectory: AppConfig.Instance.FfmpegDirectory);
```

`ModImporter` reads the existing source in place and retains absolute source-media paths. The original directory is never used as the export destination in this workflow. The import grammar supports the generated music definitions, category memberships, supported playback fields, and quoted localization values. Extra localization entries and additional files, such as thumbnails, are retained. `ModThumbnail` locates `.metadata/thumbnail.png` for installed mods and saved imported projects, falling back to the root `thumbnail.png`. Export preserves both thumbnail files and copies a root-only thumbnail into the launcher metadata directory, without changing the existing project format. More specialized gameplay properties in music definitions are outside this model's current coverage.

## Build and regression tests

From the repository root with .NET 10 installed:

```bash
dotnet build Vic3ModManager.Core/Vic3ModManager.Core.csproj -c Release
dotnet test Vic3ModManager.Tests/Vic3ModManager.Tests.csproj -c Release
dotnet build Vic3ModManager.Tests/Vic3ModManager.Tests.csproj -c Release -r win-x64
```

The tests include short generated silence OGG and MP3 fixtures and small temporary mod folders. They cover legacy project and configuration migration, identifier formatting, music and localization parsing, imported IDs that differ from localization keys, shared track references, extra metadata/resources, adding a new track, invalid paths, missing audio and existing destination protection.

An optional integration test runs against the user's real RadioTapok subscription. Set the source directory to the actual downloaded Workshop folder. An optional artifact directory retains the recovered JSON project and a separate, unchanged-content re-export for inspection.

```bash
export VIC3_TEST_MOD_DIRECTORY="$HOME/.var/app/com.valvesoftware.Steam/.local/share/Steam/steamapps/workshop/content/529340/3104105914"
export VIC3_TEST_ARTIFACTS_DIRECTORY="$PWD/artifacts/radiotapok-import"
dotnet test Vic3ModManager.Tests/Vic3ModManager.Tests.csproj -c Release
```

The integration test is skipped when `VIC3_TEST_MOD_DIRECTORY` is unset. Its temporary add-track experiment uses the generated silence fixture and a disposable export folder. The optional saved artifacts retain the original 33-track contents. Milestone 3 adds tests for metadata rename and conflict handling, safe external project previews and installed music-mod discovery. Milestone 4.1 adds tests for unique album identifiers, preserving translations and media when renaming, final-album deletion and restoring a saved project snapshot. Milestone 4.2 adds tests for batch OGG/MP3 import with filename collisions and invalid files, shared title and audio references, preservation of playback properties, relinking, removal and canceled imports. Milestone 4.3 adds nine DDS regression cases for RGB24 source and decoder stride, RGB32 alpha and opaque data, RGB565, DXT1 decompression, DX10 BGRA/BGRX and truncated input. Milestone 4.4 adds nine cases for media conversion, preserved shared definitions, optional FFmpeg, invalid input, process cancellation, staging cleanup, retry and the real mixed RadioTapok export. Milestone 5 adds seven regression cases for sparse and shared keys, language identity and persistence, duplicate and invalid names, default custom languages, escaped YAML, conflicting translations and real RadioTapok localization export. Milestone 6 adds eight regression cases for skipping MP3, empty export validation, repeat export cleanup, failure and cancellation recovery, invalid copied media, generated file collisions, source overlap and symlink protection, and progress through the publishing stage. All fifty-one tests passed on CachyOS on 2026-12-21.

## Milestone 2 verification (2026-12-20)

- All nine tests passed on CachyOS, including the actual RadioTapok integration test.
- Core and tests cross-compiled for `win-x64` with no warnings or errors. Running the tests on an actual Windows machine remains pending.
- The legacy WPF app cross-built from Linux after correcting its pre-existing undeclared `local` namespace in `Themes/Styles.xaml`. That project still has legacy compiler warnings.
- RadioTapok 1.5 imported with no warnings, preserving three albums, 33 OGG tracks, three DDS covers, English and Russian translations, playback fields, metadata and its thumbnail. Every original audio and cover file was verified byte-for-byte against the re-export. The track durations also matched independent FFprobe readings within a second.
- Saving and reloading the imported project succeeded. In a separate temporary export, adding one new test track produced a valid 34-track structure that the importer read successfully. The Workshop subscription was used as read-only source data.
- The original TagLibSharp OGG duration reader failed on an existing Vorbis stream in RadioTapok. The managed NVorbis decoder resolved the problem without requiring FFmpeg to import OGG-only mods. [NVorbis package](https://www.nuget.org/packages/NVorbis/0.10.5).

The saved local artifacts are under `artifacts/radiotapok-import/`, excluded from Git. The recovered `RadioTapok.json` is available for the next desktop migration milestone. This milestone checked the import and export round trip.

## Milestone 4.4 — portable media preparation (2026-12-21)

`ModExporter.ExportAsync` accepts a destination, optional FFmpeg binary directory, optional `IProgress<ExportMediaProgress>` and cancellation token. The existing synchronous `Export` entry point remains available. The default export behavior requires a new destination. Milestone 6 supports explicit replacement using `ModExportOptions`. Source media, imported identifiers, translations and playback fields are preserved. Valid Ogg Vorbis and DDS files are copied byte-for-byte. Other media files produce Vorbis in Ogg containers through FFmpeg, using their first audio stream. `ModExportOptions.VorbisQuality` and `ConversionGainDb` control conversion quality and fixed gain, with defaults of 9 and −2 dB. The source sample rate and channel count are preserved where the encoder supports them. PNG/JPEG files produce uncompressed ARGB8888 DDS with one top level, original dimensions and alpha. Failed or canceled conversion removes staging and keeps the final destination absent.

FFmpeg and ffprobe can be installed on PATH, placed in the application's `ffmpeg/` or `ffmpeg/bin/` directory, or configured using the directory that contains both executables. Windows uses `.exe` filenames. The configured directory is checked explicitly. Automatic discovery applies when it is empty. Image preparation and already game-ready media work without FFmpeg. The external tools are optional dependencies and are supplied by the system or user. The desktop Settings page exposes the directory and an installation check.

Set these variables to include actual MP3 conversion and the real mixed RadioTapok export in the regression suite:

```bash
export VIC3_TEST_FFMPEG_DIRECTORY=/usr/bin
export VIC3_TEST_MOD_DIRECTORY="$HOME/.var/app/com.valvesoftware.Steam/.local/share/Steam/steamapps/workshop/content/529340/3104105914"
export VIC3_TEST_CONVERSION_ARTIFACTS_DIRECTORY="$PWD/artifacts/step4.4/mixed-export"
dotnet test Vic3ModManager.Tests/Vic3ModManager.Tests.csproj -c Release
```

The retained test export contains the three original albums and 33 tracks plus two generated test albums with an MP3 and an OGG test track and converted PNG/JPEG covers. Re-import succeeded without warnings, all original music and cover files matched byte-for-byte, FFprobe identified the converted 2.2-second Vorbis stream, and the converted DDS files were decoded and checked against the original ARGB8888 cover format. Linux tests also verified that cancellation terminates the active conversion process and discards staging. Windows binaries were published successfully. This test covered conversion and re-import.

## Milestone 5 — localization management (2026-12-21)

`LocalizationEditor` gathers the unique album, track and additional localization keys and the union of all their languages. Shared keys can occur in multiple objects after a project JSON round-trip. Editing a cell updates every reference to that key. Adding languages records explicit columns, including in an empty project. Renaming moves translations by language identity and deleting removes matching translations across every key. Language names and game identifiers such as `Brazilian Portuguese` and `l_braz_por` are treated as the same language. Custom identifiers are supported as additional columns. Invalid and duplicate language names are rejected during add or rename. Older projects with invalid language names can repair them in Localization Manager.

The optional `LocalizationLanguages` and `CustomDefaultLanguage` JSON properties retain the existing iteration-5 project format. When the current default language is renamed, the default follows the renamed language. Deleting the default selects the first remaining language if one exists. Sparse translations remain editable with a key fallback, while explicit empty strings remain valid translated values. Conflicting translations of a shared key appear in the editor and can be resolved by editing the cell.

The Finnish preset maps to the custom game identifier `l_finnish`. Russian maps to `l_russian`. The interface language never determines these IDs. The exporter writes a single UTF-8 BOM localization YAML file per canonical language ID, including game-specific IDs such as `l_braz_por` and `l_simp_chinese`. Missing translations use the key, quoted strings and backslashes are escaped, and Unicode, tabs and line breaks survive re-import. Invalid or conflicting localization data produces a diagnostic before export creates the destination. The source mod files are read-only during the test workflow.

The Linux regression suite passed all 43 tests, including the actual RadioTapok test with 36 unique localization keys and the original 33 tracks. It added a language, renamed it, edited its translation, removed another language, saved/reloaded the project and exported/re-imported the mod. Windows x64 publishing succeeded. The Windows runtime still needs native testing.

## Milestone 6 — export workflow (2026-12-21)

`ExportDestination.GetDirectory` builds a cross-platform directory name under the selected mod folder. `ExportDestination.Validate` protects the original imported mod directory and the project's source audio and cover paths, including symbolic-link aliases. `ModExporter.ExportAsync` snapshots the input, validates source references and game-ready media, checks generated paths for collisions, and verifies FFmpeg when required. `ModExportOptions` controls skipping tracks that require audio conversion, replacement of an existing destination and requiring at least one audio track for the desktop music-mod workflow. Skipping removes references to tracks requiring conversion, their definitions and their otherwise unreferenced titles. Album categories and remaining media are retained.

```csharp
var result = await new ModExporter().ExportAsync(project, destination,
    ffmpegDirectory: settings.FfmpegDirectory,
    cancellationToken: cancellationToken,
    options: new ModExportOptions(SkipAudioConversion: false, ReplaceExisting: false, RequireTracks: true),
    stageProgress: progress);
```

The caller receives progress for successfully completed file and script stages. `ModExportResult` is returned after publishing, which is the completion signal for the progress indicator. On replacement, the old folder is moved aside only once staging is ready. A failed publishing rename attempts to restore the previous folder. Failed or canceled preparation leaves the prior destination intact. A successful replacement removes the old export and its stale files. Incomplete cleanup reports the remaining backup path. The default core API continues to protect existing destinations unless replacement is explicitly allowed.

All 51 automated tests passed on Linux. A final native Wayland AppImage test exported a separate `RadioTapok_Vic3ModHelper_Test` project with 35 tracks and five 800 × 450 covers. The 33 original OGG files and three original DDS covers match the source byte-for-byte. FFprobe identified both test audio files as five-second Vorbis streams. The generated mod re-imported without warnings. Windows x64 publishing succeeded. The Steam runtime failed before the launcher scan during that milestone. See the [later listening result](#radiotapok-playback) for the tuned project.

### Expanded audio and video inputs

`MusicTrackEditor` accepts local media files with readable audio streams, regardless of filename extension. The configured FFmpeg directory is used for probing and metadata. `AudioMetadata.RequiresConversion` identifies existing Ogg Vorbis files for byte-preserving export, and Ogg Opus and other formats are converted. `ModExportOptions.SkipAudioConversion` skips all tracks requiring conversion while preserving their original project entries. `MediaFormatsTests` exercises FLAC, WAV, M4A, Ogg Opus, MP4, WebM, an extensionless source, relinking and invalid or video-only files.

All 54 tests passed on 2026-12-22 with the expanded Linux FFmpeg bundle and the RadioTapok Workshop fixture. The new fixtures are generated 1.5-second tones and small black-frame videos, including a video-only input for validation.

The audio-quality regression test compares quality 5 at unity gain with quality 9 at −2 dB on a stereo FLAC source. It verifies nominal bitrates of 160 and 320 kbps, the expected RMS gain ratio, retained 44.1 kHz stereo, unchanged source media and byte-for-byte copying of an existing Vorbis track.

### RadioTapok playback

The Stage 9 regression suite passed all 74 tests on Linux. The [RadioTapok 1.6 in-game test](../AUDIO_TUNING_PLAN.md#radiotapok-in-game-test) also passed. All seven FLAC tracks used `TrackTuning(Quality: 9, GainDb: -10.5m)`. The 33 existing Vorbis tracks retained their copy behavior. These overrides apply to this album only.
