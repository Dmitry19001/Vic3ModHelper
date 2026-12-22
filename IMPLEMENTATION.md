# Vic3ModHelper — current implementation

Baseline reviewed on 2026-12-20, at commit `991862b` on the `experimental` branch (created from `master`). This document records the features present in the source code and their current limitations.

## Overview

Vic3ModHelper is a Windows desktop application for creating Victoria 3 music mods. The application guides users through creating or loading a mod project, organizing tracks into albums, translating album and track titles, and exporting a game mod folder.

The repository contains one Visual Studio solution, `Vic3ModManager.sln`, and one application project, `Vic3ModManager`. The application version is **0.2.1**, the project data structure iteration is **5**, and the settings format version is **0.2**.

## Implemented functionality

| Area | Current implementation |
| --- | --- |
| Project management | New projects, metadata editing, JSON save/load, switching between projects loaded in the current session, and basic project migration. |
| Music management | Album creation, selection and deletion, multiple track import, track title editing and removal, duration display, and album cover selection. |
| Localization | Album and track localization keys, a project default language, editable translation columns, and custom language names. Language deletion and translation consistency have known issues. |
| Export | Mod folder creation, metadata generation, music player categories and track definitions, audio copying/conversion, cover conversion, and localization generation. Export orchestration has known issues. |
| Settings | Configuration file, default language suggestion, settings autosave preference, and a conversion confirmation preference. |
| Interface | WPF desktop shell, four navigation pages, reusable editing controls, shared styles, animated placeholders, and export progress feedback. |

### 1. Projects and persistence

The **Home** page supports creating a mod with a name, description, version and default language. A blank version is set to `1.0`. Users can update the current project's metadata, load a previously saved project from the list, or browse to an external JSON project file.

