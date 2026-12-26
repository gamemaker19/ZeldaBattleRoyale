# Skin Conversion

Skins are alternate looks for the playable character. ZBR uses skins made for ALTTPR (A Link to the Past Randomizer), so any of the hundreds of community skins made for the randomizer work as is, and a skin made as a `.zspr` works in both.

The game converts skins itself when it loads them, using this shared project (compiled into the game, the sprite editor and the skin export), so a skin is just a folder of source files. The player-facing guide to installing and making skins is the Custom Skins section of the website's Modding & Tools page (`docs/modding_and_tools.html`).

## Skin Folders

Each skin is a folder named after the skin, in the game's `assets/skins` (the game's own skins) or `custom_assets/skins` (players' skins). The folder name identifies the skin in options, netcode and replays, so it must be the same on every client.

- `skin.zspr` or `skin.png`: the skin, in one of the two ALTTPR formats below. If both exist, `skin.zspr` is used.
- `skin.json` (optional): `name` (display name, defaults to the `.zspr`'s own name, then the folder name), `shortName` (at most 10 characters, names bots wearing the skin, defaults to the display name cut to fit), `author` (for credits) and `tags` (groups skins when the skins menu is sorted by tag). Other fields are ignored, so downloaded skins keep their full randomizer metadata.
- `voices/` (optional): the character's voices, used instead of the default ones. The file name is the voice name, i.e. `hurt.wav`, with a numeric suffix for variants picked at random (`hurt.2.wav`). `.wav` and `.ogg` are supported. The game levels each to the same loudness on load (`VoiceSet.SkinVoiceLoudness`, measured like AudioFileAdjuster's normalization mode), so voices need no volume polish, and a volume in the name (`hurt.v80.wav`) is relative to that. An optional `voices.txt` shares voices: `skin: Mario (Classic)` borrows the voices this skin doesn't have from another skin, and `rage: pull, bombos, ether, quake` plays this skin's `rage` files for each of those voices. A voice's own file wins over a shared sound, which wins over a borrowed voice (see `SkinVoicesFile`).

Players never run an install or export step: a skin folder is loaded as is, converted on load (see [The Skin Cache](#the-skin-cache)).

## The Skin Workspace

The game's own skins come from `asset_workspaces/skin_workspace`, which is versioned (the skins are publicly available anyway):

- `skins/<skin folder name>/`: each skin's `skin.zspr` (or `skin.png`) and `skin.json`, downloaded from the randomizer or added by hand. `skins/sprites.php` is the skin list from the last download.
- `skin_voices/<skin folder name>/`: the game's own voices for a skin, kept apart from the downloaded files. Debug builds of the game read these straight from the workspace, so voice edits only need a relaunch, not an export.
- `rejected_skins.json`: skins left out of the export, see Rejecting skins below.
- `data/` and `references/`: the link frame data skins are converted with, and reference art. See [Data](#data) and [References](#references).

`assets/skins` is an unversioned export of the workspace, made by `src/SkinConversion/SkinExporter`, a small headless app (`dotnet run --project src/SkinConversion/SkinExporter`, also run by `setup_assets.ps1` at the repo root and by the release build). For every skin that isn't rejected, it copies the skin's files, writes its `skin.zspr` as a `skin.png` instead (so players can edit the game's skins in any paint program, and it's smaller), puts its `skin_voices` in its `voices/` folder (the same place players put theirs, with each WAV encoded as an OGG of the same name at Vorbis quality 0.8, see Voice encoding below) and converts it ahead of time, writing its `generated.bin`, so neither devs nor players wait on hundreds of conversions. Only skins whose files changed are copied and only stale conversions are redone, so an export with nothing changed is quick. Skins it no longer exports (removed, rejected or failed) are deleted from `assets/skins`, as is any subfolder of an exported skin other than `voices/`, i.e. one left over from an older export format. The conversion is keyed to the exported char sprites the same way the game keys it, so export the sprite workspace first. `assets/skins` holds a `.editor_export` sentinel of kind `skins`, and the export refuses a non-empty folder without one. Never edit `assets/skins` by hand: change the workspace and export.

**Voice encoding:** WAV voices are a few times the size of an OGG, so the export encodes each one with `VorbisEncoding` (shared with AudioFileAdjuster's music export, compiled into the exporter). Quality 0.8 (oggenc's `-q 8`) sounds the same as the WAV. Lower qualities would save a little, but the encoder library comes out far too quiet at 0.6 and 0.7 for 32 kHz and up, and each output is checked for that. A WAV that fails to encode, or whose OGG wouldn't be smaller, is copied as is, with a warning on failure. The encoder can't safely encode twice in one process, so the exporter starts itself again for each WAV with a hidden `--encode-voice` argument. A `.voice_export_manifest` in each exported `voices/` folder records each WAV's hash, so only new or changed WAVs are encoded. The release build leaves it out of the game's copy. Bump `voiceExportVersion` in `SkinExport.cs` when a change should encode every voice again. Debug builds play the workspace's WAVs, so listen to an export (i.e. a release build) to hear the encoded voices.

**Rejecting skins:** low quality or gameplay-intruding skins are kept out of the game. In a debug build of the game, press **Shift** on a skin in the Skins menu to toggle it as rejected (rejected skins get a red X). Rejections are saved, keyed by skin folder name, to `asset_workspaces/skin_workspace/rejected_skins.json`. The next skin export removes a rejected skin from `assets/skins`, but turning on the `showRejectedSkins` debug flag still loads it, straight from the workspace (caching its `generated.bin` there, which git ignores), so it can be viewed and un-rejected in the menu. Export again after un-rejecting one to put it back in the game.

## Formats and Transformations

A skin goes through up to three formats on its way into the game:

```
skin.zspr  --(read and render)-->  ALTTPR skin PNG  --(cut and pack)-->  ZBR skin spritesheet
                                   (or skin.png)
```

| Format | What it is | Where it lives |
|---|---|---|
| `.zspr` | The randomizer's skin file. Binary: a `ZSPR` header with display name and author, 896 SNES 8x8 tiles of 4 bit palette indexes, and 62 colors (green, blue and red mail and bunny palettes of 15 colors each, plus 2 glove colors). | A skin folder's `skin.zspr`. The game's own skins are only `.zspr` in the workspace |
| ALTTPR skin PNG | 128x448. The 896 tiles 16 per row, drawn in green mail colors with index 0 transparent. Every palette is in the bottom right 8x8 swatch: each pair of rows holds one palette as 16 slots, slot n being color n - 1. Slot 0 is black for green mail and bunny, and a glove color for blue and red mail. This is the layout skin artists draw in. | A skin folder's `skin.png` (including every skin in `assets/skins`), or made in memory from a `.zspr` |
| ZBR skin spritesheet | 1023x147. Every link sprite frame cut out and packed into exactly the same layout as the default skin's spritesheet (`char.png`), so the `char_*` sprite JSONs work with any skin. The skin's 8x8 palette swatch is stamped in the bottom right corner for the mail palette shader. | In memory, and cached in each skin folder's `generated.bin` |

What each step does:

1. **`.zspr` to ALTTPR skin PNG** (`ZSprite.cs`): decodes the tiles and palettes and draws them in the PNG layout. Colors go from 5 bits per channel to 8 (`value << 3`). Duplicate green mail colors are nudged in the unused low bits (see the mail palette note below).
2. **ALTTPR skin PNG to ZBR skin spritesheet** (`SkinConverter.cs`): uses `data/rom_animation_data.json` to assemble each frame of every link sprite from 8x8 and 16x16 tile pieces (skipping equipment like swords and shields, which come from the shared `char_drawbox.png`), trims each frame with `data/sprite_trim_data.json`, packs them, and stamps the palette swatch.

Conversion is deterministic: the output depends only on the skin's source file, the embedded data and this code. It uses only integer math, and skins are converted independently of each other, so it comes out the same on every OS and CPU and no matter how many skins convert in parallel. The game converts each skin on load and caches the result, see [The Skin Cache](#the-skin-cache).

### Mail palettes

The game recolors skins for blue and red mail with a shader. It looks up each pixel's color among the 15 green mail slots in the swatch and swaps in the same slot's blue or red color. A pixel that doesn't match a green slot is drawn unchanged. The power glove and titan's mitt work the same way: their colors (slot 0 of the blue and red mail rows) replace slot 13, the hand color, of whichever mail palette is worn. A skin PNG that leaves them black gets the vanilla glove colors.

A PNG stores colors, not palette slots. If two green slots have the same color, pixels of that color can't be told apart and all get the first slot's replacement. When reading a `.zspr`, duplicate green colors are nudged by an invisible amount so each slot is unique. A `skin.png` is used as is, so its artist has to keep the green colors unique themselves.

## The Default Skin (char.png)

The default Link look is `char.png` in the sprite workspace's spritesheets, which the sprite export copies to `assets/spritesheets` unpacked (`spritesheetsToNotPack` in the workspace config), since skins replace it as a whole. It's the base link skin, `data/base_link_skin.png` in the skin workspace, converted like any other skin. The sprite editor's `gcs` script regenerates it, so rerun `gcs` (then export) after changing how skins convert, to keep the default skin matching every other skin.

**The char sprites and the skin layout must match.** Every `char_*` sprite JSON's frame rects point into the skin layout. So it's safe to edit the default skin's pixels (in `base_link_skin.png`, then `gcs`) or the char sprites' offsets, durations, hitboxes and POIs, but not their frame rects, and frames can't be added or removed. See [Changing the Conversion](#changing-the-conversion) for what each kind of change involves. The original import that generated the char sprites (from `rom_animation_data.json` and `references/link.png`) was retired, since rerunning it would overwrite hand edits to the char sprites.

## The Skin Cache

Each converted skin is cached as `generated.bin` in its own skin folder, whether that's in `assets/skins` or `custom_assets/skins`: `SkinConverter.Version` as an int, then the rest of the cache key as a string, then the preview (its width and height as ints and its RGBA pixels, uncompressed), then the spritesheet (its width and height as ints and its RGBA pixels compressed with `DeflateStream`). The preview is the few parts of the spritesheet the menus draw skins with (the first frame of each sprite in `SkinCache.PreviewSpriteNames`) plus the palette swatch, side by side. The format, key and preview layout are in `SkinCache.cs`, shared by the game and the skin export. Startup only reads previews, so it never decompresses hundreds of spritesheets, and only the skins a match uses are fully loaded, as its world is created (`Assets.LoadMatchSkins`, which also unloads the rest). It's a `.bin` rather than an image so players mod the skin's own `skin.zspr` or `skin.png`, not the conversion. The full cache key is:

```
{SkinConverter.Version}, then {hash of the link frame data}_{preview rects}_{zspr or png}_{hash of the skin's source file}
```

On load the game rebuilds each skin's key and only uses `generated.bin` if it matches, otherwise (or if it's missing, corrupt or unreadable) it converts the skin again and rewrites `generated.bin`. So editing or replacing a skin reconverts just that skin, and a game update that changes the link frame data (`rom_animation_data.json`, `sprite_trim_data.json`) reconverts every skin, both with no extra work. A skin folder that can't be written to converts on every launch.

What the key can't see is a change to the conversion code itself. That's what `SkinConverter.Version` is for:

**House rule: bump `SkinConverter.Version` whenever conversion output changes for the same input.** That's any change to `SkinConverter.cs`, `ZSprite.cs` or `RgbaImage.cs` that moves, adds, removes or recolors any pixel of any skin's spritesheet. Bumping invalidates every cached skin, so players get the new output on their next launch.

- No bump is needed for a change that provably keeps the output identical (a refactor or speedup), or for a change to the link frame data, which the key already covers.
- Forgetting a bump is a silent bug: players keep their old cached spritesheets until each skin's file changes, while freshly converted skins (and a regenerated `char.png`) use the new output, so skins end up converted two different ways.
- When unsure, bump. It only costs every player one slower launch.
- To check a change keeps the output identical, copy the `generated.bin` files in `assets/skins` aside, delete them, run the skin export with the changed code and compare.

The game's own skins ship with their `generated.bin`, made by the skin export (see [The Skin Workspace](#the-skin-workspace)), which the release build runs, so players don't convert hundreds of skins on first launch. The export keys each conversion like the game does, so a stale one (after changing a skin, the link frame data, the conversion code or the preview sprites) is redone on the next export.

## Changing the Conversion

Players never run a conversion step. The game converts skins itself, and bumping `SkinConverter.Version` makes a game update that changes conversion reach every skin, both the ones shipped with the game and ones players added (see [The Skin Cache](#the-skin-cache)). So a change to how skins convert should never need players to redo anything. The contract with players is the skin folder format: `skin.zspr`, the 128x448 ALTTPR skin PNG layout, the `skin.json` fields and the folder name as the skin's identity. Every version of the game has to keep accepting skins in that format, and a change that would need players to fix their skins isn't allowed.

Every change to conversion ends the same way: bump `SkinConverter.Version` if the output changed (see above), run the skin export to regenerate the `generated.bin` files, rerun `gcs` and export so the default skin matches, and commit the regenerated `char.png`.

What a change involves depends on what's wrong:

| Problem | Fix | Breaks anything? |
|---|---|---|
| A frame is drawn in the wrong place (misaligned, jitters, off by a pixel) | Edit that frame's offset in the `char_*` sprite JSON, in the sprite editor. Offsets aren't part of the skin layout, so skins use the fix too. No data or code change, no `gcs`. | No |
| A frame shows the wrong pixels (wrong tile piece, flip or missing piece) but stays the same size | Fix the frame in `rom_animation_data.json`. The data hash reconverts every skin. | No, unless the frame shares its image with others (same `hash` in `sprite_trim_data.json`, because they were identical in the base Link). Then the fix changes all of them, and splitting them apart adds an image, which is the next row. |
| A frame changes size, frames are added or removed, or frames that share an image are split apart | Change both data files. Frames are packed one after another, so this moves every frame after it in the skin layout, and every `char_*` frame rect from there on goes stale. | **Yes**, until the char sprites are synced (see below) |
| The conversion code changes (i.e. how colors or the palette swatch are handled) | Change the code and bump `SkinConverter.Version` | No |

**Syncing the char sprites after a layout change.** There's no tool for this yet. One could be built: `SkinConverter` already works out where every frame lands, so a script could rewrite only the frame rects of the matching `char_*` sprite frames (`link_X` in the data is `char_X` in the workspace, frame for frame) and shift their offsets by however much the trim moved, so the art stays put. It would leave everything else (offsets, durations, hitboxes, POIs, drawboxes) alone. Build it if a change like this ever comes up, rather than fixing rects by hand.

**A possible simplification:** `sprite_trim_data.json` may not need to be a stored file. Its trims are the bounds of each frame's tile pieces in `rom_animation_data.json`, and its hashes come from the base Link's pixels, which `base_link_skin.png` has. If `SkinConverter` computed them itself, the two data files could never get out of sync. Check that the computed values exactly match the stored ones before switching.

## Data

In `asset_workspaces/skin_workspace/data`. Embedded into the game, the sprite editor and the skin export by `SkinConversion.projitems`, so none of them reads them from disk:

- `rom_animation_data.json`: every link animation as the ROM defines it, i.e. which tile pieces make up each frame and where. Hand tweaked in places. A piece marked `isEquipment` isn't drawn but still counts toward the frame's size, so it's also how to drop a piece without changing the layout, i.e. the tree pull's `AB` 7, an unused slot that holds the palette swatch.
- `sprite_trim_data.json`: how much to trim off each frame, and which frames share an image. Generated by the original import from `references/link.png`.
- `base_link_skin.png`: the default Link as an ALTTPR skin PNG, the source of `char.png`.
- `char_disclaimer.png`: the text telling modders not to edit `char.png`, which `gcs` stamps in its empty space. Only embedded into the sprite editor.

## References

In `asset_workspaces/skin_workspace/references`. Not used by any code, kept for reference:

- `link.png`: the original link art the char sprites were imported from. The top left 128x448 is the ALTTPR skin PNG layout (the source of `base_link_skin.png`), and the extra columns and rows hold the equipment (swords, shields and other items) that became `char_drawbox.png`.
- `rom_animation_data_original.zip`: `rom_animation_data_original.json`, a copy of `rom_animation_data.json` from before it was tweaked.

## Links

- Skin credits and previews: https://alttpr.com/en/sprite_preview
- Spriting repo (making ALTTPR skins): https://github.com/spannerisms/ALttPNG
- Main randomizer repo: https://github.com/Dessyreqt/alttprandomizer
