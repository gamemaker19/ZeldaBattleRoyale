## Overview

To run the engine code locally, open "Royale2D.sln" in VS, set Royale2D as startup if not already, and F5 or Ctrl+F5.

For first time local setup, you'll need to have exported the sprite workspace in the editor into the `assets` folder, as well as at least one map in a `maps` folder under the `assets` folder, the music workspace into `assets/music` (`dotnet run --project src/AudioFileAdjuster -- --export-music` from the repo root, or the Export music button in AudioFileAdjuster), and the skin workspace into `assets/skins` (`dotnet run --project src/SkinConversion/SkinExporter`, after the sprites). `setup_assets.ps1` at the repo root exports all of these headlessly in one go. Alternatively you can copy a release build's `maps`, `sprites`, `spritesheets`, `music` and `skins` folders into the `assets` folder to quickly test with that. These folders are meant to be auto-generated and thus not versioned/tracked by Git.

## Project Structure

- `Royale2D` project/folder is the actual game.
- `MasterServer` project/folder is a simple command line tool that lists internet matches and connects players to their hosts. See [Netcode Overview](documentation/netcode/overview.md).
- `Netcode` project/folder has all netcode-related code that's shared across both the master server and the game. This is a separate shared library project since both MasterServer and Royale2D need it. Otherwise we'd run into weird dependencies where one exe depends on another.
- `Tests` has unit tests.

## Folder Structure

The Royale2D folder structure is pretty simple and pragmatic:
- This top-level folder has the solution, C# projects and docs. The `build` folder has the build scripts and everything only the build uses (bundled files, Linux libs, Mac bundle files and icon). Lowercase folder names are for non C# content.
- In Royale2D folder: all C# classes/code files except top-level "entry points" should be put in a folder describing a coherent feature set, module or category that code belongs to
- If there isn't a folder where a code file makes sense to live (or if it'd only have a few classes in it tops), put it in the "General" folder until clear complex categories emerge.
- Namespacing to be avoided. At least while the project is under heavy development, I want classes to be fluid and easily moved to different folders as needs arise to adapt to changing dev designs and requirements.

## Patterns

