# Vic3ModHelper desktop application

Milestone 3 converts the main `Vic3ModManager` project to Avalonia 12.2.2 and .NET 10. The Linux app explicitly selects native Wayland, with Skia rendering and HarfBuzz text shaping. Windows uses Avalonia's standard desktop backend. Both targets reference the same [portable application core](../Vic3ModManager.Core/README.md).

## Interface language

Version 0.4 supports English, Russian (Русский) and Finnish (Suomi). On first use the app follows the desktop language and falls back to English. Open **Settings → Interface language** to change it. With autosave enabled the change takes effect immediately. With autosave disabled, choose **Save settings** to apply it or close and discard the change. The preference is stored in the user configuration.

Switching languages keeps your current project and pending title edits. It leaves music titles, game identifiers and the default language for new mods unchanged. Use **Localization Manager → Add language…** to add mod translations separately. Russian exports use `l_russian`. The Finnish preset writes `l_finnish` for mods that define that language. Finnish export and reimport have been tested in Vic3ModHelper. In-game support for that custom identifier is unverified.

The 0.3.0 Release build passed 83 regression tests and 200 packaged AppImage checks on native KDE Wayland. The tests cover switching languages, saving and discarding preferences, preserving pending edits and keeping translated labels out of exported identifiers. Both x64 archives passed packaging checks. Native Windows playback remains unverified.

## Available workflows

- Home page with a mod name, description, version and default language form.
- Creating and saving projects, opening saved projects and browsing to legacy project JSON files.
- Editing and renaming project metadata, with conflict checks and unsaved-change confirmation.
- Switching between multiple loaded projects using the project chooser in the main window.
- Discovering installed Victoria 3 music mods in standard and Flatpak Steam locations, including RadioTapok, and importing them into editable JSON projects. A folder picker supports additional installation locations.
- Displaying the imported project's thumbnail, album and track counts, localization languages and original source folder. The installed-mod selector also previews the selected mod before import.
- Settings overlay for conversion confirmation, autosaving preferences and the suggested default mod language. When autosave is disabled, explicit settings saving is available.
- Shared owner-modal confirmation and error dialogs. The audio-conversion choices are available for the upcoming export migration.

Music Manager includes the milestone 4.1 album editor, milestone 4.2 track editor and milestone 4.3 album cover editor. Select an album from the list to display its localized title, identifiers, cover filename, and tracks with durations and formats. Create a uniquely identified album, rename its title, and delete an album after confirmation. Use **Add tracks…** to select multiple audio or video files, including FLAC, WAV, AAC/M4A, MP3, OGG, Opus, MP4, MKV and WebM. Select a track to edit its default-language title, relink its source audio or remove it after confirmation. Missing audio sources are identified in the editor. The original game identifiers, paths and playback fields are preserved during title edits. New tracks receive unique identifiers and target OGG paths. Original media sources can be saved and reopened. Milestone 4.4 supports conversion during core export preparation. Use **Choose…** beside the album cover preview to select a PNG, JPG, JPEG or DDS file, or **Remove** to clear the reference. The album list and selected-cover preview update together, with actual image dimensions shown in the editor. Missing or unreadable covers display a placeholder and a diagnostic tooltip. Replacements are validated before the saved project path changes. Source media is referenced in place. The Save button indicates pending changes and the project-switch dialog permits saving or restoring the previous saved project. Localization Manager displays a scrollable table of all album, track and additional localization keys with editable language columns. Add built-in or custom languages, rename a column, and delete a column after confirmation. Use Export to choose a destination, review required conversions, export the current project, and monitor progress or cancel. The destination preference is retained after successful export. The remaining original WPF source files are retained as references and excluded from the compiled application.

## Stage 10

The [Codex guide](../CODEX.md) covers local CLI discovery, sign-in, project commands, the optional MCP bridge and the limits of each mode. The sidebar docks on wide windows and overlays the editor on narrower screens. The [desktop smoke test](Windows/MainWindow.AssistantSmokeTest.cs) launches the packaged executable in stdio mode and checks that approved changes appear in the editor.

The 0.4.0 Release build passed 97 local regression tests and 217 packaged AppImage checks on native KDE Wayland. A separate offline check used Codex CLI 0.180.0 with a synthetic project and local test provider. It verified the 12-tool allowlist, a staged album creation, the tool response and streamed text. Live account sign-in and hosted inference remain unverified.

## Stage 9

