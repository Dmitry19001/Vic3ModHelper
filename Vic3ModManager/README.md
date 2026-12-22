# Vic3ModHelper desktop application

Milestone 3 converts the main `Vic3ModManager` project to Avalonia 12.2.2 and .NET 10. The Linux app explicitly selects native Wayland, with Skia rendering and HarfBuzz text shaping. Windows uses Avalonia's standard desktop backend. Both targets reference the same [portable application core](../Vic3ModManager.Core/README.md).

## Available workflows

- Home page with a mod name, description, version and default language form.
- Creating and saving projects, opening saved projects and browsing to legacy project JSON files.
- Editing and renaming project metadata, with conflict checks and unsaved-change confirmation.
- Switching between multiple loaded projects using the project chooser in the main window.
- Discovering installed Victoria 3 music mods in standard and Flatpak Steam locations, including RadioTapok, and importing them into editable JSON projects. A folder picker supports additional installation locations.
- Displaying the imported project's album and track counts, localization languages and original source folder.
- Settings overlay for conversion confirmation, autosaving preferences and the suggested default mod language. When autosave is disabled, explicit settings saving is available.
- Shared owner-modal confirmation and error dialogs. The audio-conversion choices are available for the upcoming export migration.

Music Manager includes the milestone 4.1 album editor, milestone 4.2 track editor and milestone 4.3 album cover editor. Select an album from the list to display its localized title, identifiers, cover filename, and tracks with durations and formats. Create a uniquely identified album, rename its title, and delete an album after confirmation. Use **Add tracks…** to select multiple OGG or MP3 files. Select a track to edit its default-language title, relink its source audio or remove it after confirmation. Missing audio sources are identified in the editor. The original game identifiers, paths and playback fields are preserved during title edits. New tracks receive unique identifiers and target OGG paths. MP3 sources can be saved and reopened. Milestone 4.4 supports conversion during core export preparation. Use **Choose…** beside the album cover preview to select a PNG, JPG, JPEG or DDS file, or **Remove** to clear the reference. The album list and selected-cover preview update together, with actual image dimensions shown in the editor. Missing or unreadable covers display a placeholder and a diagnostic tooltip. Replacements are validated before the saved project path changes. Source media is referenced in place. The Save button indicates pending changes and the project-switch dialog permits saving or restoring the previous saved project. Localization Manager displays a scrollable table of all album, track and additional localization keys with editable language columns. Add built-in or custom languages, rename a column, and delete a column after confirmation. Use Export to choose a destination, review required conversions, export the current project, and monitor progress or cancel. The destination preference is retained after successful export. The remaining original WPF source files are retained as references and excluded from the compiled application.

## Run and build

From the repository root with .NET 10 installed:

```bash
dotnet run --project Vic3ModManager/Vic3ModManager.csproj -c Release
```

The current workspace also has a locally provisioned SDK at `artifacts/tooling/dotnet/dotnet`. On Linux from a Wayland session, build the self-contained previews with:

```bash
dotnet publish Vic3ModManager/Vic3ModManager.csproj -c Release -r linux-x64 --self-contained true -o artifacts/step3/linux-x64
dotnet publish Vic3ModManager/Vic3ModManager.csproj -c Release -r win-x64 --self-contained true -o artifacts/step3/win-x64

bash packaging/package-appimage.sh \
  artifacts/step3/linux-x64 \
  artifacts/tooling/appimagetool-x86_64.AppImage \
  artifacts/tooling/runtime-x86_64 \
  artifacts/step3/Vic3ModHelper-0.2.1-linux-x86_64-preview.AppImage
```

Generated local previews in `artifacts/step3/` are excluded from Git:

- `Vic3ModHelper-0.2.1-linux-x86_64-preview.AppImage`
- `Vic3ModHelper-0.2.1-linux-x64-preview.tar.gz`
- `Vic3ModHelper-0.2.1-win-x64-preview.zip`

Run the AppImage from KDE or a terminal. In the Windows ZIP, extract the full directory and run `Vic3ModManager.exe`. Each includes the .NET runtime.

## Verification

The automated UI smoke test uses temporary settings and project paths. It exercises the real Home workflow, project metadata updates, project chooser, file loading, page navigation, installed Workshop discovery/import, settings save and modal dialog. Set the RadioTapok path to include the actual Workshop mod in the test.

