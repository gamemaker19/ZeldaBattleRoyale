## Overview

*The Legend of Zelda: Battle Royale* (abbreviated ZBR in much of the docs) is a fan game (**not** a rom hack) that is based off the SNES game *The Legend of Zelda: A Link to the Past*, re-imagined as an online multiplayer battle royale game (particularly *Fortnite Battle Royale*, of which it shares many mechanics and design philosophy.) It is not affiliated with Nintendo in any way.

The technical foundation is what I internally call "**Royale2D**", a 2D sprite-based battle royale engine I made with a custom-built sprite and map editor. Mostly, C# is used. The game engine uses SFML.NET (C# bindings for SFML). The editors use WPF, with SkiaSharp library for faster image rendering. Multiplayer netcode uses the SpaceWizards fork of Lidgren, a low-level C# UDP library. (The fork is used as the original Lidgren repo is no longer maintained.)

As mentioned, this project has two main components: the editors, and the game engine.
- For editor docs and readme, see the readme [here](src/Editor/readme.md)
- For the C# engine docs and readme, see the readme [here](src/Engine/readme.md)

For general conventions that apply to all projects, see the doc [here](documentation/general_conventions.md)

For every version number (engine, master server, editors, skin conversion, export format) and when to bump it, see [Versioning](documentation/versioning.md)

For releasing a new version on GitHub, see [Release process](release_process/readme.md)

For every third-party dependency (NuGet packages, .NET versions) and its version, see [Dependencies](documentation/dependencies.md)

For forking the repo into your own game or edition (every name, id, version and shared folder to change), see [Forking](documentation/forking.md)

## Repo Policies

The game is "complete on launch" and changes, if any, will be rare and targeted.

If you find a bug or issue and want to report it to me, you can open a GitHub ticket if you want. (I'm not accepting pull requests, but bug reports are welcome.) I may then decide if it's a problem worth fixing, and if it will be fixed or not. Even if I don't fix it or get to it, it could at least serve as documentation on a limitation or opportunity for improvement.

When reporting an issue, the more information you can provide, the better. Logs, replays, screenshots, whatever. If I don't have enough information, I can't fix it and will have to close as no repro.

Please keep reports civil, and don't spam or re-open things.

You're also free to fork/clone the repo and take it in your own direction (codebase is MIT, see license section at the bottom).

See policies in FAQ of the help site for more details: https://gamemaker19.github.io/ZeldaBattleRoyale/faq.html

## Royale2D and Zelda Battle Royale

For naming/branding purposes, Royale2D is the engine and Zelda Battle Royale is the game made with it. A fork could use Royale2D to make a different game that isn't Zelda specific. For now the split is mostly in names: a lot of the engine code (items, characters, maps) is still Zelda specific.

Names follow that split:
- **Royale2D** for the engine and anything a fork making a different game would keep: namespaces, projects and solutions, dev tooling, the harness env vars (`ROYALE2D_*`) and other internal names.
- **Zelda Battle Royale** (or ZBR for short, or *The Legend of Zelda: Battle Royale* in full) for this particular game: anything players or hosts see, and anything that keeps it apart from other games and forks. Most of it comes from `GameName`, `ShortGameName` and `ExeName` in `src/Shared/Versions.cs` (window title, dialogs, exe and app names, the save folder in Documents, `AppId`), so prefer reading those over writing the name out.

## Repo Structure

The "asset_workspaces" folder stores asset workspaces: folders of raw, pre-processed assets, along with any data or scripts used to process them. Each kind has its own tool that turns it into what the game or its builds use:
- "map_workspaces" (one "X_workspace" folder per map) and "sprite_workspace" are the project files of the map and sprite editors, which load, save and export them. See editor docs for more on these.
- "music_workspace" is the source music, edited and exported by AudioFileAdjuster.
- "skin_workspace" is the game's own skins, exported by SkinExporter.
- "icon_workspace" is the art and scripts for the app icons and the map editor's cursors. It isn't exported to the assets folder: the game's builds use its icons directly, and the editors keep copies of theirs in their "resources" folders.

The "assets" folder stores the assets the game loads, many of them exported from asset workspaces. The contents of the "sprites", "spritesheets", "maps", "music" and "skins" folders in here are auto-generated (each folder an export rewrites holds a `.editor_export` sentinel file, which must not be deleted); they come from exported workspaces and so are not versioned/tracked in Git, and should not be modified manually, whether you're a human or AI agent. (Always modify the workspace files instead, usually via the workspace's tool, but AI agents may feel free to modify workspace files directly if prompted.) This folder also stores other raw assets directly that are simple enough to not warrant a separate workspace (sounds, non-sprite images, etc) and these are versioned/tracked in Git. Music is exported by AudioFileAdjuster's Export music button or `dotnet run --project src/AudioFileAdjuster -- --export-music` (see src/AudioFileAdjuster/readme.md). Skins are exported by `dotnet run --project src/SkinConversion/SkinExporter` (see src/SkinConversion/readme.md). `setup_assets.ps1` at the repo root exports the map, sprite, music and skin workspaces headlessly in one go.