Some patterns used in this project:
- **Entity-Component** (similar to Unity). This makes things quite flexible with generic re-usable components attachable to base "Actor" (GameObject-equivalent) objects.
- **Game loop** and with **separate render method**/call stack. Helps with perf (can move this to separate thread eventually and vary the refresh rate independently of game logic) and netcode (rendering logic doesn't need to be deterministic or run when advancing replays or inputs)
- **Deterministic lockstep netcode** is used. The concept of deterministic code, data types, etc. is referred to internally as **Netcode Safety**. We avoid non-determinism like float types, trig math, time-based RNG seeds, etc in game logic. For example, instead of floats we create an "FD" (Fast Decimal) struct that uses deterministic int math under the hood.

## Build

### Quick build guide (TL;DR)

0. **Bump versions** in `src/Shared/Versions.cs` (a GitHub release does this itself, see step 3). A change that can affect netcode or replays needs a BREAK bump of the engine version, see [Versioning](../../documentation/versioning.md).
1. **Get the assets ready.** `assets` has the exported sprites and maps (see Overview). Neither is checked in, and build.ps1 refuses to build the game with assets if the exported sprites, spritesheets or maps are missing. The exported music and skins (`assets/music`, `assets/skins`) aren't checked in either, but build.ps1 exports them itself (see Music and Skins below). `setup_assets.ps1` at the repo root exports everything.
2. **Run `build/build.ps1 -target game`.** It builds a Windows (x64) release of the game and a zip of it to your desktop. Add `-os linux-x64`, `-os osx-arm64` (Apple Silicon Macs) or `-os osx-x64` (Intel Macs) for the other OSes. Mac and Linux game builds only output a zip, while Windows game builds and master server builds also keep their folder. Pass `-zip false` to build.ps1 to only build the folder, or `-folder false` to only keep the zip (`-folder true` keeps a Mac or Linux folder). For quick local builds, ask an agent (the release-builds skill covers dev builds), i.e. "build me a dev build of windows, no help, zip only". To tell dev builds apart, create an unversioned `build/dev_build_version.txt` holding a number (i.e. `0`): every zipping build on any OS then bumps it and adds `_devN` to its zip names. Without the file, zips are named as usual. Apple Silicon Macs won't run an unsigned app, and Windows can't sign it, so the Apple Silicon build outputs a "Mac unsigned" zip with a signing script inside (see Mac below).
3. **For a GitHub release**, use `release_process/release.ps1` at the repo root instead, which exports the maps and sprites, builds every OS and updates the version and website. See [Release process](../../release_process/readme.md).

### Details

The build scripts are in the `build` folder and can be run from any working directory. build.ps1 takes `-target game|master|all` (`game` is the engine, `master` is the master server and `all` is both) and `-os win-x64|win-x86|linux-x64|osx-x64|osx-arm64`, `win-x64` by default. `-baseOutputPath` builds somewhere other than the desktop. Every OS can be cross-compiled from Windows. The csproj picks its target framework and libraries from the `WINDOWS`, `LINUX` or `MAC` define, which build.ps1 passes in.

**Skins.** `assets/skins` is an unversioned export of `asset_workspaces/skin_workspace`, leaving out rejected skins, with each skin's sounds and its conversion (`generated.bin`) made ahead of time so players don't convert hundreds of skins on first launch (see `src/SkinConversion/readme.md`). A game build with assets first runs the skin export, which only copies changed skins and only redoes stale conversions, and fails if a skin can't be converted.

**Shaders.** A game build first runs `validate_shaders.ps1`, which checks every shader in `assets/shaders` against the GLSL 1.10 spec with Khronos' reference compiler (bundled in `build/glslang`), and fails the build if one doesn't pass. Drivers differ in strictness, so this catches most compile errors players would hit on hardware we don't test on. Run it on its own after editing a shader.

**Music.** `assets/music` is an unversioned export of `asset_workspaces/music_workspace`, with each track trimmed past its loop end, music volumes above 100% baked into the samples and re-encoded smaller (see `src/AudioFileAdjuster/readme.md`). A game build with assets first runs the export, which only encodes tracks that changed, and fails if a track does (i.e. a volume would clip).

**Trimming.** Self-contained builds are trimmed in partial mode: unused parts of the bundled .NET runtime are removed, while the game's own assemblies and packages are kept whole, so reflection over game types (protobuf-net, JSON models) still works. Trimming only happens in release builds, so a problem with it never shows up in debug. The build fails on any trim warning not listed in `build/trim_warnings_baseline.txt`, and hides the listed ones from its output, printing just their count. A new one means code the linker can't follow, like reflection or serialization. It only breaks if it reaches framework types, so check it, then add its line to the baseline.

Why it's worth it, measured on the win-x86 build without assets (Nov 2026, .NET 10): the engine goes from 72.6 MB to 23.0 MB (31.1 MB to 9.5 MB zipped) and the relay server from 66.8 MB to 16.9 MB (28.8 MB to 7.0 MB zipped). That's about 22 MB off every game download (when zipped), over a third of it at the time.

**Help files.** Windows and Linux game builds include an offline copy of the website: `docs` minus `docs/editor` goes in a `helpfiles` folder, opened by a `help.html` at the top of the download. Mac builds put both in a `Zelda Battle Royale Help Guide` folder next to the app. Pass `-includeHelp false` to build.ps1 to leave it out. Opened from disk, the site swaps download buttons and online-only parts for links to the online site (see documentation/website_pages.md).

**Embedded data.** The netcode safe trig lookup tables are compiled in via `NetcodeSafety/LookupTables.cs`, a generated file.

**Linux.** Linux and Mac zips store Unix permissions with the executable marked executable, so it runs straight after unzipping without a chmod. The Linux build bundles the native audio libraries in the build/linux_libs folder (OpenAL, FLAC, Vorbis, Ogg) so players don't have to install them, and requires glibc 2.34 or newer. See build/linux_libs/THIRD_PARTY_LICENSES.txt for sources and licenses.

**Mac.** The Mac builds (engine only) are cross-compiled from Windows, one for Apple Silicon (osx-arm64) and one for Intel (osx-x64), and require macOS 14+, which is what CSFML 2.6's Mac libraries are built for. Each produces a zip of the game's .app: the executable and SFML's native libraries go in Contents/MacOS, and assets and the icon go in Contents/Resources, which the game uses as its working directory. SFML's libraries come from the CSFML NuGet package and find each other through `@loader_path`. The csproj keeps the package's .framework folders intact instead of letting the SDK flatten them (only their Versions/A, since a zip made on Windows can't hold the framework links), and adds a copy of vorbisenc under the typo'd name CSFML 2.6's audio library links. Settings, logs, replays and master_servers.txt go in the game's folder in ~/Documents if Documents access is allowed when macOS asks on first launch, the game folder otherwise. The app icon is asset_workspaces/icon_workspace/icon.icns, generated from assets/images/icon.png by asset_workspaces/icon_workspace/create_game_icon.ps1, which also makes the Windows exe icon (asset_workspaces/icon_workspace/icon.ico).

Neither build is code signed by Windows, since the SDK's signature wouldn't cover the whole app and macOS would call it damaged. The Intel build ships unsigned, so players get the usual unidentified developer prompt (System Settings > Privacy & Security > Open Anyway). Apple Silicon Macs won't run unsigned native code at all, so the Apple Silicon zip has to be ad-hoc signed on a Mac before uploading: extract the "Mac unsigned" zip and double-click `sign_mac_app.command` in the extracted folder. It restores the framework links, signs and verifies the app in place, and writes the zip to upload (the same name without "unsigned") to the folder above. If the zip was downloaded (i.e. through a browser or a cloud drive), macOS may block the script as being from an unidentified developer, in which case right-click it > Open, or run `bash ` followed by the script dragged into Terminal. Players then get the same unidentified developer prompt as the Intel build.

## Tests

There's a Tests folder/project with unit tests for the Royale2D engine.

This project deliberately avoids writing lots of unit tests just for the sake of having them, because it would waste time and tokens on each prompt, and they aren't that useful in developing real-time, highly stateful action games that constantly change anyway under development. If we were to unit test every change, most tests would end up as simply "change-detector tests" that don't catch anything and have to be kept constantly up-to-date, and force mocks/indirection everywhere. The e2e tests in debug folder generally catch much more important things that have proven to regress often, like high level bot behavior (you'd be surprised at what even a small subtle change can do to completely break the bot experience, a la butterfly effect).

That being said, some things are worth unit testing - anything highly algorithmic and light on dependencies, like math library functions, could use tests. Netcode safety functions are a good use case too as they can cause desyncs if not carefully tested. Complex gameplay corner cases could be abstracted to logical functions with few dependencies, such as NPC-to-monster transformations in the storm, bot inventory selection prioritization, and ledge jumping rules. Then those isolated functions themselves can be tested (as opposed to the whole gameplay class which is dependency-heavy), to help codify the rules in one place that can be validated unambiguously. Anything that proves to regress frequently should be considered to be refactored to be unit test-able and have some test cases added, if possible and feasible.