```bash
export VIC3_UI_TEST_MOD_DIRECTORY="$HOME/.var/app/com.valvesoftware.Steam/.local/share/Steam/steamapps/workshop/content/529340/3104105914"
env -u DISPLAY artifacts/step3/Vic3ModHelper-0.2.1-linux-x86_64-preview.AppImage --smoke-test
```

An optional `VIC3_UI_TEST_SCREENSHOT` path saves a PNG of the Home page during the test.

Results on 2026-12-20:

- The solution builds with zero warnings and errors after the migration fixes. All twelve portable regression tests passed, including the real RadioTapok import/export integration test.
- Direct Wayland startup succeeded in the active CachyOS KDE session with the X11 `DISPLAY` variable unset.
- All UI smoke checks passed, including selecting RadioTapok in the installed-mod list and invoking the Import button. The imported project contains all three albums, 33 tracks, two languages and original source paths; its JSON save and reload succeeded.
- Project creation, rename/save, external JSON opening, project switching, Home navigation, manual settings save, modal confirmation and closing the overlay were exercised successfully.
- A self-contained Linux AppImage was built without packaging warnings and passed the same smoke test. The Home screenshot in `artifacts/step3/radiotapok-home.png` was inspected.
- Self-contained Windows x64 publishing succeeded. Its ZIP contents and bundled runtime were verified. Actual Windows execution remains pending a Windows machine.

The stage-3 import test uses a temporary project store and reads the Workshop directory.

## Milestone 4.1 — album management

The expanded native Wayland smoke test passed on 2026-12-21 in the development build and packaged AppImage. It covers the actual Music Manager navigation, creating and renaming albums, saving and reloading their data, selecting different albums, confirming and canceling deletion, deleting the final album, canceling a project switch, and discarding edits during a project switch. RadioTapok's imported albums display 8, 9 and 16 tracks respectively. Its identifiers and translations survive album renaming, and discarding restores the saved titles and track data. All 15 portable regression tests passed. The self-contained Windows x64 preview was published and its ZIP validated; Windows runtime testing remains pending.

The step-4.1 previews use `artifacts/step4.1/`:

- `Vic3ModHelper-0.2.1-linux-x86_64-preview.AppImage`
- `Vic3ModHelper-0.2.1-linux-x64-preview.tar.gz`
- `Vic3ModHelper-0.2.1-win-x64-preview.zip`
- `radiotapok-music-manager.png` (the imported album and tracks screenshot)

The tests operate on temporary project copies and use the Workshop files as source media.

## Milestone 4.2 — track management

On 2026-12-21, all 18 portable regression tests passed, the solution built with zero warnings and errors, and the Linux AppImage passed its native Wayland smoke test with `DISPLAY` unset. Windows x64 publishing and ZIP validation also succeeded. The native Wayland smoke test exercised importing both formats into RadioTapok, unique identifiers and durations, renaming, save and reload, missing audio detection, relinking to replacement audio, removal confirmation and cancellation, saving a pending track title, and discarding edits. It removed its two temporary test tracks and verified that RadioTapok still contains its original 33 tracks. The Workshop folder is read-only source data for these tests.

Run the expanded smoke test with both fixture paths set:

```bash
export VIC3_UI_TEST_MOD_DIRECTORY="$HOME/.var/app/com.valvesoftware.Steam/.local/share/Steam/steamapps/workshop/content/529340/3104105914"
export VIC3_UI_TEST_AUDIO_DIRECTORY="$PWD/Vic3ModManager.Tests/Fixtures"
export VIC3_UI_TEST_SCREENSHOT="$PWD/artifacts/step4.2/radiotapok-track-editor.png"
env -u DISPLAY artifacts/step4.2/Vic3ModHelper-0.2.1-linux-x86_64-preview.AppImage --smoke-test
```

The step-4.2 previews use `artifacts/step4.2/`:

- `Vic3ModHelper-0.2.1-linux-x86_64-preview.AppImage`
- `Vic3ModHelper-0.2.1-linux-x64-preview.tar.gz`
- `Vic3ModHelper-0.2.1-win-x64-preview.zip`
- `radiotapok-track-editor.png` (the imported album and selected track screenshot)

## Milestone 4.3 — album cover management

