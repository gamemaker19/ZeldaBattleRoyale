# Forking

Guidelines and suggestions on what to change if you want to fork* the repo into your own game, mod or edition, and what you can leave alone. Mostly a list of every name, id, version and shared location a fork could collide with the original (or other forks) on. Of course, these are just suggestions and it's up to you if you decide to follow them, but doing so can help different variants of the game be usable and coexist across various players and groups with fewer headaches. (A fork with sufficiently minimal or superficial changes from the original repo may get by with sharing many, if not all the original values.)

If you only want to play with different content, a fork may be overkill: custom maps, custom skins and even sprite exports to `custom_assets` work without code changes (see the user-facing modding page, `docs/modding_and_tools.html`). Custom Settings and the Item/Pickup switch can also be used for light self-balancing of competitive matches. Forks are better when you want behavioral changes, more foundational balance changes that can't be addressed with the Custom Settings / Item Switch / etc, and ultimately your own vision and direction of the game.

**NOTE: when I say "fork", I don't necessarily mean literally using GitHub's fork feature. I mean broadly just copying the repo and working off your own Git history. Keep in mind that a public fork carries the same DMCA risk as this project.*

## Quick checklist

A quick checklist to make a fork a separate edition that can't accidentally mix with the original:

1. Change `AppId` in `src/Shared/Versions.cs` (it follows `ShortGameName` by default) to something likely to be unique.
2. Change `DocumentsFolderName` in `src/Shared/PathConstants.cs` (it follows `GameName` by default), so the fork's settings, replays and `custom_assets` don't share a folder with the original.
3. If you want Mac builds, change the Mac bundle identifier (`CFBundleIdentifier`) in `src/Engine/build/mac_files/Info.plist`.
4. Run your own relay server(s), built from the fork, and give players their address for `servers.txt`.
5. Rebrand whatever names players see. `GameName`, `ShortGameName` and `ExeName` in `src/Shared/Versions.cs` cover the window title, dialogs, exe, app and build file names. The website and icons are separate.

Royale2D is the engine's name, not the game's (see the [readme](../readme.md)), so namespaces, projects and `ROYALE2D_*` env vars can stay as they are.

## AppId and compatibility

The AppId is probably the biggest thing to change. It's a string identifying the name of your game, used for composing unique ids determining netplay and replay support. Players only see it in replay version errors and hosts in the relay server's startup message. The name players see is `GameName`, rebranded separately.

`BackCompatId` (`AppId` + `_` + the engine version without PATCH) is the only thing that decides whether two builds are compatible:

- **Online play:** it's the Lidgren `NetPeerConfiguration` app identifier for every UDP connection (relay server matches, relay clients, and direct P2P/LAN peers), so builds with a different one can't connect to each other at all.
- **Replays:** a replay stores the `BackCompatId` it was recorded with (`replayVersion`) and won't load in a build with a different one.

So a fork that keeps the original `AppId` and the same version (ignoring PATCH) will happily connect to the original's relay servers and players and load their replays, then desync, since the simulation differs. Change `AppId` if the fork only changes even a little gameplay that affects netcode/replays.

Nothing else reads `AppId`. In particular it doesn't namespace folders, ports or exports (below).

## Versions

All versions live in `src/Shared/Versions.cs` (plus two elsewhere), and [versioning.md](versioning.md) explains each one and when to bump it.

A fork's versions are its own. Since the new `AppId` already separates it from the original, it can keep numbering from where it forked or restart, whatever reads best to its players. It can also add a big update number in front (`MAJOR.BREAK.PATCH`), see "Why two numbers" in [versioning.md](versioning.md). The engine and relay server must still share everything but PATCH (the build script enforces it).

## Shared folders on a player's machine

None of these use `AppId`, so a fork that doesn't change them shares them with the original on the same machine:

- **Save folder:** `Documents/<DocumentsFolderName>` when the player chose (or on Mac, allowed) Documents, otherwise the game folder. It holds `options.txt`, `controls.txt`, `servers.txt`, `replays/`, logs, presets and **`custom_assets/`** (custom maps, skins and sprite exports). A fork sharing it would load the original's options and custom content, and list replays it can't play. Change `PathConstants.DocumentsFolderName`.
- **Debug folder:** the desktop (`PathConstants.debugFolderPath`). Dev-only output: debug logs, screenshots, `diagsessions/` and `r2d_*` files, plus the editors' and AudioFileAdjuster's configs if `saveDevConfigsOnDesktop` is set to true. Only matters if you develop the original and a fork on the same machine.
- **Editor workspaces:** `workspace_preferences.json` (gitignored) inside each workspace holds the dev's own paths.

## Networking

