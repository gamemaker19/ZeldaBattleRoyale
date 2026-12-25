## Overview

The editors for ZBR are C# WPF game development tools with two components:
* **Map Editor**: For building the 2D, top-down tile-based maps
* **Sprite Editor**: For building the 2D sprite animations

This readme covers developing the editors. User-facing guides (using the editors, workspaces and exporting, mapmaking) are a static HTML site in the website's [docs/editor](../../docs/editor/index.html) folder, served as a subsite of the GitHub Pages site and also bundled with release builds. It's opened straight from disk, so keep it to plain HTML/CSS/JS with relative links: no fetch, CDNs or web fonts.

## Local Dev - Getting Started

For initial setup and build, there should be no special, non-standard dependencies/steps required. Install Visual Studio 2026 with the ".NET desktop development" workload (see Getting started in the [top level readme](../../readme.md)).

Currently the project uses .NET 10, but I will try to keep this project up-to-date with the newest .NET LTS versions as they release.

After cloning locally, open Editor.sln to get started. Its main projects are:
- **SpriteEditor**: Sprite editor WPF project.
- **MapEditor**: Map editor WPF project.
- **Editor**: Shared project with code that both editors use. Has code specific to WPF, SkiaSharp, etc.
- **MapEditorTests** and **SpriteEditorTests**: Unit tests (see Tests below).

It also pulls in the projects shared with the engine: Shared, Pathfinding and SkinConversion.

Set the editor you want to run as startup. Then simply F5 or Ctrl+F5 to run it locally. The Output type of the WPF editor projects (right click Editor project > properties) when running locally is set to Console Application. This gives a console window along with the main UI window, useful for local debug logging with Console.WriteLine().

When running for the first time, you'll be prompted for First Time Setup to load a workspace. You can choose the `<repo_root>\asset_workspaces\map_workspaces\lightworld_workspace` for map editor to load the game's "lightworld" map. For sprite editor you can choose the `<repo_root>\asset_workspaces\sprite_workspace` folder to load the game's sprites.

External nuget dependencies are minimal. SkiaSharp is the main dependency, which is a rendering library for quick and efficient drawing of large tilesets and images.

## Basic Folder/Code Structure

Some common folder names in the projects include:

* **Controls**: Contains WPF/XAML components, such as "dialogs" (modal window popup prompts shown to the user) and other UI components like a number input ("NumericInputControl") with increment/decrement arrows.
* **Models**: Classes that are deserialized to JSON workspace asset files go here. This folder makes it easy for the game engine to see what contracts are exposed in the data model saved to disk and what it would care about parsing.
* **State**: Contains classes in your State.cs class/object hierarchy, including StateComponents and more.
* **Canvas**: Contains canvas classes. Canvases are those graphical windows in the editors where you do most of your work visually manipulating sprites/map sections, distinct from the general XAML UI.
* **Scripts**: Contains "scripts", which are runnable strongly-typed commands (C# functions) you can run in the script text box UI that let you automate some action. These are usually some scrappy one-off tasks suited to a very specific purpose. Script could end up being "promoted" to "first-class" editor functionality if they are deemed useful enough in general, in which case ideally the script code would be moved out of this folder.
* **General**: General classes that don't fit in one of the categories above.
* **resources**: Contains internal images, etc that the editor uses in its UI.

## Tests

MapEditorTests and SpriteEditorTests have a small set of unit tests. The editors follow the engine's testing philosophy (see Tests in the [engine readme](../Engine/readme.md#tests)): no tests just for the sake of having them, and no tests for WPF UI, canvases or dialogs, which change often and would make for high-maintenance, low-value tests.

The difference is what's worth protecting. The worst editor bugs don't show up as a broken feature, but as destroyed or silently corrupted user work. So the priority for tests is code that guards user data, which is usually rule-based and light on dependencies. Covered so far:
- **Export folder safety** (ExportFolderSafetyTests): ExportFolder and ExportFolderGuard refusing to clear the wrong folder, export folder names and rejecting relative paths (see [Export Folders and Safety](documentation/workspaces_and_export.md))
- **Tile id renumbering** (TileIdRenumberTests): Tileset.ShiftTileIds keeps every tile under its new id
- **Workspace round trips** (WorkspaceRoundTripTests): every JSON file in the repo's workspaces deserializes and serializes back unchanged, so a renamed or removed model field shows up as a failure naming that field. It covers the models and serializer, not the editor's own load/save path

Worth adding when that code next changes: remapping tile ids in section grids, tile clumps, tile animations and tile above ids, and loading older workspace formats once a migration exists.

ExportFolderSafetyTests and WorkspaceRoundTripTests are tagged `Integration`, since they deliberately use the real filesystem (a new folder under the system temp folder) and the repo's workspaces. Run only the pure unit tests with `dotnet test --filter "TestCategory!=Integration"`.

## Creating Release Builds

Run `build.ps1` in the Editor folder (it works from any working directory). It builds both editors together, since they ship as one release with one version: `EditorVersion` in `src/Shared/Versions.cs`. For a GitHub release, run `release_process/release.ps1 -editors <version>` at the repo root instead, which also sets the version, updates the website and zips the build (see [Release process](../../release_process/readme.md)). By default `build.ps1` builds x64 to your desktop, in this layout:

```
ZBR Editors v1.0
  Map Editor
    Official Map Workspaces     (a copy of the repo's map workspaces, each in its own folder)
  Sprite Editor
    Official Sprite Workspace   (a copy of the repo's sprite workspace)
  Help Guide
    helpfiles           (a copy of docs/editor, the offline help website)
    help.html           (opens helpfiles/index.html)
```

Release builds of the editors default "Open Existing Workspace" to these (light world for the Map Editor), so keep their names and locations in sync with the `GetOfficialWorkspacePath` calls in each editor's StartupFactory.cs. They leave out the music and skin workspaces, which the editors can't open, and only hold git tracked files, since untracked ones like workspace_preferences.json hold your own absolute paths.

You can change the output folder (must be a full path) and platform like so:

`.\build.ps1 -OutputPath "C:\path\to\desired\output" -Platform "x86"`

The script refuses to run if the versioned output folder already exists, so remove it first to rebuild the same version.

Only Windows is currently supported and only recent versions (10 and above) with the .NET 10 Desktop Runtime installed are supported. (If it's missing, Windows prompts to download it the first time an editor is opened.)

## Further Reading

More detailed documentation targeted to specific topics can be found in separate readme files:

- [Export Folders and Safety](documentation/workspaces_and_export.md): The rules exports follow before deleting or writing folders (owned folders, sentinels, folder name checks).
- [State Management](documentation/state_management.md): Goes into the abstraction system I designed and built for supporting changes in WPF application state, such as data binding/re-rendering abstractions and undo/redo.
- [MVVM](documentation/mvvm.md): Goes into this codebase's implementation/take on WPF's MVVM (Model-View-ViewModel) pattern
- [Naming Conventions And Patterns](documentation/conventions_and_patterns.md)