The "src" contains the source code for the various components.
- Editor folder contains the sln and csprojs for the WPF sprite and map editors.
- Engine folder contains the sln and csproj for the SFML.NET-based game engine. ("Engine" and "Game" are often interchangeable terms in this project.)
- Shared is code used by the editors, the engine and the dev tools. Given its high dependency surface, generally should only have highly shared, generic C#/.NET helpers.
- Pathfinding is pathfinding code used only by the map editor and the engine. The editor uses it for pre-baking paths, allowing users to visualize paths between tiles, and more.
- SkinConversion is the skin conversion code used by the engine, the sprite editor and SkinExporter (the headless skin export, in its SkinExporter folder). The engine converts ALTTPR (A Link to the Past Randomizer) skins into its own spritesheet format when it loads them, and SkinExporter converts the game's own skins ahead of time.
- AudioFileAdjuster, ExportDecoder and PerfTools are internal dev tooling for working on Royale2D itself (not shipped with the game/editors). AudioFileAdjuster sets audio volumes and loop points and exports the music workspace, ExportDecoder decodes encoded exports, and PerfTools holds the diagsession analyzers for profiling.

Documentation is generally supplied in three places at any particular subfolder in the project:
- readme.md: A starting point for both humans and agents, giving an overview of the module
- AGENTS.md: meant to be read by agents when working in that subfolder, which it should if it crawls that subfolder. Put critical rules/invariants it must follow here.
- documentation folder: contains more detailed, specific documentation about the module.

NOTE: the top level docs folder is used to host a GitHub Pages static website which represents a user-facing website for the game (with downloads, manuals, etc). We have to use the hard-coded folder name "docs" because of GitHub limitations.

## Getting started

The projects target .NET 10 and are developed on Windows. To set up:

1. **Install Visual Studio 2026.** The free Community edition is enough: download it from https://visualstudio.microsoft.com/downloads/. Visual Studio 2022 won't work, since it can't build .NET 10 projects.
2. **Pick the ".NET desktop development" workload** when the installer asks which workloads to install. It includes everything the repo needs: the C# compiler, the .NET 10 SDK, WPF (editors) and Windows Forms (engine). No other workloads or individual components are needed. If Visual Studio is already installed, add the workload with Tools > Get Tools and Features.
3. **Clone the repo** and open a solution:
   - `src/Engine/Royale2D.sln`: the game, master server and engine tests
   - `src/Editor/Editor.sln`: the sprite and map editors
   - `src/AudioFileAdjuster/AudioFileAdjuster.sln`: audio volume, loop point and music export tool
   - `src/ExportDecoder/ExportDecoder.sln`: decodes encoded exports
   - `src/PerfTools/PerfTools.sln`: the diagsession analyzers
   - `src/SkinConversion/SkinExporter/SkinExporter.sln`: the skin export
