---
name: release-builds
description: Build GitHub releases of the game, relay server and/or editors with release_process/release.ps1, which sets the versions, updates the website's version and download links, builds every platform into one run folder and writes README.txt files on uploading them, then put them on GitHub with release_process/publish.ps1 and the GitHub CLI (gh). Also covers dev builds: throwaway local Release builds of one platform with build.ps1. Use for prompts like "build the 0.2 release", "release the relay server", "make an editors release", "release game and relay 1.0", "make the draft releases", "publish the release", "build me a dev build of windows, zip only, no help", "dev build of intel mac", "build the relay folder, no zip", or to test the release scripts themselves.
---

The script is documented in `release_process/readme.md`. Read it first. In short, from the repo root in PowerShell, `.\release_process\release.ps1` with any of:

| Param | Version rule |
|---|---|
| `-game X.Y` | same first number as now, last number not lower |
| `-relay X.Y` | same |
| `-game X.0 -relay X.0` | a higher first number needs both, with the same version ending in `.0` |
| `-editors X.Y` | not lower |

A full release passes all three. `-dryRun` does everything but build (repo changes, run folder, READMEs, empty placeholder zips) in a second. Passing the version `Versions.cs` already has is allowed (a rerun, or the first release). `-outputPath <full path>` changes where the run folder goes, the desktop by default.

## Before running

- **Version:** use the one the dev gave. If they didn't, read `Versions.cs`, propose one from the rules in `documentation/versioning.md` (BREAK if anything since the last release can change a match's outcome or what goes over the network or into replays), and ask. Don't guess a BREAK vs PATCH call
- **Assets:** a game release exports every map and sprite workspace itself, and stops if one fails. Dev builds don't: they use the exported sprites, spritesheets and maps already in `assets/`, which may be stale. If build.ps1 says they're missing, run `setup_assets.ps1` or the export-workspaces skill
- **Editors:** game releases (which export with the editors) and editor releases fail if an editor is open. Ask the dev to close it rather than killing it
- **Change notes:** each release adds an entry with an empty bullet for its notes to its section of `docs/release_history.html`, if there isn't one. The game builds bundle an offline copy of the site, so for a game release, ask whether the dev wants to write the notes first
- **Tips and sounds:** a game release (dry runs too) stops before changing anything if a tip overflows its dialog page or a sound isn't mono. Report which rather than converting sounds or allowing them as stereo unasked
- **Tests:** a release runs the unit tests first and stops before changing anything if one fails. Report the failures rather than fixing or skipping tests unasked

## Running

It's a long run (a game release is five platform builds, a few minutes each), so run it in the background with `run_in_background` and wait for the notification. Each build prints `=== Building ... ===`. Trim warnings not in the baseline fail the build by design, so report them rather than adding them to `trim_warnings_baseline.txt` yourself.

Each run makes a new folder, i.e. `ZBR Release 2026-12-17 1430` in the output folder, with a top level README.txt and a folder per series released. On success it prints the repo files it changed and the run folder. A Defender scan runs last, so if that's what failed, the build is complete but shouldn't be uploaded yet. If it warns that it skipped the scan, pass that on. On failure it prints the error, the repo files already changed and the partial run folder. Report both as is. Never delete run folders, even failed or test ones: the scripts and this skill leave that to the dev

## After

Tell the dev what the README.txt files in the run folder say is left, since those are theirs to do: scan the files in `virus_scan` in VirusTotal, sign the Mac build on a Mac, write the change notes, commit, and publish. Don't commit, push, tag or create a GitHub release unless asked.

## Publishing

`.\release_process\publish.ps1 -runFolder '<full path>'` tags the commit, pushes just the tags and makes draft releases. Adding `-publish` makes the drafts public and pushes master, which updates the website. See Publishing in the readme.

- **GitHub CLI:** it needs `gh`, installed and logged in. If the script says it isn't, give the dev the steps of GitHub CLI setup in `release_process/readme.md` rather than another way to install it:
  1. `winget install --id GitHub.cli -e --source winget` (run it for them only if they say so)
  2. `gh auth login --hostname github.com --web` in their own terminal, since it's interactive. Never run it for them, ask for a token, or print one (`gh auth token`)
- **Drafts:** only when asked to make or upload the release. It pushes tags, which are awkward to take back
- **`-publish`:** only when the dev explicitly asks to publish or go public, after they've had the chance to look over the drafts. Asking for a release or drafts isn't that. Say first which releases go public, and that every unpushed commit on master is pushed too
- **If it stops:** report why. Don't get around it with `gh` or git directly, and never delete or overwrite tags, releases or uploaded files unasked

## Dev builds

A dev build is a throwaway Release mode build for local testing or sending around, not a GitHub release: one `src/Engine/build/build.ps1` run, with no version, website or release history changes. Turn the prompt into its parameters:

| Prompt says | Parameter |
|---|---|
| windows (the default) | `-os win-x64` |
| windows 32-bit / x86 | `-os win-x86` |
| mac / apple silicon | `-os osx-arm64` (its zip is "Mac unsigned", which needs `sign_mac_app.command` on a Mac before it runs there) |
| intel mac | `-os osx-x64` |
| linux | `-os linux-x64` |
| game (the default) / relay / both | `-target game` / `relay` / `all` (no relay on Mac) |
| no help | `-includeHelp false` |
| no assets | `-includeAssets false` |
| folder only, no zip | `-zip false` |
| zip only | `-folder false` (already the default for Mac and Linux game builds) |
| keep the folder too | `-folder true` (already the default for Windows and relay builds) |

For example "dev build of windows, zip only, no help" is `& ".\src\Engine\build\build.ps1" -target game -includeHelp false -folder false`. Leave out what the prompt doesn't mention. Output goes to the desktop (`-baseOutputPath <full path>` for elsewhere).

- If the output folder or zip is already there, the build refuses. Tell the dev rather than deleting it, since it may be a build they're using
- If `src/Engine/build/dev_build_version.txt` exists, each zipping build bumps it and adds `_devN` to its zip names. That's expected for dev builds
- Run it in the background like a release, and run builds one at a time, since they share the build output folders
- Report the output path(s) when it's done

## Test runs

To check changes to the release process, use `-dryRun`, which skips the builds. Only do a full test run, which takes a while, when the dev asks or the change is in how the builds themselves run. Either way:

1. Copy the files the scripts write to the scratchpad first: `src/Shared/Versions.cs`, `docs/index.html`, `docs/netplay.html`, `docs/modding_and_tools.html`, `docs/release_history.html`. They may hold uncommitted work, so restore from these copies afterwards, never with `git checkout`
2. Run with the current versions from `Versions.cs`, so nothing is bumped, and the default output (the desktop). The scratchpad's path is too long: the Mac build nests assets deep enough to pass Windows' 260 character limit, which the script refuses up front for a game release
3. Check each release folder has every zip the README lists (the Mac one is the `_unsigned_` zip until it's signed; a dry run's are empty placeholders), and read the READMEs and the repo diff
4. Restore the copied files. If any changed during the run for reasons other than the script, diff first and only undo the script's hunks
5. Leave the run folder, and tell the dev its path so they can delete it