The loader supports Vic3ModManager project JSON. Existing Victoria 3 mod directories (including music definitions, categories, localization and media in Workshop subscriptions) have no import/parser implementation in this baseline. See the [RadioTapok import plan](CROSS_PLATFORM_PLAN.md#existing-music-mod-import-and-radiotapok-test-fixture).

- Project files are stored in `./Mods/<formatted_mod_name>.json`, relative to the application's working directory, using Newtonsoft.Json.
- The top navigation includes a Save button and a project selector for switching between loaded mods. The application prompts to save before switching or exiting.
- Renaming a project through the metadata update action removes the previous project file and saves under the new name.
- A project whose structure iteration differs from the current iteration receives a timestamped JSON backup. A new `Mod` object is constructed from its existing metadata, albums and default language, then saved in the current format.
- Project JSON stores references to the original audio and image paths, so the source media needs to remain accessible for editing and export.

Sources (successor files after migration): [Home](Vic3ModManager/Pages/Home.axaml.cs), [ModManager](Vic3ModManager.Core/ModManager.cs), [MainWindow](Vic3ModManager/Windows/MainWindow.axaml.cs).

### 2. Music manager

The **Music Manager** page contains an album list and an album editor. Albums can be created, selected and deleted, with each album card showing its title, cover preview and track count.

- Audio import accepts `.ogg` and `.mp3` files, with multiple selection in the file chooser.
- Track names are initially derived from their filenames. TagLibSharp reads the duration, which is stored in whole seconds and displayed as `minutes:seconds`.
- Track rows display the format and duration, provide inline title editing and support deletion. OGG and MP3 formats are distinguished visually.
- Changing the album title updates its generated ID, localization key and default translation. The separate ID input exists in the XAML but is hidden.
- The title formatting helper transliterates Cyrillic characters into Latin characters, replaces spaces with underscores, removes hyphens and filters out characters other than letters, digits and underscores.
- Album cover selection supports PNG, JPG, JPEG and DDS. WPF displays standard images, Pfim decodes DDS previews, and a bundled vinyl-disc image serves as the initial cover placeholder. The editor displays a recommended cover size of 800 × 450.

Sources: [MusicManager successor](Vic3ModManager/Pages/MusicManager.axaml.cs), [AlbumEditorPanelControl](Vic3ModManager/Controls/AlbumEditorPanelControl.xaml.cs), [SongControl](Vic3ModManager/Controls/SongControl.xaml.cs), [ImageHelpers](Vic3ModManager/Essentials/ImageHelpers.cs), [StringHelpers](Vic3ModManager.Core/Essentials/StringHelpers.cs).

### 3. Localization manager

The **Localization Manager** gathers the title of every album and track into a shared editor for the mod's music localization entries. Keys appear in rows, with an editable column for each language.

- Each `LocalizableTextEntry` contains a key and a list of language/text translations.
- Newly created entries receive an initial translation in the active mod's default language. An entry without a matching translation falls back to its key when displayed.
- The language editor provides controls for adding languages, editing translation values, renaming language columns and requesting their deletion. Changes are applied in memory to the project's title objects.
- Language selection includes English, Brazilian Portuguese, French, German, Polish, Russian, Spanish, Japanese, Simplified Chinese, Korean and Turkish, plus a Custom option. `GameLanguages` maps the built-in languages to in-game identifiers such as `l_english` and `l_braz_por`.
- Export generates localization YAML containing album and track titles for each language represented by the first album's translations.

Sources: [LocalizationManager](Vic3ModManager/Pages/LocalizationManager.xaml.cs), [LocalizationEditorControl](Vic3ModManager/Controls/LocalizationEditorControl.xaml.cs), [LocalizationColumnControl](Vic3ModManager/Controls/LocalizationColumnControl.xaml.cs), [LocalizableTextEntry](Vic3ModManager.Core/LocalizableTextEntry.cs), [GameLanguages](Vic3ModManager.Core/GameLanguages.cs).

### 4. Export

The **Export** page defaults to the user's `Documents/Paradox Interactive/Victoria 3/mod` directory and supports choosing a different destination. The exporter creates a subfolder named after the formatted mod name. Export runs in background tasks and reports stage changes, log messages and percentage progress through events.

The export page runs these seven stages in order.

1. Create the required directories.
2. Generate `.metadata/metadata.json` with the mod name (spaces removed), version, short description, `sound` tag and multiplayer synchronization disabled. The exported mod ID and supported game version are left empty.
3. Generate music player categories, with album IDs and track references.
4. Copy OGG tracks and convert other input tracks to OGG when conversion is allowed.
5. Generate music definitions with file paths, localization keys and playback properties.
6. Copy existing DDS covers or convert other supported cover formats to DDS.
7. Generate the localization files.

The exporter targets the following output layout.

```text
<formatted_mod_name>/
├── .metadata/
│   └── metadata.json
├── music/
│   ├── <formatted_mod_name>_music.txt
│   ├── music_player_categories/
│   │   └── <formatted_mod_name>_categories.txt
│   └── <formatted_album_key>/
│       └── <formatted_song_key>.ogg
├── gfx/interface/illustrations/music_player/
│   └── <formatted_album_id>.dds
└── localization/<lowercase_language_name>/
    └── <formatted_mod_name>_Music_l_<lowercase_language_name>.yml
```

Audio conversion uses FFMpegCore and the external `ffmpeg.exe` found at `./ffmpeg/ffmpeg.exe` or `./ffmpeg/bin/ffmpeg.exe`. Audio is encoded with Vorbis, with metadata and video omitted. The custom conversion dialog has choices to allow conversion, allow conversion and suppress future prompts, skip conversion, or cancel export. The dialog's activation has a wiring issue described below.

CSharpImageLibrary converts non-DDS covers to DDS RGB 8-bit with the top mip level only. Existing DDS covers are copied directly. Existing media files at the destination can be overwritten.

Sources: [Export](Vic3ModManager/Pages/Export.xaml.cs), [ModExporter](Vic3ModManager/Essentials/ModExporter.cs), [AudioConverter](Vic3ModManager/Essentials/AudioConverter.cs), [ImageConverters](Vic3ModManager/Essentials/ImageConverters.cs), [ModData](Vic3ModManager.Core/ModData.cs).

### 5. Settings and application shell

`AppConfig` is a singleton that loads and saves `./config.json`. It defines three user preferences and their default values.

| Setting | Default |
| --- | --- |
| `AskForConversionConfirm` | `true` |
| `AutoSaveIsEnabled` | `true` (settings autosave) |
| `ModDefaultLanguage` | English |

The settings overlay provides controls for these preferences. Configuration version changes currently update the version marker and save the configuration.

`MainWindow` constructs navigation for Home, Music Manager, Localization Manager and Export. Page changes create new page instances through registered factories. The rest of the interface is built from WPF user controls, dependency properties, direct event handlers, shared styles and bundled PNG icons.

Sources (successor files after migration): [AppConfig](Vic3ModManager.Core/AppConfig.cs), [SettingsOverlay](Vic3ModManager/Controls/SettingsOverlay.axaml.cs), [MainWindow](Vic3ModManager/Windows/MainWindow.axaml.cs), [App.axaml](Vic3ModManager/App.axaml).

## Data model and architecture

The project JSON reflects the following object hierarchy.

```text
Mod
├── ModStructureIteration, Name, Description, Version, DefaultLanguage
└── MusicAlbums[]
    ├── Id, CoverImagePath
    ├── Title (LocalizableTextEntry)
    │   ├── Key
    │   └── Translations[] (Language, Text)
    └── Songs[]
        ├── OriginalPath, Duration
        ├── Title (LocalizableTextEntry)
        └── PauseFactor, CanBeInterrupted, TriggerPrioOverride, Mood
```

The `Song` model includes playback fields that the exporter writes into game definitions. Their defaults are `PauseFactor = 75`, `CanBeInterrupted = false`, `TriggerPrioOverride = false` and `Mood = true`. The current song editor exposes the title for editing.

The application largely uses XAML code-behind and mutable models. `ModManager` holds a static list of loaded mods and the active `CurrentMod`, which pages, controls and helpers access directly. `Essentials/` contains the export, string formatting, image and audio conversion logic. There is also a separate `ModData` model representing the game's exported metadata JSON.

| Location | Responsibility |
| --- | --- |
| `Windows/` | Main window, navigation and conversion confirmation dialog. |
| `Pages/` | Project, music, localization and export workflows. |
| `Controls/` | Reusable editors, settings overlay and input controls. |
| `Essentials/` | Export file generation and media processing utilities. |
| `Themes/`, `Icons/` | Shared UI styles and bundled assets. |
| C# files at project root | Domain models, project storage, language mapping and settings. |

## Platform and dependencies

The project is a C# WPF `WinExe` targeting .NET Framework 4.7.2 and x64. `LangVersion` is set to `latest`. The solution includes Debug and Release configurations for Any CPU and x64, with the project platform target set to x64.

| NuGet package | Version | Current use |
| --- | --- | --- |
| Newtonsoft.Json | 13.0.3 | Project persistence, app configuration, exported metadata. |
| TagLibSharp | 2.3.0 | Track duration extraction. |
| FFMpegCore | 5.1.0 | Audio conversion with external FFmpeg binaries. |
| CSharpImageLibrary | 4.2.0 | Cover image conversion to DDS. |
| Pfim | 0.11.2 | DDS preview decoding. |
| Ookii.Dialogs.Wpf | 5.0.1 | Export folder browser. |

Source: [Vic3ModManager.csproj](Vic3ModManager/Vic3ModManager.csproj).

## Known limitations in the reviewed implementation

These observations come from inspecting the existing code paths. Runtime reproduction and game compatibility have yet to be verified.

- **Export initialization and progress.** `ModExporter` accesses the first album without checking whether any albums exist. `CalculateMusicNeedsConversion()` is defined but never called, so the conversion confirmation is normally bypassed. Empty cover images increment progress even though they are excluded from the total. Completion is based on the progress counter, which can cause completion before all stages finish. Repeated export attempts can reuse the previous stage index because `currentStage` is never reset.
- **Export reliability.** The stage tasks are invoked without awaiting their results or handling failures centrally. Missing FFmpeg can result in a success message for a track that was never converted. Music definitions and categories include all project tracks, including any skipped conversions. Existing destination files can survive a re-export even if their corresponding items have been removed from the project.
- **Localization consistency.** The editor and exporter use the first entry's translation list to determine the language columns and rely on matching translation indices across entries. Adding tracks or languages can break that assumption. Removing a language column currently removes an item from the editor's list of localization entries instead of deleting the requested translation from every entry. The generated YAML inserts text without escaping quotes or line breaks. Directory and filename language suffixes use lowercased display names, including spaces, while built-in language headers use mapped identifiers.
- **Album selection.** Loading multiple albums initially selects the first album but creates editor panels for each album in turn, leaving the last editor visible. Deleting the final album can leave stale selection objects in memory.
- **Project validation and identifiers.** The description field can display an invalid state without preventing project creation. Formatted identifiers are derived from titles and can collide, with no central uniqueness check. Renaming a project deletes its previous save before writing the new file.
- **Settings.** The autosave option applies to settings. Saving preference changes is tied to the autosave flag, and there is no separate manual settings Save button. The configuration format has a version marker with migration logic left as a TODO.
- **Architecture.** The music manager has an explicit MVVM refactoring note in the source. UI, global project state and editing logic are currently closely coupled.

## Planned functionality recorded in the existing README

- Ongoing UI improvements.
- Multiple-language application UI. Mod title localization already has an implementation.
- Automatic FFmpeg download and setup.
- Usage tutorial.
- Mod thumbnail support. Album cover management is already implemented.
- Longer-term agitator, event and decision managers.

## Verification status

The solution, C# source, XAML controls, project dependencies and README were reviewed. The repository has no automated test project or CI workflow. The application was not built or run during this review because the current environment is Linux and neither `dotnet` nor `msbuild` is available. The feature descriptions reflect the checked-in implementation, and exported mods have not been tested in Victoria 3 as part of this review.

## Experimental branch updates

The baseline above records the original WPF implementation. The experimental branch includes the [Avalonia Wayland proof of concept](prototypes/WaylandProbe/README.md), a [portable .NET 10 core](Vic3ModManager.Core/README.md) with automated regression tests, and the [converted Avalonia desktop app](Vic3ModManager/README.md). The core imports and round-trips the user's RadioTapok Workshop mod. The main application now uses Avalonia and the shared core for Home, navigation, project chooser, metadata, saved projects, installed-mod discovery, import, settings and confirmation dialogs. Music Manager in milestones 4.1–4.3 includes album creation, selection, rename and deletion, multi-file OGG/MP3 import, track title editing, audio relinking, track removal and project save/discard behavior. The editor retains imported identifiers, translations and playback properties, and creates unique identifiers and target paths for new tracks. Album covers now support PNG/JPEG/DDS previews, selection, replacement, removal, missing-source indicators and original dimension display. DDS decoding uses Pfim with portable pixel-format and stride handling. Milestone 4.4 adds FFmpeg discovery and configuration, checked asynchronous MP3-to-Vorbis conversion, SkiaSharp/BCnEncoder.Net PNG/JPEG-to-DDS conversion, and transactional media preparation in the core exporter. The original source files are preserved. Milestone 5 ports the Localization Manager with editable language columns, add/rename/delete dialogs, shared-key translation editing, default-language synchronization and canonical YAML export. Optional iteration-5 JSON fields retain the language collection and custom default language. Milestone 6 ports the Export page, including native folder selection, MP3 conversion confirmation and skipping, validation, progress, cancellation, and repeat export with staged replacement. The previous destination is preserved during failed or canceled preparation, and the original source paths are protected from replacement. The remaining original WPF source is retained as a migration reference.