4. **Restore and run.** NuGet packages restore automatically on the first build (see [Dependencies](documentation/dependencies.md) for the list). Set the project you want as the startup project and press F5.

### VS Code

Instead of Visual Studio, you can use VS Code. These steps replace the ones above, so Visual Studio doesn't need to be installed:

1. **Install the .NET 10 SDK** from https://dotnet.microsoft.com/download/dotnet/10.0.
2. **Open `ZBR.code-workspace`** at the repo root (File > Open Workspace from File) and install the C# extension (`ms-dotnettools.csharp`) when prompted.
3. **Build and run.** `Ctrl+Shift+B` builds the engine, both editors and the dev tools. To run one, pick it in the Run and Debug panel's dropdown (`Ctrl+Shift+D`), then press `F5` to debug or `Ctrl+F5` to run without the debugger. Each builds its project first. The Diagsession Analyzers, Export Decoder and Export Music ask for their command line arguments (see the [perf tools](src/PerfTools/readme.md), [export decoder](src/ExportDecoder/readme.md) and [audio file adjuster](src/AudioFileAdjuster/readme.md) readmes). The individual build tasks are under Terminal > Run Task.

Console output goes to the Debug Console. For per-app hotkeys, add `debug.startFromConfig` or `workbench.action.tasks.runTask` bindings to your user keybindings.json, since a workspace file can't hold keybindings. Visual Studio is still needed for its profiler (capturing the `.diagsession` files the analyzers read). This still needs Windows: the engine defaults to its Windows build, and Mac and Linux builds are cross-compiled from Windows with the build scripts (see the [engine readme](src/Engine/readme.md)).

Each project has its own setup steps beyond this (i.e. the engine needs exported assets, including music, before it can run), so see each project-level readme for details.

## Use of AI agents

This project made significant use of AI agents (particularly Claude Code) in its development, especially later on after the initial architecture/code-base upbringing which was mostly hand-coded (around late 2023/early 2024, before AI really began to take off in this space).

As such, a lot of the workflows were designed to be agent friendly, as the exes can be run with many command line arguments by an agent and have its console output analyzed. Examples include:
- Asking AI agent to run the game, measure perf metrics like CPU or allocations, pick apart the results with the DiagsessionAnalyzer tools in the repo, then fix them, all in one agentic loop
- Asking AI agent to run the game, tracking end-to-end tests in the Debug folder, validating regression, mostly focused on bot logic, pathfinding, and to a lesser extent basic netcode, since those are the most common regressing issues by far
(I'm not including the basic "prompt to make a code change then manually build and validate" workflow, since that's obvious and works in any repo/codebase.)

I found that opening the repo (top level) in Visual Studio Code (not regular Visual Studio) and setting a Claude Code session in the terminal section works well, as you get the git diff tools in the sidebar to quickly review its changes, and both you and the agent have access to the whole repo as well in one session/IDE. For this reason, stuff like asset workspaces and asset exports aren't in a separate repo. Giving the agent access to all of these in one session without any additional config or prompts is very streamlined and lets you ask it to do stuff like edit sprite jsons or anything else you can dream of. You can also build, run and debug the engine and editors from VS Code with the repo's VS Code workspace file (see [VS Code](#vs-code)).

AI agents are not required to work in this repo. Nothing stops you from doing all of this manually by hand, and a best effort was made to encode tools and processes in scripts that can be run manually as well. However, overall the codebase was designed to be agent friendly. This means AGENTS.md files to tell them what to check for, plenty of clear documentation and guidelines constantly kept up-to-date, and Claude "skills" whenever a more complex, recurring task would be useful to automate.

## License

The source code license is MIT (see [LICENSE](LICENSE)). Do whatever you want with it! It covers the code only, not the assets.
The Zelda IP and most Zelda assets used are owned by Nintendo, so like with this project, public redistribution is done at your own risk. (i.e. be ready for a DMCA, and especially don't try to sell a fork/mod with Zelda assets or IP in it.)