- **9.1 — Export estimates.** The app reads audio metadata in the background. Gain and quality changes reuse codec information for unchanged files. The summary distinguishes track references from unique output files. Export rechecks input files before publishing.
- **9.2 — Import and recovery.** The importer preserves extra track fields, category blocks and sibling entries in recognized music files. The warning dialog identifies unedited entries. The exporter regenerates known fields, so layout, comments and original file boundaries may change. Unsupported project versions are rejected. When migration backups exist, use **Home → Restore backup…** to select a JSON backup. Restoring over a saved project requires confirmation.
- **9.3 — Incremental conversion.** Export populates the same verified render cache as Audio tuning. The log counts newly encoded, reused and directly copied audio files. A read-only or full cache still allows conversion into staging. The app always assembles a complete export before replacing the destination.
- **9.4 — Parallel processing.** Export and batch analysis can run two jobs at once. Turn off **Settings → Process two audio files at a time** to run one at a time.
- **9.5 — Analysis cache.** Original and output measurements are keyed separately by file content and tools. Changing gain reuses the source measurement. FMOD sample counts also depend on the installed library. The app prunes the local `audio-v1` cache after export or when closing the player, with separate budgets of 512 MiB for Ogg renders and 64 MiB for measurements.
- **9.6 — Localization.** Only visible rows and a small scroll margin have live editors. Editing one cell updates all references sharing the same localization key. Saving, discarding and language changes rebuild the table index.
- **9.7 — Display.** Album thumbnails load when displayed. Large raster previews are scaled to 480 pixels on the long edge. Preview limits are 64 megapixels for PNG/JPEG and 16 megapixels for DDS. The player moves its playhead without redrawing the waveform. The export log displays the last 250 lines.
- **9.8 — Playback and batch edits.** FMOD handles loop points directly. Gain suggestions are checked against the selected reviews and source contents before a batch edit. If a source changes, analyze it again.
- **9.9 — Automated checks.** [Desktop regression checks](../.github/workflows/desktop.yml) builds both pinned media bundles, runs fixture tests, publishes self-contained Linux and Windows builds and runs the packaged UI smoke tests. The Linux runner uses headless Weston without X11. The private Workshop project and installed-game checks remain opt-in.

### In-game playback

