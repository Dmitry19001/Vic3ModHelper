# Per-track audio tuning and FMOD preview

## Goal

Let the user audition the source and the actual Ogg Vorbis candidate for each track, compare measured playback levels and adjust conversion quality and gain independently. Final export uses the same audio preparation as the audition. The workflow applies to the existing music-mod editor on CachyOS/KDE Wayland and Windows x64.

## Current evidence

The Export page sets project defaults for Vorbis quality and gain. New projects start with the user's preferences, initially quality 9 and −2 dB. Optional `Song.Tuning` fields override each value and opt existing Vorbis tracks into re-encoding. `AudioConverter` prepares the first audio stream with bundled FFmpeg. `ModExporter` writes into staging and can reuse verified full-file previews.

We loaded the FMOD 2.02.11 Core library shipped with the installed Linux version of Victoria 3 and decoded the actual RadioTapok tracks offline. The old quality-5 export of the seven FLAC sources produced 4,947 samples at the 16-bit PCM endpoints in total. The quality-9 render at −2 dB produced zero such samples, and the maximum-quality-10 Vorbis test file decoded successfully. The improved seven-track set measured between −2.3 and −2.0 dBTP. These results establish decoder compatibility for the tested 44.1 kHz stereo Ogg Vorbis streams. Native Linux preview playback passed. The [in-game test](#radiotapok-in-game-test) below used a lower gain to match the older tracks.

The measurements also show why track-specific tuning matters. The best headroom for a quiet recording can differ from a heavily mastered track, and the useful bitrate can differ by source. A track should be auditioned from its own original source and approved using its own output settings.

## User workflow

1. Select an album and a track in Music Manager, then open **Audio tuning…** in the selected-track editor. Use a focused editor with previous/next track navigation so a full album can be reviewed without repeatedly opening dialogs.
2. Show the source format, sample rate, channels, duration, current game output path and effective export settings. Identify whether the track inherits the export defaults or has custom settings.
3. Choose quality and gain. Each field can independently inherit its default or override it. The initial controls match the existing encoder range of −1 to 10 and gain range of −12 to 0 dB in half-step increments. Resetting an override restores inheritance.
4. Select **Render and analyze** to encode the complete track with its effective settings. Display the actual resulting format, bitrate, estimated contribution to mod size, and peak and loudness measurements. Editing a setting invalidates the displayed result until a new preview is ready.
5. Play the original source or the rendered Ogg file using the same FMOD playback backend. Include play/pause, stop, seek, time display, monitoring volume, optional loop region, and synchronized A/B switching. Offer level-matched A/B playback by attenuating the louder version for listening only. The monitor volume and comparison adjustment have no effect on the exported file.
6. Run **Analyze** for a whole-track inspection. Show a compact waveform with regions of high decoded peaks, the actual true peak in dBTP, FMOD full-scale sample count, integrated loudness in LUFS, and the before/after levels. Let the user jump to the loudest section and listen to it.
7. Offer a suggested fixed gain based on the measured converted result. Apply it only when the user chooses the suggestion, then rerender and verify. The user can increase quality, select another gain, and listen again. Save approved settings with the project using the existing Save/Discard workflow.
8. The Export page continues to set the fallback quality and gain, and shows the number of tracks with overrides, tracks that will be converted and estimated output size when preview information is available. Export uses the effective setting for every track.

For existing Ogg Vorbis tracks, the default is to play and analyze the existing file and copy it during export. Provide an explicit **Re-encode this track** choice for tracks that require processing. Offer relinking to the original lossless source when available. Higher quality from an already lossy source cannot restore information previously removed by encoding. This gives the user control over which original tracks receive additional processing.

## FMOD integration

### Runtime discovery and licensing

Load the FMOD Core runtime directly from the user's installed Victoria 3 game directory at runtime. The app package contains the audio host and its native interop code, and the game installation supplies the decoder and playback library. Linux discovery covers Flatpak Steam, native Steam and Steam library folders; Windows discovers the installed Steam library. Both offer a game-directory picker. Verify the game directory and CPU architecture, then load the absolute path of the matching library from the game's binaries directory (`libfmod.so` or its versioned target on Linux, the shipped FMOD Core DLL on Windows). Remember the game installation directory rather than the library version so discovery follows game updates.

#### Game installation discovery

Check the remembered game root first. If it is unavailable or has no usable FMOD library, build a deduplicated list of Steam installations from the following platform-specific locations.

| Platform | Steam root candidates |
| --- | --- |
| Windows | Steam's installation paths from the current-user and machine Valve registry keys (including the 32-bit registry view), `%ProgramFiles(x86)%/Steam` and `%ProgramFiles%/Steam`. |
| Native Linux | `$XDG_DATA_HOME/Steam` when configured, `~/.local/share/Steam`, `~/.steam/steam`, `~/.steam/root` and `~/.steam/debian-installation`. |
| Flatpak Steam | `~/.var/app/com.valvesoftware.Steam/.local/share/Steam` and the Steam root links in that Flatpak's user directory. The current CachyOS installation uses the first path. |

For every existing Steam root, read `steamapps/libraryfolders.vdf` to find additional libraries, including separate disks and custom Steam installation locations. Follow the documented-by-local-installation Steam KeyValues structure, including quoted paths and both older and current library-folder layouts. Look for Victoria 3's app manifest `steamapps/appmanifest_529340.acf` in each library and read its `installdir` to resolve the actual game folder under `steamapps/common`. Also check `steamapps/common/Victoria 3` directly when a manifest is unavailable. The observed Flatpak installation has application ID `529340`, `installdir` set to `Victoria 3`, and the decoder at `binaries/libfmod.so`.

A usable candidate is the Victoria 3 **game root**, containing the game executable (`binaries/victoria3` on Linux or the corresponding Windows executable), game data and an appropriate 64-bit FMOD Core runtime in the binaries directory. Normalize paths and account for Steam symlinks/junctions to avoid duplicate results. If there are multiple valid installations, let the user select the intended one. If automatic discovery fails, show a **Browse game folder…** action in Settings that accepts the game root even if it is outside a Steam library. Show the selected path, discovery status and detected FMOD version; remember a successful selection for subsequent runs and allow a fresh search after moving or updating the game. Keep export usable while an unavailable installation is being located.

The installed Linux runtime is FMOD 2.02.11. The offline proof used the documented `FMOD_System_Create`, `FMOD_System_GetVersion`, `FMOD_System_CreateSound`, `FMOD_Sound_GetFormat`, and `FMOD_Sound_ReadData` APIs. Detect the installed library on every audio-host startup, validate its required exports and compatible API family (initially 2.02), and display the version reported by `FMOD_System_GetVersion`. Re-check the library identity before starting another audition after a game update. Restart the audio host to load the updated runtime and refresh FMOD-specific decoder measurements. This keeps preview playback and compatibility checks tied to the selected game's actual decoder. A major/minor API change needs a matching adapter update; unsupported versions produce a useful diagnostic and the normal export workflow remains available. [FMOD 2.02 system API](https://www.fmod.com/docs/2.02/api/core-api-system.html), [FMOD 2.02 sound API](https://www.fmod.com/docs/2.02/api/core-api-sound.html).

FMOD is separately licensed. Its licensing page directs non-game projects to discuss applicable terms with FMOD. Confirm with FMOD/Paradox whether using the installed game runtime in a separate mod helper is covered and which terms apply to distributing the integration. Keep the game's proprietary libraries and banks outside Git, AppImage and Windows ZIP packaging. The runtime is supplied by the selected Victoria 3 installation. [FMOD licensing](https://www.fmod.com/licensing/).

### Playback and measurement

Implement a small optional audio host using .NET 10 native interop against the documented FMOD C API. A separate process is preferable because it isolates native runtime/ABI failures from the Avalonia editor and can unload the library when the host exits. The desktop app sends playback, seek, pause, stop, volume and analysis requests through a local process connection. The host opens the specified local audio file, controls a single audition channel, periodically updates FMOD and reports time, state, format and diagnostics. Close and release sound and system handles when switching tracks or exiting; keep offline reading separate from the actively playing stream.

Use `System::createStream` and `System::playSound` for music, with non-blocking loading where needed. On CachyOS, test FMOD's native PulseAudio output through PipeWire's PulseAudio compatibility service; on Windows use native WASAPI. Avalonia remains on its native Wayland backend for UI. No display server is required by the audio host itself. [FMOD streaming and playback](https://www.fmod.com/docs/2.02/api/loading-and-playing-sounds-in-the-core-api.html), [FMOD output types](https://www.fmod.com/docs/2.02/api/core-api-system.html#fmod_outputtype).

Play supported source audio directly through FMOD where possible. For a video source or another codec the installed FMOD runtime cannot load, extract its first audio stream to a temporary PCM WAV via FFmpeg for the source side of the A/B comparison. Use the actual encoded Vorbis file for the converted side. Support accurate seek to the same approximate source time across the two versions.

An independent FMOD Core system reproduces the game's codec decoding path, including any PCM saturation. Victoria 3's live FMOD Studio banks, audio profiles, mixer, surround configuration and volume settings can affect in-game sound. Label the preview with the FMOD runtime version and verify the completed test mod separately in the actual game.

Keep the conversion and analysis services independent from runtime availability. If FMOD is unavailable, the application can still render and analyze files and export mods. A portable audio playback fallback can feed FFmpeg or NVorbis-decoded PCM to SDL3's audio streaming interface. The UI would identify the fallback decoder so users know which measurements come from the game runtime. [SDL3 audio stream playback](https://wiki.libsdl.org/SDL3/SDL_OpenAudioDeviceStream).

## Project data and export integration

Introduce a shared audio settings representation for quality, fixed gain and the explicit choice to re-encode existing Vorbis audio. Store project-level defaults in an optional field on `Mod`, initialized from the current `AppConfig` export preferences. Older projects with no new fields resolve to the current export defaults. Persist the project defaults when the user saves them, while retaining the application's remembered defaults for newly created projects.

Store optional per-track overrides on `Song` so the existing iteration-5 JSON files remain readable. A track can inherit quality and override only gain, or vice versa. Resolve effective settings once in a reusable service and use that service in both audio preview and export. The export page's defaults affect inherited fields; explicit overrides remain in the project when defaults are changed.

The core already allows several album categories and definitions to share a single exported `MusicPath`. Apply audio settings consistently to every reference to the same normalized game audio output path, as the existing relinking workflow does for shared media. Validate conflicting source/settings combinations in the exporter. Tracks that share the same source file but export to distinct game paths can have independent settings. Preserve game definition IDs, localization keys, and playback properties. Relinking invalidates the cached render and analysis while retaining the user's selected settings for review.

Refactor `AudioConverter` and `ModExporter` to accept the effective settings for each output audio file. The export plan should distinguish unchanged valid Vorbis files from files requiring conversion. Existing conversion-confirmation and skip behavior applies to all tracks requiring conversion, including explicitly re-encoded Vorbis tracks. Staging continues to protect the old export against failed or canceled preparation.

## Rendered preview and analysis

Use one conversion pipeline for preview and export, with the same source path, selected audio stream, quality, gain, and codec options. Render the full track into a temporary cache file, verify readability, and publish the cached file only after success. This makes the preview a complete candidate for the actual export and allows whole-track peak measurement even when the user listens to a short segment.

Identify a rendered file by the source file fingerprint, effective conversion settings, and FFmpeg build/version. Store cache files under `ApplicationPaths.CacheDirectory`, outside the user's original mod and project paths. Invalidate renders when the source changes, settings change, a source is relinked, or the converter changes. Retain the identity of the installed FMOD runtime (library hash and reported version) with its decoder measurements; a game update invalidates those measurements while a valid FFmpeg render can be analyzed again. Cancel obsolete conversion requests when switching tracks. Reuse an exact validated preview file during export when the cache identity still matches; when it does not, regenerate using the same effective configuration. Keep cache size bounded and remove unused files after playback closes.

Compute floating-point sample and true peaks from a complete decode using FFmpeg analysis filters (`astats`, `ebur128` with true-peak measurement), plus integrated loudness and a downsampled waveform. Extend the minimal FFmpeg bundle with the relevant local analysis filters and PCM/null output support. For each rendered Ogg, additionally use FMOD's offline `Sound::readData` to count PCM samples at full scale, as in the previous compatibility experiment. Locate peaks/clipped regions on the timeline and permit jumping or looping there. This is diagnostic information; hearing comparisons remain important. [FFmpeg audio analysis filters](https://ffmpeg.org/ffmpeg-filters.html#ebur128).

Start with a suggested encoded true-peak target of −1 dBTP. Measure a candidate before suggesting a gain. When the measured peak exceeds the target, propose additional attenuation proportional to the difference, rounded down to the next half dB. Re-encode from the original source, measure the new output again and show whether the target was reached. For quiet material, a zero-gain candidate may already satisfy the target. Gain recommendations preserve the relative dynamics within the track. They do not automatically apply a limiter, EQ, or loudness processor. The user decides whether the result sounds preferable and saves the override.

Provide a batch **Analyze album/all tracks** workflow once track-level verification works. Present per-track recommendations, current settings and actual clip counts. Allow applying suggestions to selected tracks and explicitly replacing existing custom values. Any further processing controls, such as a bass/treble shelf or album loudness balancing through fixed gain, should be added as a separate opt-in refinement using the same render and audition pipeline after evaluating the initial workflow.

## Implementation milestones

| Step | Work | Acceptance check |
| --- | --- | --- |
| 8.1 | Installed-game FMOD runtime discovery, library/version detection after game updates, API-version proof of concept and optional native playback host. Establish the licensing path for distribution. | The host can play, pause, seek and stop an actual rendered RadioTapok Ogg on CachyOS/KDE without XWayland. Discovery finds the current Flatpak installation and additional Steam libraries; manual game-root selection works when automatic discovery fails. Missing/unsupported runtime produces a useful status. Repeat discovery and playback on Windows. The existing app still exports without FMOD. |
| 8.2 | Project-level defaults, per-track quality/gain overrides, explicit Vorbis re-encoding, shared-path synchronization and effective settings in the exporter. | Save/reload retains both inherited and custom values. Two tracks export at different selected qualities and gains. Shared game paths remain consistent. Original Vorbis files are copied when unchanged. Existing project and export regressions pass. |
| 8.3 | Audio tuning editor, FMOD source/rendered audition, synchronized A/B transport, full-length render cache and preview-to-export reuse. | Play the original FLAC and rendered Ogg, switch while seeking, adjust settings and render again. Export copies the verified cached candidate byte-for-byte when valid. Project changes and cancellation release audio resources and remove stale previews safely. |
| 8.4 | Per-track waveform, FMOD full-scale sample analysis, true peak, LUFS, bitrate and suggested fixed gain. | Real RadioTapok source and old-export measurements agree with the saved analysis; user-selected suggested gains rerender to the target or report remaining peaks. Video/FLAC sources, existing Vorbis, missing media and malformed files receive appropriate results. |
| 8.5 | Album/all-track analysis, selected application of suggestions, export summary, native Windows acceptance and real Victoria 3 listening checks. | Review all 40 tracks in RadioTapok 1.6, tune individual tracks, export a separate test mod and verify both source-preserving and converted tracks in the launcher and music player. Run the normal regression suite and packaged Wayland/Windows checks. |

### Step 8.1 verification — 2026-12-27

The [preview dialog](Vic3ModManager/README.md#game-audio-preview) opens an existing track or rendered file. It runs the optional FMOD host in a child process. The app remembers the game root, revalidates the library path and contents on the next audition, and reports the version from the loaded runtime.

- The solution built without warnings or errors. All 60 tests passed, including Steam library discovery, stale preferences, incompatible binaries and mixed-media export.
- With `DISPLAY` unset, the AppImage passed 145 UI checks on CachyOS/KDE Wayland using `--appimage-extract-and-run`. The test session denied the default FUSE mount. The preview discovered the Flatpak copy of Victoria 3 and loaded its FMOD 2.02.11 library. The converted RadioTapok Ogg played, paused, sought, resumed and stopped. The manual selection handler connected to a temporary game root and a changed library link triggered a reload.
- The standalone host rejected an invalid root, absent or incompatible libraries and missing FMOD symbols. It recovered after invalid media, handled the end of playback and exited when its client disconnected. Original game, mod, project and preference files checked before and after the tests were unchanged.
- The Linux archive and Windows x64 ZIP include the matching FFmpeg tools and exclude FMOD binaries and music. Native Windows discovery and playback still require a Windows installation. Confirm the distribution terms with FMOD and Paradox before public release. The current artifacts are local previews.

### Steps 8.2–8.5 verification — 2026-12-27

The [audio tuning editor](Vic3ModManager/README.md#tune-a-track) and project/export changes are implemented on `experimental`. Local results and builds are in `artifacts/step8/`. The Linux AppImage ran with `DISPLAY` unset using `--appimage-extract-and-run`. All 66 regression tests and 178 packaged UI checks passed.

| Step | Evidence |
| --- | --- |
| 8.2 | Project Save and Discard, independent inheritance, shared output settings and conflicts, explicit Vorbis re-encoding and skip behavior passed. Two files from the same source exported at 160 and 320 kbps nominal bitrate. |
| 8.3 | Routed pointer drags on the volume and timeline sliders, mute and restore, switching A/B while playing and paused, and cancellation passed. Tests covered a modified cache entry and changes to source or gain. Exported audio matched its verified preview byte for byte. |
| 8.4 | FFmpeg streamed floating-point samples into 50 ms windows and measured true peak and LUFS. The installed FMOD 2.02.11 decoder independently counted full-scale 16-bit samples. The seven previous quality-5 versions totaled 4,947. The quality-9, −2 dB renders totaled zero and measured −2.3 to −2.0 dBTP. These measurements do not establish how the in-game mix sounds. |
| 8.5 | All 40 tracks in the local RadioTapok 1.6 project were analyzed. A separate export reimported with four albums, 33 original Ogg files and seven converted tracks. The UI verified suggestions for the seven-track FLAC album, protected custom gain, selective application, reanalysis and cancellation. Windows FFmpeg conversion, PCM output, true peak and LUFS passed under Wine. |

The launcher had not scanned the separate `RadioTapok Stage 8 Test` folder during this run. The later listening test used the tuned RadioTapok 1.6 project.

## RadioTapok in-game test

**Passed on 2026-12-28.** The mod author confirmed that the tuned music sounded good in Victoria 3 on Linux. The test used the 40-track RadioTapok 1.6 project. All seven FLAC tracks in Блицкриг (`Blitzkrieg`) had per-track overrides of **Vorbis quality 9 and −10.5 dB total gain**. The other 33 tracks kept their original Ogg Vorbis audio.

The seven source recordings were substantially louder than the rest of the mod. The earlier −2 dB setting provided headroom, but the converted tracks were still much louder than the older tracks. The following measurements come from offline analysis.

| Audio | Integrated loudness |
| --- | ---: |
| 33 existing Vorbis tracks | −16.6 LUFS median |
| Seven FLAC sources | −6.5 to −6.0 LUFS |
| Seven quality-9 renders at −10.5 dB | −17.1 to −16.5 LUFS |

The seven tuned renders measured −10.8 to −10.6 dBTP. The game's FMOD 2.02.11 decoder reported zero full-scale samples across those renders. The listening result covers the in-game mix. It does not imply a separate listening check for each track.

For another album, compare its loudness with the surrounding tracks before choosing a gain. The application defaults remain quality 9 and −2 dB. The launcher thumbnail, native Windows desktop and game-library playback, and FMOD/Paradox distribution terms still need separate verification.
