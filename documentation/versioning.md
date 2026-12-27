# Versioning

Every version number in the project, what it protects, and when to bump it. Check this before every release build.

## Quick reference

| If you changed... | Bump | Example | Where |
|---|---|---|---|
| Anything that can change how a match plays out: gameplay logic, the World update loop, bot logic, RNG draws, how map or sprite data is interpreted | Engine BREAK (resets PATCH) | `12.3` -> `13.0` | `src/Shared/Versions.cs` |
| What goes over the network or into a replay file: input sync packets, `MatchSettings`, `ReplayData`, relay server protocol | Engine BREAK (resets PATCH) | `12.3` -> `13.0` | `src/Shared/Versions.cs` |
| Official map or sprite JSON data (tiles, instances, nav meshes, hitboxes, frame durations) | Engine BREAK (resets PATCH) | `12.3` -> `13.0` | `src/Shared/Versions.cs` |
| Messages between the game and the master server (`MasterServerProtocol.cs`), in a way that older games can't use the new master server | `MasterServerVersion` BREAK (resets PATCH), and `MasterServerProtocol.UdpPort` so both can run side by side | `1.2` -> `2.0` | `src/Shared/Versions.cs` |
| Anything else in the master server | `MasterServerVersion` PATCH | `1.0` -> `1.1` | `src/Shared/Versions.cs` |
| Anything else in the game (images, menus, rendering, audio, HUD, options, UI text, performance with identical results) | Engine PATCH | `13.0` -> `13.1` | `src/Shared/Versions.cs` |
| Something in the map or sprite editor that makes existing workspaces or exports need work to keep using, i.e. a workspace format change or an export format change that needs everything re-exported | `EditorVersion` MAJOR (resets MINOR) | `1.2` -> `2.0` | `src/Shared/Versions.cs` |
| Anything else in the map or sprite editor: tools, scripts, export options, validations, fixes | `EditorVersion` MINOR | `1.1` -> `1.2` | `src/Shared/Versions.cs` |
| Skin conversion output (`SkinConverter.cs`, `ZSprite.cs`, `RgbaImage.cs`) | `SkinConverter.Version`, then rerun the sprite editor's `gcs` script and export so `char.png` (the default skin) matches | `1` -> `2` | `src/SkinConversion/SkinConverter.cs` |
| The encoded export format | `FormatVersion` | `1` -> `2` | `src/Shared/ExportedFile.cs` |

A release only needs the biggest bump that applies: a release with both a gameplay change and a menu fix goes `12.3` -> `13.0`, not `12.4`.

When unsure whether a change affects netcode or replays, bump BREAK. A needless bump only costs compatibility with the previous release. A missing one lets mismatched clients join a match and desync partway through, or lets replays load and play back wrong.

## Engine

`EngineVersion` is `BREAK.PATCH`. BREAK plus `AppId` makes `Versions.BackCompatId` (i.e. `ZBR_0`). It's the only thing that decides compatibility:

- **Online play:** players and hosts use it as the connection's app identifier, so builds with a different one can't connect to each other at all.
- **Replays:** a replay stores the `BackCompatId` it was recorded with and won't load in a build with a different one.

So any BREAK bump makes the new release incompatible with every older one. Master servers don't need updating for it, since they only use it to show players the matches they can join. A PATCH bump changes nothing about compatibility: the top right of the game's menus (outside a match) is the only place it shows.

