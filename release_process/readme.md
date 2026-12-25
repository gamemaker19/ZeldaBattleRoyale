# Release process

How to put a new version of the game, relay server or editors on GitHub Releases. At the time of this writing, only Windows can build releases. For local or throwaway builds, see Build in the [engine readme](../src/Engine/readme.md) instead.

- `release_checklist.md`: what to check by hand before a public release
- `release.ps1`: checks, builds and scans a release, and writes the steps left to do
- `publish.ps1`: puts a built release on GitHub, as drafts first
- `release_common.ps1`: the functions behind them

## Setup

Besides what building the repo needs (see Getting started in the [top level readme](../readme.md)), releases use:

- **Node.js**, for checking the tips of game releases. Install it with `winget install --id OpenJS.NodeJS.LTS -e --source winget`.
- **GitHub CLI** (`gh`), for `publish.ps1`. See below.

### GitHub CLI setup

Once per PC, in a terminal:

1. Install it: `winget install --id GitHub.cli -e --source winget`
2. Open a new terminal, so `gh` is on its PATH.
3. Log in: `gh auth login --hostname github.com --web`. Approve it in the browser, with an account that can write to the repo.
4. Check it: `gh auth status`

The login is stored on the PC and covers all of the account's repos, so anything run by your Windows user can use it. Never put its token in the repo or a script. To log out, run `gh auth logout`. To update the tool, run `winget upgrade --id GitHub.cli -e --source winget`.

## Steps

1. Go through [release_checklist.md](release_checklist.md).
2. Pick the versions, see [Versioning](../documentation/versioning.md). For the first release, use the ones `src/Shared/Versions.cs` already has.
3. For a game release, write the change notes in `docs/release_history.html` now if they should also be in the download's offline help (see Change notes below).
4. Close the map and sprite editors, since game and editor releases rebuild them.
5. Run `release.ps1` with the version of each thing to release, i.e. from the repo root:
   ```
   .\release_process\release.ps1 -game 0.2
   .\release_process\release.ps1 -relay 0.2 -editors 1.1
   .\release_process\release.ps1 -game 1.0 -relay 1.0
   ```
   A BREAK bump (the last example) needs both the game and relay server with the same version, while PATCH bumps go alone.
6. Scan the files in the `virus_scan` folder of the folder the script made in [VirusTotal](https://www.virustotal.com) before publishing anything. The script only scans with Microsoft Defender. They are organized by priority, with windows game build being highest, and with external libraries being in subfolders that are lower pri to scan (but still could be useful in case of compromised build machines)
7. Follow the top level `README.txt` in the same folder: write the change notes, sign the Mac build and commit, without pushing.
8. Make draft releases, look them over on GitHub, then make them public (see Publishing below):
   ```
   .\release_process\publish.ps1 -runFolder '<full path to the run folder>'
   .\release_process\publish.ps1 -runFolder '<full path to the run folder>' -publish
   ```

Agents run the script with the release-builds skill (`.claude/skills/release-builds/SKILL.md`).

## Release series

Each is released only when its own version changes:

| Series | Tag | Files | Latest |
|---|---|---|---|
| Game | `v0.2` | Windows x64 and x86, Mac (Apple Silicon, signed) and Mac Intel, Linux | Yes |
| Relay server | `relay-v0.2` | Windows, Linux | No |
| Editors | `editors-v1.1` | Windows x64 | No |

Only game releases are marked latest, so the repo's releases page always shows players the game.

## What the script does

In order, stopping if anything fails:

1. For a game release, checks that every tip fits on a dialog page (`src/Engine/build/check_tips.js`, which needs Node.js) and that the sounds in `assets/sounds`, `assets/voices` and the skin workspace's `skin_voices` are mono, since stereo ones don't pan.
2. Runs the unit tests of what it releases: `src/Engine/Tests` for the game or relay server, `src/Editor/MapEditorTests` and `SpriteEditorTests` for the editors. Nothing has been changed up to here.
3. Sets the versions in `Versions.cs`, points the website's version text and download links at the release, and adds its release history entry.
4. For a game release, exports every map and sprite workspace, so it never ships stale ones. This comes after setting the versions since map exports are stamped with the editor version.
5. Builds every file into a new folder, i.e. `ZBR Release 2026-12-17 1430` on the desktop (or in `-outputPath <full path>`). It holds a folder per series released (`relay`, `game`, `editors`), each with a `README.txt` on what goes in GitHub's new release form, and the top level `README.txt`.
6. Copies every executable and library (Windows, Mac and Linux) out of the built zips into a `virus_scan` folder in it, for scanning in VirusTotal by hand. Each build has a folder in it, numbered by scan priority (`Pri0_` first): Windows builds before Mac and Linux, and the game, relay server then editors within each. Third party files are in its `libs` subfolder, and matter less. Files that are the same in several builds are only copied once, into the first one's folder.
7. Scans the whole folder with Microsoft Defender, which only reports threats and never quarantines the build. It comes with Windows, but turns itself off when another antivirus is installed. The scan is then skipped with a warning.

It doesn't commit, upload or delete anything, so delete old run folders by hand.

If a release fails partway, it lists the repo files it already changed. Rerunning with the same version is allowed, and makes a new run folder.

`-dryRun` skips the tests, exports, `virus_scan` folder and Defender scan and does everything but build, in a second: the repo changes, and a run folder (named `... dry run`) with every README and an empty placeholder for each zip. Use it to check changes to the release process itself.

## Publishing

`publish.ps1` checks everything before it changes anything: the GitHub CLI is logged in and can write to the repo, git's origin is the repo the website links to, the release's changes are committed on an up to date master, the change notes are written, and the run folder has the zips of the versions in `Versions.cs`.

- **Without `-publish`**, it tags the current commit (unless the tags exist), pushes just the tags, and makes a draft release per series with its title, change notes and zips. Drafts are only visible to people who can write to the repo. If the signed Mac zip isn't there yet, it warns and carries on. Rerunning it adds missing zips to the drafts, and leaves the rest as is, including edits made on GitHub.
- **With `-publish`**, it stops if a draft is missing any zip. Otherwise it publishes the drafts, the game last, then pushes master. Master goes last since pushing it updates the website, whose download links only work once the releases are public. It pushes every commit on master, not just the release's. If it fails partway, rerunning continues from there.

It never deletes or overwrites a tag, release or uploaded file. To replace a zip in a draft, delete it from the draft on GitHub, then rerun.

The run folder's READMEs also say how to do this by hand, without the GitHub CLI.

## Change notes

`docs/release_history.html` has a section per series. Each release adds an entry at the top of its section, with a link to its GitHub release and an empty bullet for the change notes, unless one is already there. `publish.ps1` also uses them, as plain text bullets, for the GitHub release's description. The game builds bundle the page in their offline help, so write a game release's notes before running it to have them in the download too.

## Website links

The website's GitHub links are paths in the repo (`<a data-github="releases/tag/v0.1">`), which `docs/site.js` turns into full links from its `githubRepo` constant, so renaming or forking the repo only changes that line.
