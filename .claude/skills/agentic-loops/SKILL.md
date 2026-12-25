---
name: agentic-loops
description: Run the game's automated test and measurement harnesses and iterate on the results. Use when asked to profile CPU or allocations, measure frame times, run online match tests (desyncs, disconnects, bandwidth), run bots & emergent behavior tests, also called bot tests or bot test scenarios (botcombat, botinventory, botfairy, botfarm, botswim, botbombwall, botrockpile, botcrystal, botcling, jostle, cuccothrow), measure bot stuckness, review bot deaths over whole matches (stupid storm or moon pearl deaths), or otherwise launch Royale2D with ROYALE2D_* env vars and loop on build, run, read output, fix.
---

The workflows, scenarios and exact commands are in `src/Engine/documentation/agentic_loops.md`. Read the intro and the section for the workflow at hand before running anything:

- **Performance analysis**: offline CPU/allocation profiling and frame times (`ROYALE2D_DEBUG_SCENARIO`, `ROYALE2D_FRAME_TIMES`, the diagsession analyzers in `src/PerfTools`)
- **Online match tests**: `ROYALE2D_MATCH_TESTS`, see also `src/Engine/Royale2D/Debugging/MatchTests/readme.md`
- **Online performance analysis**: the `onlineperf` suite, profiled from the host
- **Bots & emergent behavior tests** ("bot tests" for short): `ROYALE2D_TEST_SCENARIOS`, see also `src/Engine/Royale2D/Debugging/TestScenarios/readme.md`
- **Bot stuck analysis**: `ROYALE2D_BOT_STUCK`, see also `src/Engine/Royale2D/Debugging/BotStuck/readme.md` and `src/Engine/documentation/bots/bot_debugging.md`
- **Bot death review**: `ROYALE2D_BOT_DEATHS`, see also `src/Engine/Royale2D/Debugging/BotDeaths/readme.md`

## Before a run

- Only launch the runs the user asked for. Multi-process, fast forwarded or long runs (online tests, bot stuck runs, bot death review, profiling) need the user's explicit go-ahead; if the prompt didn't ask for that run, say which run you want and why, and wait.
- Run the smallest thing that answers the question: one test or scenario a change could affect, not a whole suite.
- Measure the current build only. Don't build an older commit for "before" numbers unless asked; use previously recorded numbers (i.e. in code comments or docs) instead.
- Drive runs with env vars, never by editing `AdHocDebugScenarios.cs` (that's for setting up the dev's own F5 launch, see the adhoc-debug-scenario skill).
- Redirect each run's output to a file in the scratchpad and read only the result lines (`PASS`, `FAIL`, `STATS`) and exceptions, rather than printing whole logs.
- For bandwidth, use the match tests' `STATS` lines, with `ROYALE2D_MATCH_TEST_LAG` for higher pings (see "Measuring bandwidth" in agentic_loops.md).

## After a run

- Remove every `ROYALE2D_*` env var you set, and any scratch worktree you built a baseline in (`git worktree remove`).
- If you built with `-p:Optimize=true -p:TieredCompilation=false`, rebuild normally with `--no-incremental` so F5 isn't left on that build.
- Revert any temporary logging or `logBotStories` toggles you added to dig into a failure.
- Report results with before/after numbers and the noise across runs, not just a verdict. For bot stuck incidents, give each one's replay start time as m:ss (frame / 60).
- After a perf run worth keeping, add an entry to its metric's log in `src/Engine/documentation/agentic_perf_runs/` (`cpu_runs.txt`, `frame_time_runs.txt`, `alloc_runs.txt` or `bandwidth_runs.txt`, format in the Performance analysis tips of agentic_loops.md), and compare against its latest entry for that scenario.
- After a bot stuck batch, add an entry to `src/Engine/documentation/bots/bot_stuck_runs.txt` (format in the Bot stuck analysis tips of agentic_loops.md), and compare against its latest entry.

## Fixing

- Fix the code under test, not the test, unless the test itself is wrong.
- When a bot can't move precisely enough to pass a game check, prefer giving that check leeway for bots (`IsBotOrTakeover()`) over precise bot positioning logic.
- Bot stuck spots are often bad map data (i.e. broken ledge tiles). Check the tiles at a spot before changing bots.
- Rerun a few times before calling a bot fix reliable, since threaded pathfinding varies run to run.