| What | Value | Where |
|---|---|---|
| Relay server TCP port | `10000` | `RelayServer.baseTcpPort`, `src/Engine/Netcode/RelayServer.cs` |
| Relay server match UDP ports | `10000` and up, one per match | `RelayServer.baseUdpPort` |
| P2P/LAN peer listen port | `11000 + playerId` | `NetcodeConfig.BaseUdpPeerListenPort` |
| Max UDP packet | `1200` bytes | `src/Engine/Netcode/NetcodeConfig.cs` |
| Library | `SpaceWizards.Lidgren.Network` `0.2.7` (maintained fork of Lidgren) | `src/Engine/Netcode/Netcode.csproj` |

The ports don't need changing: a different `AppId` already keeps the fork's connections apart, and two relay servers on one host only clash if both run at once.

There are no built-in relay servers. Players list them in `servers.txt` in the save folder (`host,Display Name` per line), which the game creates with only comments. So a fork has to run distinct relay servers (built from the fork, with the matching `BackCompatId`, see `src/Engine/build/build.ps1 -target relay`) and tell players the address. The relay server also does NAT punchthrough introduction for direct P2P connections, so it's needed for that too. LAN play needs no server.

Relay servers have to be redeployed on every BREAK bump, see [versioning.md](versioning.md).

## Assets and skins

- **Exported assets** (`assets/sprites`, `assets/spritesheets`, `assets/maps`, `assets/music`) aren't in git. Export them from `asset_workspaces/` with the editors (music with AudioFileAdjuster, see `src/AudioFileAdjuster/readme.md`), see `src/Engine/readme.md` and `src/Editor/documentation/workspaces_and_export.md`. The official maps are in `asset_workspaces/map_workspaces` and the game's sprites in `asset_workspaces/sprite_workspace`.
- **Asset checksums** (`AssetChecksums`, `WorkspaceChecksum`) compare players' map and sprite data before an online match and when loading a replay. A fork that changes official assets should change `AppId` to stay apart from the original, and bump versions for later asset changes as described in [Versioning](versioning.md#asset-changes-need-a-bump-too).
- **Skins** are versioned in `asset_workspaces/skin_workspace` and exported into `assets/skins` (not in git) by `src/SkinConversion/SkinExporter`, which the release build runs. The original's were downloaded from the ALTTPR (A Link to the Past Randomizer) skin collection. A fork can add or remove skin folders in the workspace by hand, see `src/SkinConversion/readme.md`. The workspace's `rejected_skins.json` lists skins the export leaves out.
- **Raw assets** (sounds, music, images, fonts, shaders) are tracked in git under `assets/`.

## License and attribution

The code is MIT (see `LICENSE` at the repo root), which doesn't cover the assets: most are Nintendo's, and the rest belong to the people in the website's credits page (see License in the root readme). Keep the license notices, `src/Engine/build/linux_libs/THIRD_PARTY_LICENSES.txt` for the bundled Linux libraries, and the skin credits (`https://alttpr.com/en/sprite_preview`) if your fork ships skins. The game is a fan game based on *The Legend of Zelda: A Link to the Past*, so a fork inherits that too.

## Docs to update

- `docs/` is the player-facing website, served by GitHub Pages (the folder name is a GitHub requirement). Its download steps, save folder paths and modding page name the original.
- `docs/editor/` is the editor Help Guide, a subsite of the website that also ships in the editor bundle.
- The readmes and `AGENTS.md` files describe the original's workflows.

## Periodic library updates

A well-maintained fork further out in the future would do well to keep its dependencies up-to-date. Latest supported versions of .NET are practically a given (unless you want to keep the game running on legacy, unsupported platforms, but this is less secure), as with Visual Studio. SFML/SFML.NET and other libraries can be upgraded as judgement calls.

On SFML.NET - this project is on 2.6.1 and skipped 3.0 (January 2026) on purpose. Its NuGet binaries raise the minimums to macOS 15 and glibc 2.38 (dropping Ubuntu 22.04 and Debian 12, for example), so it would drop support for some older OS's that may be useful to still support. It also brings rewritten bindings and a new audio backend to retest so was a big change in a project already under significant progress. At the time of this writing, 3.1 is coming soon and is the one to look at, mostly to avoid migrating twice and because its packages might not raise the minimums as much (check their minimum macOS and glibc first). Moving to 3.x is a real migration with breaking API changes, not just a version bump, but it also simplifies packaging, since the bundled Linux audio libraries and the Mac framework workarounds are no longer needed.

There isn't that much in 3.x that this project will benefit from, other than SFML.NET 2 no longer getting fixes. (Though as with any library, newer versions can also bring performance and security improvements, including in the native libraries they bundle.) There's no big rush, but an upgrade makes more sense further in the future, especially if 2.6 breaks on a newer OS or .NET version, or once 3.1's packages are out with reasonable OS minimums.
