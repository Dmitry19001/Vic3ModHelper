# Native Wayland proof of concept

This separate project demonstrates the UI and packaging approach proposed in the [cross-platform migration plan](../../CROSS_PLATFORM_PLAN.md). It uses .NET 10 and Avalonia 12.2.2, with a direct native Wayland backend on Linux and Avalonia's usual Win32 platform detection on Windows.

The window provides a text input, scrollable track list, bundled cover image, owner-modal confirmation and open, save and folder pickers. Selected paths are displayed without writing project data. The main application was still WPF when this prototype was implemented; its [Avalonia migration](../../Vic3ModManager/README.md) began in milestone 3.

## Build and run

From the repository root, using an installed .NET 10 SDK:

```bash
dotnet build prototypes/WaylandProbe/WaylandProbe.csproj -c Release
dotnet run --project prototypes/WaylandProbe/WaylandProbe.csproj -c Release
```

On Linux, this requires a working Wayland session. `Program.cs` explicitly configures Skia rendering, HarfBuzz text shaping and the Wayland backend. The smoke test can run with the X11 `DISPLAY` variable unset and will close itself with the result as its exit code.

```bash
env -u DISPLAY dotnet run --project prototypes/WaylandProbe/WaylandProbe.csproj -c Release -- --smoke-test
```

The smoke test checks window initialization, text assignment, image loading, scrolling, modal window completion and reported storage-picker capabilities. Use the buttons in the normal window to test actual picker interactions.

### Self-contained release builds

```bash
dotnet publish prototypes/WaylandProbe/WaylandProbe.csproj -c Release -r linux-x64 --self-contained true -o artifacts/wayland-probe/linux-x64
dotnet publish prototypes/WaylandProbe/WaylandProbe.csproj -c Release -r win-x64 --self-contained true -o artifacts/wayland-probe/win-x64
```

Run the published Linux executable using `artifacts/wayland-probe/linux-x64/WaylandProbe`. On Windows, extract the full archive and run `WaylandProbe.exe`.

### AppImage

Download the x86-64 `appimagetool` from its [official releases](https://github.com/AppImage/appimagetool/releases) together with the x86-64 [Type 2 runtime](https://github.com/AppImage/type2-runtime/releases). Make the packaging tool executable, then pass the publish directory, tool, runtime and output paths to the script.

```bash
bash prototypes/WaylandProbe/package-appimage.sh \
  artifacts/wayland-probe/linux-x64 \
  artifacts/tooling/appimagetool-x86_64.AppImage \
  artifacts/tooling/runtime-x86_64 \
  artifacts/wayland-probe/Vic3ModHelper-WaylandProbe-x86_64.AppImage

env -u DISPLAY artifacts/wayland-probe/Vic3ModHelper-WaylandProbe-x86_64.AppImage --smoke-test
```

The script stages the published files into a temporary AppDir, adds the launcher, desktop entry and icon, sets readable/executable permissions and builds the AppImage.

## Milestone 1 results (2026-12-20)

Environment: CachyOS x86-64, KDE Plasma and KWin 6.8.4, Wayland session, SDK 10.0.405, Avalonia 12.2.2.

| Check | Result |
| --- | --- |
| .NET 10 SDK provisioned | Passed. Installed locally under ignored `artifacts/tooling/dotnet/`. |
| Prototype compiled | Passed, zero warnings and errors. |
| Direct Wayland startup | Passed with `DISPLAY` unset. A `WAYLAND_DEBUG=client` trace confirmed Wayland compositor and `xdg_wm_base` connections and window creation. |
| Basic controls and modal dialog | Passed the automated smoke test. Reported render scale after initialization was 120%. |
| Open, save and folder pickers | The user verified the three picker windows and modal dialog in the live KDE session. The picker cancellation results returned normally. Successful path selections still need checking during feature migration. |
| Self-contained Linux executable | Published and passed the smoke test. |
| Linux AppImage | Built without packaging warnings and passed the smoke test both normally and using `--appimage-extract-and-run`. |
| Windows x64 publish | Passed. Confirmed x64 Windows GUI executable and bundled .NET runtime DLLs. |
| Windows runtime launch | Pending a Windows machine. |

Generated outputs are in `artifacts/wayland-probe/` and are excluded from Git.

- `Vic3ModHelper-WaylandProbe-x86_64.AppImage`
- `Vic3ModHelper-WaylandProbe-linux-x64.tar.gz`
- `Vic3ModHelper-WaylandProbe-win-x64.zip`

The workspace drive rejected NuGet's colon-containing HTTP cache filenames. Setting `DOTNET_CLI_HOME`, `NUGET_PACKAGES` and `NUGET_HTTP_CACHE_PATH` to directories under `/tmp` resolved the restore failure without changes to the system .NET installation. Actual Windows startup and full-project feature parity remain later verification work.