On 2026-12-28 the mod author confirmed that RadioTapok 1.6 sounded good in Victoria 3 on Linux. The seven FLAC tracks in Блицкриг used **Custom quality 9** and **Custom gain −10.5 dB**. This is the total conversion gain for those tracks. The other 33 Vorbis tracks were copied unchanged. See the [listening result and loudness measurements](../AUDIO_TUNING_PLAN.md#radiotapok-in-game-test) for the album comparison.

The Stage 9 Release build passed 74 regression tests and 186 packaged AppImage checks on native KDE Wayland. The Windows x64 ZIP passed archive verification. Native Windows playback remains unverified.

## Game audio preview

Select a track in Music Manager and open **Audio tuning…**. Use **Previous**, **Next** or the track list to move through a project. To play a local file independently, open **Settings → Game audio preview… → Choose audio…**.

The dialog searches native Steam, Flatpak Steam and additional Steam libraries. If more than one installation appears, select one and click **Connect FMOD**. If discovery misses your copy, click **Browse folder…** and select the trusted Victoria 3 installation containing `binaries` and `game`. The app remembers a successful selection. **Find game** scans again. The dialog shows the detected FMOD version and library path.

Drag the timeline to seek or click a point on the waveform. Drag the volume slider to adjust playback. **Mute** remembers the previous volume. FMOD plays compatible sources directly. The player uses FFmpeg to prepare a temporary PCM WAV when the game decoder cannot open the source.

### Tune a track

1. The Export page sets project defaults. Check **Custom quality** or **Custom gain** to override either independently. A higher quality typically increases file size. Negative gain reduces the signal level before encoding. Original Vorbis files are copied unless **Re-encode this Vorbis track** is enabled.
2. Click **Render and analyze**, or **Analyze original** for a copied track. The full-file scan shows sample peak, true peak, integrated loudness, format, bitrate and size. FMOD also counts output samples at the 16-bit endpoints. Orange indicates sample levels above −1 dBFS and red marks full-scale regions in the FMOD output.
3. Use **A Source** and **B Output** to switch at the current position. **Match loudness** attenuates the louder version for monitoring. Neither this option nor player volume affects the export. Use **Loudest** or **Peak** to move just before the highest-energy window or highest sample. Set start and end points to loop a passage.
4. If true peak exceeds −1 dBTP, the editor suggests a fixed gain rounded down in half-decibel steps. Apply it to render again and check the new result. **Reset track** clears the overrides. References sharing one game output path always share settings.
5. **Analyze album** and **Analyze all** scan distinct output paths. Check the desired suggestions in the track list and choose **Apply selected gains and verify**. Existing custom gain values and unmodified Vorbis files need explicit opt-in for batch changes. Cancel stops further analysis and retains completed edits.
6. Close the dialog and use project **Save** or **Discard**. The Export page shows conversion counts, overrides and known audio size. Export reuses an intact preview when its source, converter and effective settings still match. Otherwise the exporter generates a new file in staging.

The optional audio host loads the installed x64 FMOD Core 2.02 library in a separate process. The packages include FFmpeg and exclude game libraries and banks. The preview checks the library path and file contents before loading a new file or starting playback. A changed runtime starts a fresh host.

### Verify the preview

Use a local Ogg longer than 21 seconds and an installed Victoria 3 game. The UI test uses temporary preferences, mutes the preview and checks transport controls. On Linux it also uses temporary links to check manual selection and runtime replacement. Run the local 0.4.0 package from the repository root.

```bash
export VIC3_UI_TEST_FMOD_AUDIO="$PWD/artifacts/audio-quality/game-test/RadioTapok_High_Quality_Test/music/Blitzkrieg/01_Brestskaya_krepost.ogg"
env -u DISPLAY artifacts/0.4.0/Vic3ModHelper-0.4.0-linux-x86_64.AppImage --appimage-extract-and-run --smoke-test
```

Set `VIC3_UI_TEST_FMOD_SCREENSHOT` to an output PNG path to capture the dialog. Setting `VIC3_UI_TEST_TUNING_PROJECT` to the RadioTapok 1.6 project JSON enables the optional seven-FLAC editor test. It saves a renamed copy in the temporary project store. Set `VIC3_UI_TEST_TUNING_SCREENSHOT` for the comparison view. The Linux AppImage, Linux archive, Windows ZIP, corresponding FFmpeg source archive and verification logs are under `artifacts/0.4.0/`. The Linux archive runs directly after extraction via `./Vic3ModManager`.

## Run and build

From the repository root with .NET 10 installed:

```bash
dotnet run --project Vic3ModManager/Vic3ModManager.csproj -c Release
```

For the 0.4.0 self-contained packages, first [build the FFmpeg bundles](../packaging/ffmpeg/README.md#build-and-publish) into `artifacts/step7`. With the AppImage tools in `artifacts/tooling`, run the following commands on Linux.

```bash
out="$PWD/artifacts/0.4.0"
for rid in linux-x64 win-x64; do
  dotnet publish Vic3ModManager -c Release -r "$rid" --self-contained true \
    -p:FfmpegBundleDirectory="$PWD/artifacts/step7/ffmpeg/$rid" -o "$out/$rid"
  cp LICENSE Vic3ModManager/icon_authors.txt "$out/$rid"
done

bash packaging/package-appimage.sh "$out/linux-x64" \
  artifacts/tooling/appimagetool-x86_64.AppImage \
  artifacts/tooling/runtime-x86_64 "$out/Vic3ModHelper-0.4.0-linux-x86_64.AppImage"
```

Package the complete Linux and Windows publish directories as a tar archive and ZIP respectively. Keep the matching FFmpeg source archive with the packages.

Run the AppImage from KDE or a terminal. In the Windows ZIP, extract the full directory and run `Vic3ModManager.exe`. Each includes the .NET runtime.

## Verification

The automated UI smoke test uses temporary settings and project paths. It exercises the real Home workflow, project metadata updates, project chooser, file loading, page navigation, installed Workshop discovery/import, settings save and modal dialog. Set the RadioTapok path to include the actual Workshop mod in the test.

```bash
export VIC3_UI_TEST_MOD_DIRECTORY="$HOME/.var/app/com.valvesoftware.Steam/.local/share/Steam/steamapps/workshop/content/529340/3104105914"
env -u DISPLAY artifacts/0.4.0/Vic3ModHelper-0.4.0-linux-x86_64.AppImage --smoke-test
```

An optional `VIC3_UI_TEST_SCREENSHOT` path saves a PNG of the Home page during the test. Set `VIC3_UI_TEST_LANGUAGE_SCREENSHOTS` to an output directory to capture the Russian settings and Finnish album editor. The test switches back to English using temporary preferences.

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

Windows x64 publishing and ZIP validation succeeded. This milestone covered export and package checks.

## Milestone 4.4 — portable media conversion

Settings now includes an optional **FFmpeg binary directory** and **Check FFmpeg**. Leave the directory empty for automatic discovery on PATH and in application `ffmpeg` folders. On CachyOS, the installed system tools were detected at `/usr/bin`. On Windows, select a directory containing `ffmpeg.exe` and `ffprobe.exe`, with `libvorbis` available, or install them on PATH. The application stores this directory in the same JSON preferences file. FFmpeg is required only when exporting MP3 sources.

The [core exporter](../Vic3ModManager.Core/README.md#milestone-44--portable-media-preparation-2026-12-21) now prepares mixed-format projects with asynchronous Vorbis conversion and uncompressed ARGB8888 DDS cover encoding. It checks conversion results, preserves source files, and removes staging on failure or cancellation. The export page's destination picker, conversion confirmation, progress display and repeated-export workflow were connected in milestone 6.

On 2026-12-21, all 36 regression tests passed and the solution built with zero warnings and errors. The AppImage passed its direct Wayland smoke test with `DISPLAY` unset. The test checked automatic FFmpeg discovery, invalid and configured directory diagnostics, saving the FFmpeg preference, and actual mixed-media export using the packaged core. Interactive folder-picker selection and actual Windows runtime testing remain pending. A separate mixed RadioTapok integration export includes five albums and 35 tracks with the original 33 music files and three covers preserved. The later [in-game playback check](#in-game-playback) used the 40-track project.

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

On 2026-12-21, all 43 regression tests passed and the solution built with zero warnings and errors. The native Wayland app and packaged AppImage exercised RadioTapok's 36 localization keys and two languages, duplicate language validation, language add and rename dialogs, translation edits, scrolling, save/reload, default-language synchronization, delete confirmation and cancellation, and discard restoration. The locally exported test project re-imported with all 33 tracks and edited localization values. Windows x64 publishing and ZIP validation succeeded. The [in-game playback check](#in-game-playback) followed in Stage 9.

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

Sources requiring audio conversion trigger the conversion dialog when the preference is enabled. Choose Convert, Convert and remember the preference, Skip tracks requiring conversion, or Cancel. Skipping excludes those track references from music definitions, category membership and their unreferenced localization keys. A project with zero remaining tracks reports a validation error. FFmpeg is optional for exports that only copy OGG audio and prepare covers.

The page shows file preparation and generated-script progress, the final result and cancellation controls. Project switching and other editing actions are disabled while exporting. A canceled or failed export restores the controls, and successful publishing reaches 100%. Re-exporting to an existing folder requires confirmation and replaces the complete previous export only after staging succeeds. Original source directories and paths are protected. The Open output folder action opens the successful destination in the desktop file manager.

On 2026-12-21, all 51 regression tests passed and the solution built with zero warnings and errors. The packaged native Wayland smoke test verified canceling the conversion prompt, skipping MP3 without FFmpeg, preserving a prior export after FFmpeg failure or cancellation, confirmed replacement and the final full mixed-media export. It also checked the remembered path and conversion preference, progress completion, source-media preservation and restored navigation. Windows x64 publishing and ZIP validation succeeded.

The retained game test export is `artifacts/step6/game-test/RadioTapok_Vic3ModHelper_Test/`. It contains five albums, 35 OGG tracks, English and Russian localization, and five 800 × 450 DDS covers. All 33 original tracks and three original covers match the Workshop subscription byte-for-byte. The two new audio files are five-second generated test tones. The test mod was copied to the actual local Victoria 3 mod directory as a separate named folder. The isolated native launch failed during Vulkan initialization, and the normal Steam launch failed before opening Paradox Launcher with a missing `libdl.so.2` runtime error. Those launch failures blocked the milestone 6 test. The later [RadioTapok listening test](#in-game-playback) passed.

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

### Expanded media formats

The file picker lists common audio and video formats and offers an all-files filter. Select FLAC, WAV, AAC/M4A, MP3, OGG/Opus, or an audio-bearing MP4, MOV, MKV, WebM or AVI file. FFprobe identifies the first audio stream and reads its duration for formats other than ordinary MP3 or Ogg Vorbis. Files with no readable audio stream report a per-file import diagnostic. The original source stays linked to the track, and exporting produces Ogg Vorbis using the bundled FFmpeg. Existing Ogg Vorbis music is copied byte-for-byte. The conversion dialog can convert or skip all tracks requiring conversion.

The expanded bundle enables native audio codecs and local media demuxers and parsers. See the [build recipe](../packaging/ffmpeg/README.md). Local previews are in `artifacts/media-formats/`. The packaged UI smoke test accepts `VIC3_UI_TEST_EXTENDED_MEDIA=1` in addition to the prior fixture and bundled-FFmpeg settings to exercise FLAC, MP4 and Ogg Opus import and export.

On 2026-12-22, all 54 regression tests passed with the expanded bundle. The native Wayland AppImage exported the 38-track RadioTapok test project using the bundled tools with system PATH unavailable. The Windows converter also produced Vorbis from FLAC, WAV, M4A, Ogg Opus, MP4 and WebM under Wine. The updated Linux AppImage is 47.04 MiB, the Linux archive is 50.25 MiB, and the Windows ZIP is 79.50 MiB. The corresponding FFmpeg source archive is in the same artifact directory.

### Imported mod preview images

Home displays the selected installed mod's launcher thumbnail (`.metadata/thumbnail.png`) or its Workshop thumbnail (`thumbnail.png`) if a launcher thumbnail is absent. The current imported project's preview appears alongside its metadata. The preview is read from existing imported resource references, so older saved projects also display it. Missing or unreadable files show a diagnostic or an empty preview. The exporter preserves both images byte-for-byte when present. If an imported mod has only the root Workshop thumbnail, the exporter also copies it to `.metadata/thumbnail.png` so the Paradox Launcher can display it.

The preview builds in `artifacts/mod-preview/` use the expanded FFmpeg bundle. All 55 core regression tests passed, including root thumbnail discovery, save/reload and preserved export. The native Wayland smoke test checked selection, import, switching to a project without a preview, reopening RadioTapok and byte-preserving export of its original 700 × 700 thumbnail.

The launcher log for RadioTapok 1.6 confirmed that the local mod was recognized with a missing launcher thumbnail even though its root PNG matched the Workshop source. The corrected previews in `artifacts/launcher-thumbnail/` export both paths. The current local RadioTapok export was repaired by copying its original PNG into `.metadata/thumbnail.png`. The two thumbnail locations are also documented in the [Victoria 3 modding community template](https://github.com/Victoria-3-Modding-Co-op/Mod-Template/blob/main/README.md#final-adjustments).

On 2026-12-22, a subsequent real launcher scan logged `Thumbnail found` for the repaired local RadioTapok mod, and the launcher database recorded its `.metadata/thumbnail.png` path. All 56 regression tests and the packaged native Wayland smoke test passed, including distinct launcher/Workshop thumbnails and the fallback copy for a root-only thumbnail.


### Audio export quality and headroom

The Export page allows selection of Vorbis VBR quality (−1 to 10) and fixed conversion gain (−12 to 0 dB). Quality 9 and −2 dB are the defaults. The selected values are remembered after a successful export. The quality setting controls the encoder's fidelity and approximate bitrate. The gain applies a uniform attenuation before encoding, preserving the relative levels of the source and allowing room for encoding-induced peaks. Existing Ogg Vorbis tracks are copied without re-encoding. [FFmpeg Vorbis options](https://ffmpeg.org/ffmpeg-codecs.html#libvorbis).

Analysis of the seven FLAC tracks in the saved RadioTapok 1.6 project found 44.1 kHz, stereo, 16-bit source audio and quality-5 Vorbis output at about 155–160 kbps. The average low-frequency RMS level below 150 Hz remained within 0.024 dB of the original, but decoded sample peaks exceeded full scale by 0.80–1.13 dB. The FMOD 2.02.11 library shipped with the installed Victoria 3 decoded the old seven exports with 4,947 samples at the 16-bit PCM endpoints in total. The expanded bundled FFmpeg encoded the same sources at quality 9 and −2 dB, resulting in true peaks between −2.3 and −2.0 dBTP and zero decoded samples at full scale in the game’s FMOD library. A quality-10 file also decoded successfully. The seven converted tracks occupy 63.63 MiB compared with 29.54 MiB before. This directly validates the tested 44.1 kHz stereo Vorbis streams in the installed game’s decoder. [FMOD supported sound formats](https://www.fmod.com/docs/2.02/api/core-api-sound.html#fmod_sound_type).

The local quality measurements, compatibility logs and updated application previews are in `artifacts/audio-quality/`. A separate high-quality RadioTapok export is provided in `artifacts/audio-quality/game-test/RadioTapok_High_Quality_Test/` for testing.

All 57 regression tests and the packaged native Wayland smoke test passed with the quality and gain controls. The Windows converter produced 44.1 kHz stereo Vorbis at nominal 320 kbps with −2 dB gain under Wine. Offline decoding of the final seven converted tracks in the full 40-track test export with Victoria 3's installed FMOD library produced zero samples at full scale.
