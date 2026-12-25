---
name: export-workspaces
description: Export the repo's map and sprite workspaces into assets/ without opening the editors by hand, by running src/Editor/export_workspaces.ps1. Use for prompts like "export all the maps", "re-export oot", "the sprites need re-exporting", or after a change to a workspace or the export format that the game needs exported to see.
---

`src/Editor/export_workspaces.ps1` builds the editors (Debug), then launches them one at a time with `workspace=`, `export=` and `exportlog=` launch args. Each editor opens minimized, exports, and exits with code 0 on success or 1 on failure. Nothing is saved to the dev's editor config, so their last opened workspace is kept.

What exports where:
- `asset_workspaces/map_workspaces/X_workspace` -> `assets/maps/X` (full export, with tileset)
- `asset_workspaces/map_workspaces/X_workspace/sprite_workspace` (only oot has one) -> `assets/maps/X`
- `asset_workspaces/sprite_workspace` -> `assets` (named `sprites` in `-Only`)
- `asset_workspaces/music_workspace` -> `assets/music` isn't done by this script. Run `dotnet run --project src/AudioFileAdjuster -- --export-music` instead (see its readme). `setup_assets.ps1` at the repo root runs this script and the music export, to fill a fresh `assets` folder

How to run (PowerShell, from the repo root):
- Everything: `.\src\Editor\export_workspaces.ps1`
- Some: `.\src\Editor\export_workspaces.ps1 -Only oot,lightworld,sprites`, optionally `-Kind Map` or `-Kind Sprite`
- `-NoBuild` skips the build when the editors were just built. The build fails if an editor is open, since its exe is locked. Ask the dev to close it rather than killing it, since it may hold unsaved work

Reading the results:
- It prints each export's log, then a Name/Kind/Result table, and exits 1 if anything failed. Logs are kept in `%TEMP%\Royale2D_export_logs\<timestamp>`
- In this mode every prompt the export would have shown is written to the log instead, and yes/no questions answer No. So an export folder last exported from a different workspace (or one since moved or renamed) is refused, never replaced. Tell the dev and let them export that one by hand
- A FAILED export is usually a validation error (missing drop tiles, Gladiator spawns, indoor mappings, etc.). Fix it in the workspace only if that's what the dev asked for. Otherwise report it
- Warnings (i.e. no nav mesh) still export and show as OK, but mention them
- TIMED OUT means the editor was stuck on a dialog that doesn't go through `Prompt`. Find it and route it through `Prompt`, or report it

Exported files are encoded (`*.json.bin`) and gitignored. See AGENTS.md for decoding them, and `src/Editor/documentation/workspaces_and_export.md` for the export folder safety rules, which this mode follows unchanged.
