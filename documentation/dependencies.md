# Dependencies

Third-party dependencies of each project and their versions, as pinned in the csproj files (plus a few binaries committed to the repo). This lets you know things that can get out of date and what to consider updating from time to time. When bumping a package, update this list too.

Note that dependencies are deliberately kept light for simplicity, maintainability and security.

## Runtime / SDK

| Dependency | Version | Used by |
|---|---|---|
| .NET | 10.0 (`net10.0`, `net10.0-windows`) | Everything |

Each csproj sets its own TargetFramework. When bumping the .NET version, bump it in every project so they stay consistent. The engine's Royale2D.csproj sets it once per platform (Windows, Linux, Mac).

## Engine (src/Engine)

| Package | Version | Used by | Notes |
|---|---|---|---|
| [SFML.Net](https://www.nuget.org/packages/SFML.Net) | 2.6.1 | Royale2D | Graphics, audio, windowing and input |
| [CSFML](https://www.nuget.org/packages/CSFML) | 2.6.1 | Royale2D | Transitive via SFML.Net; native SFML binaries for Windows, Linux and macOS (Intel and Apple Silicon). Also ships SFML's audio/font libraries (OpenAL, FLAC, ogg, vorbis, freetype) for Windows and macOS, but not Linux. Its macOS binaries are built for macOS 14+, which sets the game's Mac minimum (.NET 10's is 12), and its Linux binaries need glibc 2.34+ plus the system's libX11, libXrandr, libXcursor (new in 2.6), libudev and FreeType. Royale2D.csproj works around a typo'd vorbisenc path in its macOS audio library (SFML/SFML.Net#280) |
| [SpaceWizards.Lidgren.Network](https://www.nuget.org/packages/SpaceWizards.Lidgren.Network) | 0.2.7 | Netcode (and so Royale2D and MasterServer) | UDP networking. Maintained fork of Lidgren |

The engine doesn't use Windows Forms or WPF, since they can't be trimmed. The few Windows-only calls it needs (error popup, caps lock state) are direct Win32 calls in WindowsNative.cs.

### Bundled native binaries

Binaries committed to the repo rather than pulled from NuGet, mostly for build support. Each folder's THIRD_PARTY_LICENSES.txt has the exact sources and licenses (and for glslang, update steps), so update it alongside this list.

| Binary | Version | Folder | Notes |
|---|---|---|---|
| OpenAL Soft | 1.23.1 | [src/Engine/build/linux_libs](../src/Engine/build/linux_libs/THIRD_PARTY_LICENSES.txt) | Linux game build only, since CSFML doesn't ship SFML's audio libraries for Linux. Requires glibc 2.34+ |
| FLAC | 1.3.3 | [src/Engine/build/linux_libs](../src/Engine/build/linux_libs/THIRD_PARTY_LICENSES.txt) | Same as above |
| libogg | 1.3.4 | [src/Engine/build/linux_libs](../src/Engine/build/linux_libs/THIRD_PARTY_LICENSES.txt) | Same as above |
| libvorbis, libvorbisenc, libvorbisfile | 1.3.6 | [src/Engine/build/linux_libs](../src/Engine/build/linux_libs/THIRD_PARTY_LICENSES.txt) | Same as above |
| glslang | 16.6.0 | [src/Engine/build/glslang](../src/Engine/build/glslang/THIRD_PARTY_LICENSES.txt) | Used by validate_shaders.ps1 to validate shaders against the GLSL spec, catching errors that strict GPU drivers would reject. Dev only, not shipped |

## Shared (src/Shared)

| Package | Version | Notes |
|---|---|---|
| [protobuf-net](https://www.nuget.org/packages/protobuf-net) | 3.0.101 | Binary serialization. Pulls in protobuf-net.Core 3.0.101. Used by everything that references Shared |

## Editors (src/Editor)

| Package | Version | Used by | Notes |
|---|---|---|---|
| WPF | Part of .NET 10 Windows Desktop | MapEditor, SpriteEditor | UI framework |
| [SkiaSharp](https://www.nuget.org/packages/SkiaSharp) | 2.88.9 | MapEditor, SpriteEditor | Fast image rendering |
| [SkiaSharp.Views.WPF](https://www.nuget.org/packages/SkiaSharp.Views.WPF) | 2.88.9 | MapEditor, SpriteEditor | WPF controls for SkiaSharp |

## Dev tools (src/PerfTools, src/AudioFileAdjuster, src/SkinConversion/SkinExporter)

| Package | Version | Used by |
|---|---|---|
| [Microsoft.Diagnostics.Tracing.TraceEvent](https://www.nuget.org/packages/Microsoft.Diagnostics.Tracing.TraceEvent) | 3.2.6 | DiagsessionCommon (and so the Alloc/Cpu diagsession analyzers) |
| [OggVorbisEncoder](https://www.nuget.org/packages/OggVorbisEncoder) | 1.2.2 | AudioFileAdjuster and SkinExporter (Vorbis encoding for the music and skin exports) |
| [SFML.Net](https://www.nuget.org/packages/SFML.Net) | 2.6.1 | AudioFileAdjuster, SkinExporter |

## Release tools

Installed on the PC that makes releases, not pinned to a version. See Setup in the [release process](../release_process/readme.md) for how to install them.

| Tool | Used by |
|---|---|
| [Node.js](https://nodejs.org) | release.ps1, for checking the tips of game releases |
| [GitHub CLI](https://cli.github.com) (`gh`) | publish.ps1, for making GitHub releases |

## Tests

Used by the engine's Tests project and the MapEditorTests and SpriteEditorTests projects.

| Package | Version |
|---|---|
| [MSTest.TestFramework](https://www.nuget.org/packages/MSTest.TestFramework) | 4.5.3 |
| [MSTest.TestAdapter](https://www.nuget.org/packages/MSTest.TestAdapter) | 4.5.3 |
| [Microsoft.NET.Test.Sdk](https://www.nuget.org/packages/Microsoft.NET.Test.Sdk) | 18.12.0 |
| [coverlet.collector](https://www.nuget.org/packages/coverlet.collector) | 10.1.1 |

## Trimming

The game and master server release builds are trimmed (see Trimming in the [engine readme](../src/Engine/readme.md)), so trim support must be considered whenever adding or updating a dependency of Royale2D, MasterServer, Netcode or Shared, or bumping .NET. The editors and tools aren't trimmed.

- Trimming uses partial mode, which trims the .NET framework and any package marked trimmable (`IsTrimmable`), and keeps everything else whole. A package that isn't marked trimmable is safe to use reflection inside. One that is marked trimmable, or a framework library, can break if reflection or serialization reaches into it, i.e. JSON or protobuf-net serializing one of its types.
- Avoid packages that need runtime code generation or heavy reflection when a simpler option exists. Prefer ones that support trimming or AOT, which also keeps those options open later.
- After the change, run a release build. It fails on any new trim warning. Check each one, then add it to `src/Engine/build/trim_warnings_baseline.txt`. A .NET or package update can also rename or add warnings for code that didn't change.
- Test what uses the dependency in the release build itself. Debug builds and the IDE never trim, so a trimming break only shows up there.