The website shows each version next to its download links: `EngineVersion` on the home page, `MasterServerVersion` on the Hosting a Master Server page and `EditorVersion` on the Modding page. The release scripts update these (see [Releases](#releases)).

### What counts as affecting netcode or replays

The game is deterministic lockstep (see `src/Engine/documentation/netcode/`): every client and every replay playback simulates the match itself from the same inputs. So anything that can make the simulation come out differently for the same inputs breaks compatibility, even a one-frame or one-pixel difference:

- Gameplay code: anything run by the World update loop, characters, items, damage, collision, the storm, pickups, bots (they're simulated on every client).
- RNG: adding, removing or reordering draws from the match's shared RNG.
- Code that loads map or sprite data into the simulation, i.e. how sections, tiles, hitboxes or nav meshes are read and turned into game objects.
- Anything serialized for the network or replays: input packets, `MatchSettings`, `GameModeSettings`, `ReplayData` (protobuf members), relay server messages.

Things that don't: rendering, shaders, menus, sounds and music, HUD, options and controls, chat UI, logging, and performance changes that keep the simulation identical.

### Asset changes need a bump too

Players' map and sprite files are compared with checksums (`AssetChecksums`, `WorkspaceChecksum`): before joining an online match, against the host's, and when loading a replay, against the ones it was recorded with. A mismatch gives an error instead of a desync, but still means the two builds can't play together or share replays, so a release that changes official map or sprite JSON data needs a BREAK bump for clarity. The checksums are a safety net for custom assets, tampered files and forgotten bumps, not a replacement for one.

- Images aren't part of the checksums, so a release that only changes those (or sounds and music) is a PATCH.
- Map exports stamp `EditorVersion` into `map.json`, which is part of the map's checksum. So if `EditorVersion` changed since the last game release, the next one needs a BREAK bump even if no map was edited.

### Why two numbers

Players can tell compatibility from the version alone: **the same first number plays together, a different one doesn't.** If you have `12.0` and a friend has `12.2`, you can play online and watch each other's replays, and the difference is only rendering, UI or quality of life changes. If they have `13.1`, you can't. No error message or in-game check is needed to work that out. In a lockstep game nearly every gameplay change breaks compatibility, so BREAK goes up most releases. That's expected, like the patch numbers of many live multiplayer games.

Two alternatives were considered and turned down:

- **Three numbers, with a MAJOR in front for big feature updates.** The game has no plans whatsoever for major updates with new features, so MAJOR would sit at `1` forever, a number every player reads past that makes the compatibility rule harder to explain.
- **Splitting the jobs**, as many online games do: a player-facing version that's bumped however reads well, plus a separate integer that only changes on a compatibility break (i.e. `NetcodeVersion = 12`, with `BackCompatId` built from it). Each number would then mean one thing, but compatibility would be hidden in a number players never see. "Can my friend and I play?" would only be answered by an error when connecting, instead of by comparing versions.

A fork that does want a big update number can put one in front, `MAJOR.BREAK.PATCH` (i.e. `2.13.0`). The build script accepts both shapes, and `BackCompatId` is everything but PATCH either way, so nothing else changes. Its players then compare the first two numbers.

## Releases

The game, master server and editors are each released on GitHub when their own version changes. See the [release process readme](../release_process/readme.md).

## AppId

Part of `BackCompatId`, so builds with different app ids never connect or share replays. Change it when forking the project into a separate edition, see [Forking](forking.md).

## Editors

`EditorVersion` is the one version of the map and sprite editors, which ship together, so a change to either editor bumps it. It names the download folder (`ZBR Editors vX.Y`) and shows in each editor's "Check version" menu. Map exports stamp it into `map.json` (`exportedEditorVersion`), and the engine refuses to load a map whose stamp is missing or has a different MAJOR, so a MAJOR bump forces every map to be re-exported. Nothing else compares it. It tells map makers what an update means for them, so bump it before each editor release by the biggest change in it:

- **MAJOR:** map makers have to do something to keep using what they made, i.e. migrate their workspaces or re-export their maps. A `FormatVersion` bump is one, since older exports stop loading.
- **MINOR:** anything else (tools, scripts, export options, validations, fixes), with existing workspaces and exports still working as is.

Like the engine's, the first number is the compatibility one: maps exported with the same MAJOR keep loading. There's no separate PATCH for fixes, since telling features from fixes says nothing about whether a map maker's work keeps working.

Editor versions are independent of the engine's: an engine bump doesn't need an editor bump, and the other way around.

There's no workspace format version. A change to the workspace JSON format that older workspaces can't load needs a migration (or, while nothing is released, re-saving the workspaces in this repo).

## Skin conversion

`SkinConverter.Version` is part of the key of each skin's cached conversion (`generated.bin`). Bump it whenever conversion output changes for the same input, so every player's skins are converted again. The default skin isn't part of that cache: it's `char.png` in the sprite workspace, so also rerun the sprite editor's `gcs` script, export, and commit the regenerated `char.png`, or the default Link stays converted the old way. Changes to the link frame data in `asset_workspaces/skin_workspace/data` are picked up without a bump. Run the skin export afterwards to regenerate the game's own skins' `generated.bin` files. See `src/SkinConversion/readme.md`.

## Encoded exports

`ExportedFile.FormatVersion` is stored in every encoded export file (`<file>.bin`). Bump it when the encoding itself changes. Exports in the old format then fail to load with a clear error until they're exported again. See `src/Editor/documentation/workspaces_and_export.md`.
