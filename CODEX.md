# Stage 10 · Experimental Codex integration

Vic3ModHelper 0.4.0 can use a locally installed Codex CLI to prepare changes to the open music mod. The same [project commands](Vic3ModManager.Core/Assistant/ProjectCommands.cs) power the chat sidebar and an optional external MCP connection.

## First session

1. Open a saved project. Finish editing any title or project fields before starting a turn.
2. Select **Codex → Connect**. The first check starts an empty, isolated thread. If prompted, use **Sign in** to complete login in your browser. The CLI manages authentication. Never paste passwords or tokens into chat.
3. Choose **+ Files** for audio, video, covers or a media folder. Folder selection includes supported files at the top level only. The panel accepts up to 100 selections. Keep the originals available for later preview and export.
4. Type a request and choose **Send** or press **Ctrl+Enter**. Try the following with your own files.

> Create an album from the selected FLAC files, use the selected PNG for the cover and add Russian and Finnish titles. Compare each track with the existing album, keep Q9 and suggest individual gains. Leave existing Vorbis tracks alone.

5. Review the proposed edits. Approved changes appear in the editor. Choose **Save** to keep them in the project file. Preview the result in **Music Manager → Audio tuning…** before exporting.

**Stop** cancels the active turn and drops its pending draft. Export uses the regular staging and replacement checks. If an export has already completed, undoing an edit only affects the project.

## Access and review

| Mode | Project access |
| --- | --- |
| Ask | Read context, check the project, measure tracks and recommend settings. |
| Assist (default) | Review the changes from an entire turn together. Rejecting the preview leaves the open project untouched. |
| Automatic | Apply additions and new tuning directly. Replacing an existing cover, translation or custom tuning still requires review. A failed operation also forces review of any successful edits. |

Export and undo require separate requests and confirmation. Choose the destination in **Export**. Replacing an existing export requires a second confirmation. The assistant has no tool to delete tracks, change the destination, save the project, run a shell command or modify original media.

The app keeps one undo snapshot for the last applied batch. Manual edits invalidate it. Saving keeps that snapshot while the same project remains open. Undoing a saved edit makes the project dirty again. Switching projects clears the snapshot. **Discard** retains its normal meaning of restoring the last saved state.

## Connection and data

- Use a trusted native `codex` or `codex.exe`. Detection checks absolute PATH entries, the user installation and common desktop or standalone locations. Desktop installations must expose a compatible CLI. **Settings → Browse…** remembers a manual selection in the app data directory. **Auto-detect** clears it.
- Each turn uses a dedicated `codex app-server --listen stdio://` process and an ephemeral thread. The app requires explicit confirmation of isolated dynamic tools and an empty environment list before sending a prompt. An incompatible CLI stops at this check. The CLI and account are separate from the desktop package.
- The configured Codex provider receives the request, recent chat, project instructions, project and album names, track identifiers, translations, selected file names and tool results. The tools send measurements and metadata. Audio, cover bytes and source paths stay local. Text you type or put in project titles and translations can be sent as written.
- **Codex → Settings** stores instructions for this project. A useful preference is “Keep Q9 for new encodes, match the reference album and preserve copied Vorbis.” The seven RadioTapok tracks used [−10.5 dB total gain](AUDIO_TUNING_PLAN.md#radiotapok-in-game-test). That value is specific to those recordings.
- The local conversation is plain JSON under `Conversations` alongside `Mods` in the app data directory. It retains up to 80 entries. Each turn sends up to 16 recent entries within 16,000 characters. **Clear chat** retains instructions. A project rename moves the chat. Replacing a project archives the previous chat separately. Chat files are excluded from mod exports.
- Removing attachments, closing the panel or changing projects revokes the selection. Imported tracks and covers become normal project references. The app can still analyze those project tracks.

## External Codex or MCP client

1. Choose **Ask** for read-only access or **Assist** to review external edits. Open **Codex → Settings → Enable MCP** and confirm the project.
2. Copy the generated command to a trusted terminal. On Windows use PowerShell. It registers a server named `vic3` in the external Codex CLI. If you already use that name, change it in the command. Other MCP clients can start the displayed executable with `--mcp` and the session ID as separate arguments.
3. Have the external client call `project_get_context` first. Every edit must supply the latest returned `revision`. Each external call is one batch and changes require approval even when the sidebar is in Automatic mode.
4. **Disable MCP**, close the sidebar or switch projects to revoke access. The same-user named pipe uses a fresh random ID for each session. No HTTP listener is started. Remove a stale CLI registration with `codex mcp remove vic3` before reconnecting.

An external client has its own permissions and conversation. The bridge only constrains operations performed through Vic3ModHelper. Only connect clients you trust with this project's metadata.

## Project commands

| Tools | Behavior |
| --- | --- |
| `project_get_context`, `project_validate` | Read current selection, 25-row pages, granted file IDs and localization rows. Run export preflight and list missing translations without publishing. |
| `audio_analyze`, `audio_match_album` | Analyze approved files or project tracks with local FFmpeg and optional configured FMOD. Compare planned output with a reference album’s median LUFS or an explicit target. |
| `album_create`, `tracks_import`, `cover_set` | Return generated IDs and keys, preserve import order and validate image files. |
| `localization_add_language`, `localization_update` | Add a language and update shared title keys. Check custom game language support separately. |
| `audio_apply_tuning` | Set per-output quality and total gain for converted tracks. Shared references change together. Copied Vorbis stays untouched. |
| `project_export`, `project_undo` | Request separate confirmation in the running app. |

Matching uses half-decibel steps within −12 to 0 dB and aims for a true peak of at most −1 dBTP. Recommendations are estimates. Remeasure the actual encode to verify peaks. The tool flags targets that the allowed gain range cannot reach safely.

## Regression coverage

[Core tests](Vic3ModManager.Tests/AssistantTests.cs) exercise permissions, invalid inputs, stale data, atomic edits, FLAC analysis, isolation, sign-in responses and streamed tool calls. The [desktop smoke checks](Vic3ModManager/Windows/MainWindow.AssistantSmokeTest.cs) exercise the real stdio relay, project context, rejected and approved edits, stale revisions and undo on temporary projects. Neither test suite needs a Codex account or a hosted model.
