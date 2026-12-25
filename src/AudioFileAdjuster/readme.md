## Overview/Architecture

AudioFileAdjuster is a simple tool built in SFML.NET with three purposes: quickly adjust/normalize a group of audio file's volumes (mode 1), quickly set loop points in audio files and hear them in real time for quick feedback and iterative polish (mode 2), and export the music workspace into the game's `assets/music` (see Music export below).

Winforms/WPF is not used, because SFML.NET already provides good audio functionality and is already used by the engine project, and because SFML.NET is far simpler. We don't need fancy windows OS UI, can just use simple primitives drawn in SFML because this is a relatively simple tool, and do all UI in an update loop.

It references Shared so it parses audio file names (`AudioFileName`) exactly like the engine, and uses Shared's path helpers and export folder sentinels for the music export.

## How to use

### Configuration

The tool reads its settings from `audio_file_adjuster_config.ini` next to its exe (or on the desktop, if `saveDevConfigsOnDesktop` in `PathConstants.cs` is set to true). It takes `#` or `//` comments and `key = value` lines, then `[soundFolders]` and `[loopMusicFolders]` sections listing one folder per line. If the file is missing or empty, or leaves a key or section out or a section empty, the defaults are used: normalization mode, `assets/sounds` for `soundFolders` and the music workspace for `loopMusicFolders`. **Open config** in the top bar opens it in your text editor (writing the defaults first if it's missing or empty), and **Reload** restarts the tool to pick up your changes. Folders must be full paths. Missing ones are skipped with a warning.

- `loopFinderMode`: picks which of the two modes the tool runs in.
  - `false`: volume normalization mode. Shows a grid of sounds loaded from `soundFolders`, each with its average loudness and a volume slider you can adjust. Note you can't set the volume above the max amplitude in the sound file (the slider is capped to it) as this would result in destructive information loss.
  - `true`: loop point finder mode. Shows a list of music tracks loaded from `loopMusicFolders`, each with a waveform and draggable loop start/end markers. Audio tracks played here will automatically loop when they hit the end loop point.
- `skipAutoTrim`: loop finder mode only. On startup the tool normally finds silence at the start and end of each track and offers to trim it from the files on disk (loop points in the file names shift to match). Declining the prompt quits the tool. Set this to `true` to skip the check.
- `soundFolders` / `loopMusicFolders`: the folders to load audio files from in each mode. To adjust music volumes, add a music folder to `soundFolders` and use normalization mode.

Layout values (cell sizes, spacing, scroll speed) are static fields at the top of `Program.cs`.

Settings are stored in the file names (e.g. `dungeon.32,545.73,223.v50.ogg` loops from 32.545s to 73.223s and plays at 50% volume), the same way the engine reads them. Edited entries show their name in a different color. **Export N changed** in the bottom bar renames the changed files on disk. Nothing is saved until you export, except for auto-trim, which writes to disk as soon as you confirm it.

The filter box at the top filters entries by name.

### Hotkeys

Hotkeys act on the focused entry, which has an outline. Click an entry or play it to focus it. Hotkeys are disabled while the filter box has focus.

| Key | Action |
| --- | --- |
| Space | Play / pause |
| Home | Seek to start |
| End | Seek to end |
| Hold 2 / 3 / 4 | Play at 2x / 3x / 4x speed (this also raises the pitch) |
| E | Loop finder mode only: move the loop end to the best match for the current loop start. Press again to try the next best match. Use this when the start is the point you're sure of, like the main theme's first downbeat. |
| Shift+E | Loop finder mode only: move the loop start to the best match for the current loop end. Press again to try the next best match. Use this when the end is the point you're sure of, like a spot just before the track fades out. |

Mouse: drag the volume slider or the playback bar in normalization mode. In loop finder mode, drag the loop marker handles above and below the waveform, or click/drag the waveform to seek.

### Music volume above 100%

SFML/OpenAL can't play audio louder than its samples (gain is capped at 1). For sounds the engine works around this by scaling the samples by the file name's volume on load, so a `.v150` sound plays louder in game. Music streams from the file and can only use SFML's volume, so the music export bakes volumes above 100% into the samples instead, and a `.v128` track plays louder in game.

To set one, load the music workspace in normalization mode, which plays tracks at their real volume above 1.00 too, then set the volume and export as usual. The slider stops at the clipping limit. Then export the music to hear it in game.

## Music export

The music source is `asset_workspaces/music_workspace`, which this tool edits. The game plays `assets/music`, an unversioned export of it. Keeping the source untouched means every export starts from the original.

Export with the **Export music** button in the bottom bar (it first saves any changed names), or headless from the repo root:

```
dotnet run --project src/AudioFileAdjuster -- --export-music [--quality <-0.1 to 1>]
```

The headless export prints each encoded or removed track and exits with 1 if any track failed. The release build (`src/Engine/build/build.ps1`) runs it before copying the assets, and `setup_assets.ps1` at the repo root runs it along with the map and sprite exports. Both always export from the workspace into `assets/music`, which must be missing, empty or a previous music export (it holds a `.editor_export` sentinel, see `src/Editor/documentation/workspaces_and_export.md`).

For each OGG the export:
- Cuts the audio exactly at the loop end in its name, which the game never plays past, and drops the loop end from the output's name. The engine loops a name with only a loop start back to it at the file's end. Play-once tracks (`AudioFileName.playOnceMusicNames` in Shared) and tracks without loop points keep their full length and name. Without a re-encode, the cut is lossless (`OggTrimmer`): it drops the Ogg pages past the loop end and marks the last kept page as ending at it, which decoders cut playback at. The output is decoded and must match the source's samples exactly up to the loop end.
- Bakes a volume above 100% into the samples and drops it from the name. A volume that would clip fails that track, with the most it can go. This has to re-encode.
- Lowers the quality of the tracks in `MusicEncoder.reducedQualityMusicNames` (empty for now, so no track loses quality) to shrink the download, by re-encoding them as Vorbis at a set quality (`MusicEncoder.defaultQuality`), with the managed `OggVorbisEncoder` package. Sources below 32 kHz get `MusicEncoder.lowSampleRateQuality` instead: at the same quality they get far fewer bits, and ours were already lossy at low bitrates, so they sounded notably worse. If the re-encode isn't smaller, the lossless version is kept. The other tracks keep their quality, since lowering it would save little, and a volume baked into one of them re-encodes at `MusicEncoder.bakedVolumeQuality`, a bit above our sources' bitrates (max quality tripled the size without sounding better than the lossy source).

Anything else is copied as is. Only files directly in the workspace are read, like the engine loads them. A failed track's old output is removed, so the game doesn't play a stale version of it.

When re-encoding, the encoder loses a half block of audio from the start when decoded, so the tool measures it and pads that much silence in front. Every output is then decoded and checked against the source for length, loudness and alignment, and a mismatch fails the track. A length or alignment mismatch would shift the loop points. The loudness check catches an encoder bug: some qualities and sample rates come out far too quiet (i.e. 0.6 and 0.7 at 32 kHz and up, at about half amplitude) or don't decode at all (0.3 and 0.4 at 32 kHz and up).

The encoder also changes its static setup templates while encoding, so a track could crash (or come out different) depending on which tracks were encoded before it in the same process. So each track is encoded in its own process (the tool starts itself again with a hidden `--export-music-track` argument), several at a time.

**Only changed tracks are exported.** A `.music_export_manifest` file in `assets/music` records each output's source name, source hash, whether it's a reduced quality track and the quality override. A track whose entry still matches and whose output exists is skipped, and outputs no source produces anymore are deleted. The release build leaves the manifest out of the game's copy. Bump `MusicExport.version` when an export change should redo every track.

**Comparing qualities.** `--quality` replaces the default qualities for every reduced quality track, low sample rate ones included. It works like oggenc's `-q` divided by 10, so 0.1 is about `-q 1`. Export at a quality and listen in game. Since the manifest records the override, exporting again without it (or a release build) exports those tracks again at the defaults.

