## Overview

Consult this checklist before doing any public official release and ensure "Last run" is up-to-date with what you're about to ship.

After doing one, update its "Last run" with the date and commit, i.e. `2026-12-24, <commit>`. For the ones done by reading rather than running tests, the next pass then only has to cover what changed since that commit. Not all of these need to be re-run every time, so use judgement on what changed.

## Checklist

### General

- Decide the final value of every playtest flag (`PlaytestFlags.cs` and `PlaytestFlagsHighPri.cs`), and make sure the help site matches
  - Last run: 2026-12-31, 3dddd58 (no flags changed since v1.0)
- Ensure no leftover `RTODO`, `ANOW`, `ATODO`, or polish mode values (fields in `PolishData.cs`, which have to be burned into code)
  - Last run: 2026-12-31, 3dddd58
- All changed maps need `apd`, `aga`, and `gmm` scripts re-run
  - Last run: 2026-12-27, dd4a18e, no maps changed since (`apd` and `aga` on OOT, `aga` on the dark world, the only maps changed since v1.0. `apd` on the dark world and `gmm` on both weren't needed, since the dark world only changed inside a house with no drop coords and OOT's main section looks identical. `gmm` shouldn't be run on the light and dark world, whose minimaps were not made with it and would be replaced)
- Ensure new audio files added are normalized
  - Last run: 2026-12-31, 3dddd58 (no audio added since v1.0)

### Writing

- Vet `Tips.cs` for inaccuracies. (It can't be changed without a breaking update so is more important to get right than say, help site)
  - Last run: 2026-12-31, 3dddd58 (no tips changed since v1.0)
- Be sure help site is up-to-date with changes
  - Last run: 2026-12-31, 3dddd58 (only the changes since the last full pass, where every page was checked against the code, including the editor Help Guide)
- Ensure the help site's Custom Settings text (How to Play) and preset viewer (`docs/preset_viewer.js`) match the game
  - Last run: 2026-12-31, 3dddd58 (no custom settings changed since v1.0)

### Agentic Loops

- Ensure no perf regressions. Run agentic perf tests. See performance.md
  - Last run: 2026-12-24 (offline frame times, 3 to 9% under 12-21 but far within the 60 FPS budget), and 2026-12-21 (online host CPU and allocations, and offline CPU and allocations). Logs: `cpu_runs.txt`, `alloc_runs.txt` and `frame_time_runs.txt` in `src/Engine/documentation/agentic_perf_runs`
- Ensure no netcode or bandwidth regressions. Run agentic netcode tests. See bandwidth.md
  - Last run, bandwidth (`onlineperf`): 2026-12-24 (`onlineperf:1-3` with no lag, and `onlineperf:4` at Moderate lag, direct and relay only. `onlineperf:4` at Slow lag was last run 2026-12-21). Log: `bandwidth_runs.txt` in the same folder
  - Last run, netcode tests (`online`): 2026-12-29, dfb03de (8/8 passed with direct connections, and 8/8 relay only)
- Ensure bots and emergent behavior don't have regressions. Run the agentic workflows below
  - Last run, bot stuck analysis: 2026-12-24 (5 matches of 99 bots with Pegasus Boots, no stuck incidents). Log: `src/Engine/documentation/bots/bot_stuck_runs.txt`
  - Last run, bots & emergent behavior tests: 2026-12-27, dd4a18e (all 11 suites, 114/114 passed)
  - Last run, bot death review: 2026-12-24 (`matches:5,bots:30,seed:1000`, light world without Moon Pearl Mode, nothing flagged)

### Misc Investigations

- Ensure saved options and controls from the previous version still load
  - Last run: 2026-12-31, 3dddd58 (by reading the code: how they're saved and loaded hasn't changed since v1.0, and 2.1 and 2.2 only add options that are off by default. Not run with real files of older versions)
- Ensure no exploits/severe balance issues
  - Last run: 2026-12-24 (by reading the code. Not covered: tile by tile map checks for unreachable spots, and cheesing bots only lightly)
- Ensure security: file system access and netcode vulnerabilities
  - Last run: 2026-12-24 (by reading the code).
- Ensure errors and crashes are handled and logged well, with no PII in logs. See logging.md
  - Last run: 2026-12-24 (by reading the code. Not run yet: a crash mid online match, and a Release build's log file)
- Ensure no sensitive information leaked in source code or Git history (credentials, PII, etc)
  - Last run: 2026-12-24. Nothing found
- Dependencies have no known vulnerabilities (dotnet list package --vulnerable), and dependencies.md is current.
  - Last run: 2026-12-31, 3dddd58. NuGet scan clean

