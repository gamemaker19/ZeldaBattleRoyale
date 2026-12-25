## Overview

Decodes the encoded export files (`<file>.bin`, see `src/Shared/ExportedFile.cs` and `src/Editor/documentation/workspaces_and_export.md`) so a human or an AI agent can read them. Internal dev tooling, not shipped with the game or the editors.

## Usage

Takes full paths only. From the repo root:
```
dotnet run --project src/ExportDecoder -- <file>.json.bin                    (prints the JSON)
dotnet run --project src/ExportDecoder -- <export folder> <new folder>      (decodes everything, images too, into a new folder)
```
The new folder must not exist yet. Plain files and other `.bin` files (i.e. a skin's `generated.bin`) are copied as is.
