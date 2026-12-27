Acronyms: MPM = Moon Pearl Mode, MS = Master Sword, LW/DW = Light World/Dark World, BR = Battle Royale, BB = battle bus (phase), PTF = playtest flag (PlaytestFlags.cs)

Do not use internal modifier, only public for public stuff and no visibility qualifier for private

Do not write or run tests unless explicitly prompted. However, if you make a change that you believe is a strong fit for re-running an existing test, ask the user if they'd like it run.

Limit comments - usually avoid unless the code is complex or not already self documenting. If adding comments, try to limit to 1-2 lines unless if explaining something complicated. Avoid comments that can quickly get out of date, i.e. referencing other variables or code subject to change. This is a strong judgement call, and there are places where long comments or referencing code are genuinely important, so use your best judgement

File system security: if not careful, it's easy to accidentally mess up the user's filesystem. When doing file system operations, be VERY careful not to delete or overwrite the wrong file or folder. As much as possible, prefer writing new files which is non-destructive. Even for writes, be sure code doesn't do something stupid like accidentally write a million files in a loop or a 10GB file. Concrete rules:
- Editor code that deletes a folder must go through ExportFolder.Clear, which only deletes a folder that's missing, empty, or holds a .editor_export sentinel of the right kind, and call ExportFolderGuard.CanClear before deleting or writing any files. Never call FolderPath.Delete/Directory.Delete directly on a folder that could hold user files. A new export-owned folder gets its own kind. See src/Editor/documentation/workspaces_and_export.md
- Prefer refusing over offering to wipe. i.e. a non-empty folder picked for a new workspace is refused rather than emptied after a Yes/No
- Never resolve a path against the working directory (a bare relative path like "../../assets"), since it depends on how the program was launched and once wrote to C:/assets. Use PathConstants.FromAppFolder/appFolderPath, or have the user pick the folder, and refuse typed relative paths (ExportFolderGuard.GetNotFullPathError). The engine's release "./assets" is the one deliberate exception (Mac sets the working directory to the app bundle)
- Exports check the picked folder's name (map: X_workspace -> X, sprites: assets, custom_assets or the map's folder) as a hard error before anything else. Release builds skip the map name check, so players can name map exports anything except the folders that hold maps (maps, assets, custom_assets). Keep new export targets consistent with this

Website pages: when writing or editing the user facing site in docs/, follow documentation/website_pages.md (except docs/editor/, the editor Help Guide subsite, which has its own rules there). To preview it on localhost, run `node serve_site.js` at the repo root (in the background)

Custom settings and presets: adding, removing, renaming, showing or hiding a Custom Settings option, or changing anything else a preset saves, must update the site in the same change (How to Play's Custom Settings text and docs/preset_viewer.js), even when the task only asked for the game change. See "Custom settings and presets" in documentation/website_pages.md

Agentic loops: to profile, measure frame times, or run the online match tests, bots & emergent behavior tests ("bot tests"), bot stuck analysis or bot death review, use the agentic-loops skill (.claude/skills/agentic-loops/SKILL.md), which works from src/Engine/documentation/agentic_loops.md

Ad-hoc debug scenarios: to change what a Debug build launches into (items, start spot, bots, online, replays), use the adhoc-debug-scenario skill (.claude/skills/adhoc-debug-scenario/SKILL.md). When committing, never commit AdHocDebugTemp.cs, and ask before committing changes to AdHocDebugScenarios.cs, even when told to commit

Music: the source is asset_workspaces/music_workspace. assets/music is an unversioned export of it (trimmed past loop ends, volumes above 100% baked in, re-encoded), made by AudioFileAdjuster's Export music button or `dotnet run --project src/AudioFileAdjuster -- --export-music`, which the release build also runs. Edit music in the workspace, never assets/music. See src/AudioFileAdjuster/readme.md

Skins: the game's own skins are versioned in asset_workspaces/skin_workspace (skins, skin_voices, rejected_skins.json, plus the conversion data and references). assets/skins is an unversioned export of it (rejected skins left out, voices merged in, generated.bin made ahead of time), made by `dotnet run --project src/SkinConversion/SkinExporter`, which the release build also runs. Edit skins in the workspace, never assets/skins. See src/SkinConversion/readme.md

Exporting workspaces: to export map or sprite workspaces into assets/ without the editor UI, use the export-workspaces skill (.claude/skills/export-workspaces/SKILL.md), which runs src/Editor/export_workspaces.ps1. To fill a fresh assets folder with everything that can be exported (maps, sprites, music, skins), run setup_assets.ps1 at the repo root

Polish mode: when the dev wants to polish or tune values (offsets, timings, arcs) or asks to "burn in", use the polish-mode skill (.claude/skills/polish-mode/SKILL.md), which works from src/Engine/documentation/local_dev/polish_mode.md. Polish values live in a temporary hot reloadable JSON only while being polished, then get burned back into code

Releases and dev builds: to build or publish a GitHub release of the game, master server or editors, a dev build (a throwaway local Release build of one platform), or test the release scripts, use the release-builds skill (.claude/skills/release-builds/SKILL.md)

Versioning: documentation/versioning.md lists every version (engine, master server, editors, skin conversion, export format) and when to bump it. Engine and master server versions are bumped at release time, not per change, so don't bump them unless asked

Dependencies: the game and master server release builds are trimmed, so adding or updating a dependency of the engine, master server or Shared, or bumping .NET, must consider trim support. See documentation/dependencies.md

Encoded exports: sprite and map exports (assets/sprites, assets/spritesheets, assets/maps, and maps in custom_assets) store their JSON and PNG files encoded as <file>.bin, i.e. map.json.bin. They can't be read as text. To analyze one, decode it first with `dotnet run --project src/ExportDecoder -- <full path to file.json.bin>` (prints the JSON) or `-- <full path to export folder> <full path to new folder>` (decodes everything into a new folder). Usually prefer reading the workspace (asset_workspaces/), which is the plain source of the export. Code that reads exported files must go through ExportedFile (src/Shared) with the plain path, never FilePath/File directly. See src/Editor/documentation/workspaces_and_export.md

Map editor tile id deletion: deleting or renumbering tile ids must be done with extreme caution. A stale tile id that survives into a section grid crashes the editor and can corrupt saved map data. Prefer scripts/commands that don't delete or renumber tile ids at all. If one must, every place that can still reference the old ids must be cleared or remapped: section grids, tile clumps, tile animations, tileAboveId, the copy buffer, place/fill tools, undo history, etc. Tile deletion is deliberately not undoable. Any code that deletes or renumbers tile ids must remember to call ForceSaveAll afterwards, which clears undo history, the copy buffer, and tools (and say so in the script description). If you add new code that holds tile ids beyond a single call stack/commit/script, add its cleanup to ForceSaveAll.

Map locations: whenever you tell the user where something on a map is or happens, give its grid coords as "i,j" (row, column, in 8px tiles), the format the map editor's Snap to grid coords (Ctrl+G) takes. Name the map section too, and for a section other than main, also give "i,j,section" since Ctrl+G accepts that to jump straight there