On 2026-12-21, all 27 portable regression tests passed and the solution built with zero warnings and errors. The development build and packaged AppImage both passed native Wayland smoke tests. RadioTapok's three original 800 × 450 DDS covers display in the album list and selected album preview. The smoke test checks PNG and JPEG replacement, saving and reloading the project, discarded cover changes, missing and unreadable covers, invalid replacement rejection, removal of a cover reference and restoration of the original DDS. It invokes the cover selection logic with local fixture paths; interactive picker selection still needs a manual check. The original Workshop media is used as read-only source data.

The expanded smoke test uses the same audio and cover fixture directory:

```bash
export VIC3_UI_TEST_MOD_DIRECTORY="$HOME/.var/app/com.valvesoftware.Steam/.local/share/Steam/steamapps/workshop/content/529340/3104105914"
export VIC3_UI_TEST_AUDIO_DIRECTORY="$PWD/Vic3ModManager.Tests/Fixtures"
export VIC3_UI_TEST_COVER_DIRECTORY="$PWD/Vic3ModManager.Tests/Fixtures"
export VIC3_UI_TEST_SCREENSHOT="$PWD/artifacts/step4.3/radiotapok-covers.png"
env -u DISPLAY artifacts/step4.3/Vic3ModHelper-0.2.1-linux-x86_64-preview.AppImage --smoke-test
```

The step-4.3 previews use `artifacts/step4.3/`:

- `Vic3ModHelper-0.2.1-linux-x86_64-preview.AppImage`
- `Vic3ModHelper-0.2.1-linux-x64-preview.tar.gz`
- `Vic3ModHelper-0.2.1-win-x64-preview.zip`
- `radiotapok-covers.png` (RadioTapok's actual album thumbnails and cover preview)

Windows x64 publishing and ZIP validation succeeded. Running on Windows and Victoria 3 in-game export verification remain pending.

## Milestone 4.4 — portable media conversion

Settings now includes an optional **FFmpeg binary directory** and **Check FFmpeg**. Leave the directory empty for automatic discovery on PATH and in application `ffmpeg` folders. On CachyOS, the installed system tools were detected at `/usr/bin`. On Windows, select a directory containing `ffmpeg.exe` and `ffprobe.exe`, with `libvorbis` available, or install them on PATH. The application stores this directory in the same JSON preferences file. FFmpeg is required only when exporting MP3 sources.

The [core exporter](../Vic3ModManager.Core/README.md#milestone-44--portable-media-preparation-2026-12-21) now prepares mixed-format projects with asynchronous Vorbis conversion and uncompressed ARGB8888 DDS cover encoding. It checks conversion results, preserves source files, and removes staging on failure or cancellation. The export page's destination picker, conversion confirmation, progress display and repeated-export workflow were connected in milestone 6.

On 2026-12-21, all 36 regression tests passed and the solution built with zero warnings and errors. The AppImage passed its direct Wayland smoke test with `DISPLAY` unset. The test checked automatic FFmpeg discovery, invalid and configured directory diagnostics, saving the FFmpeg preference, and actual mixed-media export using the packaged core. Interactive folder-picker selection and actual Windows runtime testing remain pending. A separate mixed RadioTapok integration export includes five albums and 35 tracks with the original 33 music files and three covers preserved. Game-launcher and in-game validation are part of milestone 6.

```bash
export VIC3_UI_TEST_MOD_DIRECTORY="$HOME/.var/app/com.valvesoftware.Steam/.local/share/Steam/steamapps/workshop/content/529340/3104105914"
export VIC3_UI_TEST_AUDIO_DIRECTORY="$PWD/Vic3ModManager.Tests/Fixtures"
export VIC3_UI_TEST_COVER_DIRECTORY="$PWD/Vic3ModManager.Tests/Fixtures"
export VIC3_UI_TEST_FFMPEG_DIRECTORY=/usr/bin
export VIC3_UI_TEST_SCREENSHOT="$PWD/artifacts/step4.4/radiotapok-music-manager.png"
export VIC3_UI_TEST_SETTINGS_SCREENSHOT="$PWD/artifacts/step4.4/ffmpeg-settings.png"
env -u DISPLAY artifacts/step4.4/Vic3ModHelper-0.2.1-linux-x86_64-preview.AppImage --smoke-test
```

The step-4.4 previews use `artifacts/step4.4/`:

- `Vic3ModHelper-0.2.1-linux-x86_64-preview.AppImage`
- `Vic3ModHelper-0.2.1-linux-x64-preview.tar.gz`
- `Vic3ModHelper-0.2.1-win-x64-preview.zip`
- `ffmpeg-settings.png` (FFmpeg detection in Settings)
- `mixed-export/` (separate RadioTapok test output)

## Milestone 5 — Localization Manager

Open Localization Manager to edit album and track titles in every project language. The table includes additional imported localization keys, with one row per key and a column for each language. Select **Add language…** to choose a built-in game language or enter a custom identifier. Each column has Rename and Delete actions. Missing values show the localization key as a placeholder, and an existing empty translation remains an empty value. Editing a translation updates all matching references in the project. Open projects use the same title data across Music Manager and Localization Manager. Changes are saved with the main Save button or can be discarded when switching projects.

The project default follows a renamed default language. If the default is deleted, the first remaining language becomes the default when available. Named custom defaults and added columns persist in JSON. The exporter maps each language to its game identifier and escapes translated text for YAML.

On 2026-12-21, all 43 regression tests passed and the solution built with zero warnings and errors. The native Wayland app and packaged AppImage exercised RadioTapok's 36 localization keys and two languages, duplicate language validation, language add and rename dialogs, translation edits, scrolling, save/reload, default-language synchronization, delete confirmation and cancellation, and discard restoration. The locally exported test project re-imported with all 33 tracks and edited localization values. Windows x64 publishing and ZIP validation succeeded. Actual Windows execution and Victoria 3 in-game verification remain pending.

```bash
export VIC3_UI_TEST_MOD_DIRECTORY="$HOME/.var/app/com.valvesoftware.Steam/.local/share/Steam/steamapps/workshop/content/529340/3104105914"
export VIC3_UI_TEST_AUDIO_DIRECTORY="$PWD/Vic3ModManager.Tests/Fixtures"
export VIC3_UI_TEST_COVER_DIRECTORY="$PWD/Vic3ModManager.Tests/Fixtures"
export VIC3_UI_TEST_FFMPEG_DIRECTORY=/usr/bin
export VIC3_UI_TEST_LOCALIZATION_SCREENSHOT="$PWD/artifacts/step5/radiotapok-localization.png"
env -u DISPLAY artifacts/step5/Vic3ModHelper-0.2.1-linux-x86_64-preview.AppImage --smoke-test
```

The step-5 previews use `artifacts/step5/`:

- `Vic3ModHelper-0.2.1-linux-x86_64-preview.AppImage`
- `Vic3ModHelper-0.2.1-linux-x64-preview.tar.gz`
- `Vic3ModHelper-0.2.1-win-x64-preview.zip`
- `radiotapok-localization.png` (the English and Russian table)

## Milestone 6 — Export Manager

Open Export, select the Victoria 3 mod directory or enter an absolute custom path, and review the resulting output folder. The default is detected for native or Flatpak Steam on Linux and the Documents-based Victoria 3 directory on Windows. The app exports a snapshot of the current in-memory project and pending metadata edits and remembers the chosen parent directory after success. The source project and media are preserved.

MP3 sources trigger the conversion dialog when the preference is enabled. Choose Convert, Convert and remember the preference, Skip MP3 tracks, or Cancel. Skipping excludes MP3 track references from music definitions, category membership and their unreferenced localization keys. A project with zero remaining tracks reports a validation error. FFmpeg is optional for exports that only copy OGG audio and prepare covers.

The page shows file preparation and generated-script progress, the final result and cancellation controls. Project switching and other editing actions are disabled while exporting. A canceled or failed export restores the controls, and successful publishing reaches 100%. Re-exporting to an existing folder requires confirmation and replaces the complete previous export only after staging succeeds. Original source directories and paths are protected. The Open output folder action opens the successful destination in the desktop file manager.

On 2026-12-21, all 51 regression tests passed and the solution built with zero warnings and errors. The packaged native Wayland smoke test verified canceling the conversion prompt, skipping MP3 without FFmpeg, preserving a prior export after FFmpeg failure or cancellation, confirmed replacement and the final full mixed-media export. It also checked the remembered path and conversion preference, progress completion, source-media preservation and restored navigation. Windows x64 publishing and ZIP validation succeeded.

The retained game test export is `artifacts/step6/game-test/RadioTapok_Vic3ModHelper_Test/`. It contains five albums, 35 OGG tracks, English and Russian localization, and five 800 × 450 DDS covers. All 33 original tracks and three original covers match the Workshop subscription byte-for-byte. The two new audio files are five-second generated test tones. The test mod was copied to the actual local Victoria 3 mod directory as a separate named folder. The isolated native launch failed during Vulkan initialization, and the normal Steam launch failed before opening Paradox Launcher with a missing `libdl.so.2` runtime error. Launcher recognition, actual in-game playback and Windows execution remain pending.

Run the smoke test using the temporary settings and project stores:

```bash
export VIC3_UI_TEST_MOD_DIRECTORY="$HOME/.var/app/com.valvesoftware.Steam/.local/share/Steam/steamapps/workshop/content/529340/3104105914"
export VIC3_UI_TEST_AUDIO_DIRECTORY="$PWD/Vic3ModManager.Tests/Fixtures"
export VIC3_UI_TEST_COVER_DIRECTORY="$PWD/Vic3ModManager.Tests/Fixtures"
export VIC3_UI_TEST_FFMPEG_DIRECTORY=/usr/bin
export VIC3_UI_TEST_EXPORT_SCREENSHOT="$PWD/artifacts/step6/radiotapok-export.png"
env -u DISPLAY artifacts/step6/Vic3ModHelper-0.2.1-linux-x86_64-preview.AppImage --smoke-test
```

The smoke test supplies local path values programmatically. Interactive folder-picker selection is still a manual acceptance check.

The step-6 previews use `artifacts/step6/`:

- `Vic3ModHelper-0.2.1-linux-x86_64-preview.AppImage`
- `Vic3ModHelper-0.2.1-linux-x64-preview.tar.gz`
- `Vic3ModHelper-0.2.1-win-x64-preview.zip`
- `radiotapok-export.png` (successful mixed-media export)
- `game-test/RadioTapok_Vic3ModHelper_Test/` (retained standalone test mod)
- `game-verification/` (game-start diagnostics)

Milestone 7 covers release packaging automation and final acceptance checks.


## Milestone 7 — bundled FFmpeg

The step-7 previews ship FFmpeg 9.1 and ffprobe inside `ffmpeg/bin/`, with libogg and libvorbis linked into the executables. Leave the FFmpeg binary directory in Settings empty to discover them automatically. An explicitly configured compatible installation and automatic PATH fallback remain available. No additional FFmpeg installation or online conversion service is required for these previews.

The [build recipe and publish commands](../packaging/ffmpeg/README.md) produce both platform bundles from checksummed upstream releases and include the applicable license notices, build configuration and corresponding source archive. The publish property `FfmpegBundleDirectory` selects the matching bundle for each target runtime.

On 2026-12-21, all 51 regression tests passed with the bundled converter. The native Wayland AppImage smoke test ran with `DISPLAY` unset and an unavailable system PATH inside the application. It verified that the default, empty FFmpeg preference resolved both executables inside the mounted AppImage, and completed the 35-track RadioTapok mixed-format export. The Windows x64 FFmpeg and ffprobe executables successfully converted and inspected a five-second MP3 under Wine in a disposable Linux container. Native Windows app execution and CI release automation remain pending.

From the repository root, the bundled Linux smoke test can be repeated with:

```bash
export VIC3_UI_TEST_MOD_DIRECTORY="$HOME/.var/app/com.valvesoftware.Steam/.local/share/Steam/steamapps/workshop/content/529340/3104105914"
export VIC3_UI_TEST_AUDIO_DIRECTORY="$PWD/Vic3ModManager.Tests/Fixtures"
export VIC3_UI_TEST_COVER_DIRECTORY="$PWD/Vic3ModManager.Tests/Fixtures"
export VIC3_UI_TEST_BUNDLED_FFMPEG=1
env -u DISPLAY artifacts/step7/Vic3ModHelper-0.2.1-linux-x86_64-preview.AppImage --smoke-test
```

The generated packages in `artifacts/step7/` are:

| Package | Size |
| --- | ---: |
| `Vic3ModHelper-0.2.1-linux-x86_64-preview.AppImage` | 42.74 MiB |
| `Vic3ModHelper-0.2.1-linux-x64-preview.tar.gz` | 45.77 MiB |
| `Vic3ModHelper-0.2.1-win-x64-preview.zip` | 75.09 MiB |
| `Vic3ModHelper-FFmpeg-9.1-source.tar.gz` | 13.55 MiB |

Distribute the FFmpeg source archive alongside the application packages. The `ffmpeg-settings.png`, `radiotapok-export.png`, `appimage-smoke.log`, `verification.log` and `windows-ffmpeg-wine.log` files record the local verification.
