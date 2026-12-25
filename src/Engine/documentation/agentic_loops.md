Several e2e testing and perf workflows were designed to involve "agentic loops", i.e. telling Claude to run the game with certain env settings, which triggers the Debug system harness and special testing scenarios immediately on launch, with output logged to console so the agent can read and act upon the info to make changes, and build/run again in a loop, until the tests pass, perf issues or regressions are resolved, etc.

**Limits**: there's no MCP server or other live control channel yet. Agents can only set launch parameters (the `ROYALE2D_*` env vars), read what a run writes (stdout, plus files like replays, bot stories, frame times and profiler reports), and edit scenario code and rerun. They can't send inputs or change state in a running game.

Here's a list of the general workflows. (If a new class of agentic loop workflow is added, add it to the list below.)

## Performance analysis

**Purpose**: Use this workflow for rapid, AI-assisted performance analysis and improvements. It runs a stress test scenario, profiles it (CPU or allocations) and/or records its frame times, analyzes the results into a text report, then fixes and re-measures. It uses custom DiagSession tools in the repo for parsing the diagsession files. See `src/PerfTools/readme.md` for the tools' details.

**Agentic prompt example**: "Profile the 99 bot crowd brawl's CPU, find the main thread's biggest bottlenecks, fix the simple ones, and measure the frame rate before and after with the frame time harness."

**Scenarios** (in `Debugging/TemplateDebugScenarios.cs`):
- `CrowdBrawl:<bots>` (`TemplateCrowdBrawl`): bots packed into one clump, each with 5 golden swords, killing each other and piling up dropped loot. Stresses collision between many characters and field items in one spot.
- `PairwiseFights:<bots>` (`TemplatePairwiseFights`): bots fighting in pairs spread across lightworld with varied loadouts, unkillable so fights never end, with the camera jumping between them. Stresses combat, bot AI and rendering.
- `OfflineWithBots:<bots>` (`TemplateTestOfflineWithBots`): a normal match start, mostly bots landing and looting.

**Manual change example**: in `AdHocDebugScenarios.cs`'s `RunDebugScenario`, call `TemplateCrowdBrawl(99);`, and optionally set `frameTimeRecordSkipSeconds = 5; frameTimeRecordSeconds = 10;`, then run the game. Agents use the env vars below instead, so they never edit that file.

**Command examples** (PowerShell, from the repo root):
```
# Build like release but keep the debug harness. Rebuild normally (also --no-incremental) afterwards so F5 isn't left on it
dotnet build src/Engine/Royale2D -c Debug -p:Optimize=true -p:TieredCompilation=false --no-incremental
$bin = "src\Engine\Royale2D\bin\Debug\net10.0-windows7.0"

# Frame times, without the profiler: writes r2d_frametimes.txt (fps, sim speed, percentiles) and .csv to the Desktop, then closes the game
$env:ROYALE2D_DEBUG_SCENARIO = "CrowdBrawl:99"; $env:ROYALE2D_FRAME_TIMES = "5,10"
Start-Process "$bin\Zelda Battle Royale.exe" -WorkingDirectory $bin
# Add this to turn off vsync and the frame cap, so fps and the Display row show GPU load instead of waiting on the 60 cap
$env:ROYALE2D_UNLIMITED_FPS = "1"
# And this for the largest view: 2x camera zoom and widescreen, in a 21:9 window (needs High Fidelity in the options)
$env:ROYALE2D_WIDE_VIEW = "2,2560x1080"

# CPU capture (use DotNetObjectAllocBase.json instead for allocations). Env vars pass through to the launched game. Start it from
# the bin folder: the game finds its assets relative to the working directory, and crashes on load without them
$collector = "C:\Program Files\Microsoft Visual Studio\18\Community\Team Tools\DiagnosticsHub\Collector"
Push-Location $bin
& "$collector\VSDiagnostics.exe" start 1 "/launch:$((Resolve-Path .).Path)\Zelda Battle Royale.exe" "/loadConfig:$collector\AgentConfigs\CpuUsageBase.json"
Pop-Location
# Captures go in Desktop\diagsessions, where the analyzers look for the latest one when given no path
$diag = "$env:USERPROFILE\Desktop\diagsessions"; New-Item -ItemType Directory -Force $diag | Out-Null
& "$collector\VSDiagnostics.exe" stop 1 "/output:$diag\capture.diagsession"

# Analyze into <capture>.cpu.txt / .alloc.txt next to the capture
dotnet run --project src/PerfTools/CpuDiagsessionAnalyzer -c Release -- "$diag\capture.diagsession" --from 15
dotnet run --project src/PerfTools/AllocDiagsessionAnalyzer -c Release -- "$diag\capture.diagsession"
```

**Tips**:
- Compare frame times, not CPU per second, when the main thread is saturated (i.e. the crowd brawl): a speedup there shows up as more frames, not less CPU. Run frame time runs without the profiler, since it slows the game.
- Frame time windows are in sim seconds and the stress tests use a fixed seed, so before/after runs measure the same part of the match. Bots' threaded pathfinding still varies a little run to run, so treat a few percent as noise.
- With tiered compilation off, each method is JIT'd on first call, so skip the first few seconds after loading (`--from`, or the frame times' skip).
- `--from/--to` and `--include/--exclude` narrow a report to one spike or one code path, and "Nearest non-framework callers" traces time hidden in runtime code (`[coreclr]`) back to game code.
- `agentic_perf_runs/` (next to this doc) logs past runs as baselines, newest first, one file per metric: `cpu_runs.txt`, `frame_time_runs.txt`, `alloc_runs.txt` and `bandwidth_runs.txt` (see "Measuring bandwidth"). Before measuring a change, compare against the latest entry for that scenario. After a run worth keeping (a new baseline, or the before/after of a perf change), add an entry at the top of its file: the local date and time, the commit sha (and any uncommitted changes that affect perf), the scenario and capture or frame time settings, the headline numbers (steady state CPU/s, main thread and `World.Update`; the frame time summary; or steady state bytes and allocations per frame) and the top costs. Skip quick checks while iterating.

## Online match test scenarios

**Purpose**: Use this workflow to run various netcode scenario tests by opening two or more windows and connecting to real matches. Each test is one online match played by a host plus clients on this machine, with bots driving every character, and checks for desyncs, hangs, disconnects or bandwidth. Every process builds the same test from its name, so the test's debug settings can't cause a desync themselves. Each one logs `[MatchTest] START / STATS / PASS / FAIL` and exits 0 or 1, which the launching process turns into one result. See `Debugging/MatchTests/readme.md` for the test list, and `MatchTestRunner.cs`'s header for the spec.

**Agentic prompt example**: "I changed how InputSyncer acks inputs. Run online match tests 1 to 4 one at a time, and if any desync or time out, find the cause in the logs, fix it and rerun that test until they all pass."

**Tests** (in `Debugging/MatchTests/OnlineMatchTests.cs`, numbered in `GetTests()` order): a two player match ends, the same over a simulated slow connection, a deliberate desync gets detected (a canary for every other test's desync check), a client leaves mid-match, four player bandwidth stays in budget, CPU bots don't get stuck under online input delay, the host kicks a client mid-match, and a dead client lagging through a kick leaves without desyncing the others. To add one, add a `MatchTest` method to the suite: `configure` applies debug settings in every process, and `check` runs every world frame until it passes, fails or times out.

**Manual change example**: in `AdHocDebugScenarios.cs`'s `RunDebugScenario`, call `TemplateRunMatchTest(nameof(OnlineMatchTests.TestClientLeaves));`, then run the game. Your window hosts and launches the clients, and every window stays open after PASS / FAIL so you can watch or debug. Ad-hoc debug code goes after the template call (i.e. `TemplateTestOnlineLag(SimulatedLag.Moderate);`), and every window runs it. Agents use the env var below instead.

**Command examples** (PowerShell, from the repo root):
```
dotnet build src/Engine/Royale2D -c Debug
$bin = "src\Engine\Royale2D\bin\Debug\net10.0-windows7.0"

# online:2 runs test 2 only, online:1-3 tests 1 to 3, online all of them. Opens no window itself: it launches each test's game
# processes and prints their output prefixed with [P0], [P1], ... Exit code 0 if every test passed, 1 if any failed
$env:ROYALE2D_MATCH_TESTS = "online:1"
Push-Location $bin; & ".\Zelda Battle Royale.exe"; $LASTEXITCODE; Pop-Location
Remove-Item Env:ROYALE2D_MATCH_TESTS

# Any test over a simulated connection (a SimulatedLag name: VeryFast, Fast, Moderate, Slow, VerySlow, Pathological), i.e. to
# measure bandwidth at higher pings. Every process applies it, and it only affects the network, so it can't desync them
$env:ROYALE2D_MATCH_TEST_LAG = "Moderate"

# Send every input through the relay server. Windows on one machine otherwise connect directly, so relaying is barely exercised
$env:ROYALE2D_MATCH_TEST_RELAY_ONLY = "1"
```

**Measuring bandwidth**: every test logs a `STATS` line per process with `sentPerGameSec`, `receivedPerGameSec` (Lidgren's byte counts) and `relayPingMs`. `online:5` checks the budgets with 4 bots. For bot heavy traffic, use `onlineperf:4` (`StressFullMatch`, a real 100 player match) or the shorter `onlineperf:1` (`PerfCrowdedMatch`, 28 bots), whose host STATS line is the bot input owner's upload. Combine with `ROYALE2D_MATCH_TEST_LAG` for the ping columns of `documentation/netcode/bandwidth.md`. Log runs worth keeping in `agentic_perf_runs/bandwidth_runs.txt` (newest first: the local date and time, commit, test, lag and relay only settings, and each window's up and down rates), and compare against its latest entry for that test. Only add a row to `bandwidth.md`'s tables when a netcode change moves the numbers.

**Before/after against an older commit** (only when asked, since it's slow; otherwise compare against previously recorded numbers): build it in a scratch worktree (`git worktree add --detach <scratch folder> <commit>`), then copy the repo's `assets` files that are missing there into its `assets` folder, since exported sprites, maps, music and skins aren't in git and the game crashes on load without them. Copy only missing files, never over the repo's own. Alternate runs between the two builds, and remove the worktree with `git worktree remove` afterwards.

**Tips**:
- Each test opens 2 to 4 windows and plays in real time, and the whole suite takes several minutes, so run only the tests a change could affect, one at a time. Leave the windows alone while they run.
- Redirect a run's output to a file (`& ".\Zelda Battle Royale.exe" *> $out`) and read only the `[MatchTest]` lines and any exceptions, instead of the whole log. A test takes about 20 seconds (`online:5` about 100).
- Matches never fast forward online: unacked inputs would get resent every sim step, flooding the CPU and network and skewing the wall clock timed reports.
- Only raise the bandwidth budgets for an intended increase. A `STATS` line well above the measured rates in the budgets' comment is worth a look even when it passes.

## Online performance analysis

**Purpose**: The performance analysis workflow for online matches, combining the two above: the online setups are match tests (the `onlineperf` suite), started through the perf workflow's launch override, so the profiled exe is the host. The host launches the other windows itself, every window runs the same test, and they all leave cleanly and exit when it's done. The host is usually the one worth profiling: it runs every CPU bot's AI and the relay server, on top of the sim and netcode every window runs.

**Agentic prompt example**: "Profile the host's allocations in the online crowded match, find what the netcode allocates per frame (InputSyncer, UdpInputSyncPeer, the relay server), fix the simple ones, and compare the host's frame times before and after."

**Tests** (in `Debugging/MatchTests/OnlinePerfMatchTests.cs`; everyone unkillable with a sword, storm frozen, fixed seed):
- `PerfCrowdedMatch`: 2 windows and 28 bots. Stresses the host, which runs the bots' AI and sends their inputs.
- `PerfFourPlayers`: 4 windows and 12 bots.
- `PerfEightPlayers`: 8 windows and no bots. Stresses input syncing and relaying between many processes.
- `StressFullMatch` (`onlineperf:4`): a full 100 player match played like a real one, battle bus, storm and deaths included. 8 windows on bot takeover and 92 bots, fixed seed, 120 sim seconds (about 2.5 minutes). The stress test for bandwidth and load at full size, i.e. with `ROYALE2D_MATCH_TEST_LAG` to see the host's upload at higher pings.

The first three run 30 sim seconds, or until just after the frame time window if that's longer. It only fails on desyncs or hangs, so `ROYALE2D_MATCH_TESTS=onlineperf` also works as a desync check under load.

**Manual change example**: in `AdHocDebugScenarios.cs`'s `RunDebugScenario`, call `TemplateRunMatchTest(nameof(OnlinePerfMatchTests.PerfCrowdedMatch));`, and optionally set the frame time fields like the offline workflow, then run the game. Agents use the env vars below instead.

**Command examples** (PowerShell, from the repo root). Same build and analyzers as the offline workflow:
```
dotnet build src/Engine/Royale2D -c Debug -p:Optimize=true -p:TieredCompilation=false --no-incremental
$bin = (Resolve-Path "src\Engine\Royale2D\bin\Debug\net10.0-windows7.0").Path

# Frame times, without the profiler: each window writes its own r2d_frametimes_p<index>.txt/.csv to the Desktop (p0 is the host)
$env:ROYALE2D_DEBUG_SCENARIO = "MatchTest:PerfCrowdedMatch"; $env:ROYALE2D_FRAME_TIMES = "5,10"
Start-Process "$bin\Zelda Battle Royale.exe" -WorkingDirectory $bin

# Host CPU capture (DotNetObjectAllocBase.json for allocations). The capture only has the host process. Start it from the bin
# folder (see the offline workflow), and wait for every window to exit before stopping
$collector = "C:\Program Files\Microsoft Visual Studio\18\Community\Team Tools\DiagnosticsHub\Collector"
Push-Location $bin
& "$collector\VSDiagnostics.exe" start 1 "/launch:$bin\Zelda Battle Royale.exe" "/loadConfig:$collector\AgentConfigs\CpuUsageBase.json"
Pop-Location
while (Get-Process "Zelda Battle Royale" -ErrorAction SilentlyContinue) { Start-Sleep 2 }
$diag = "$env:USERPROFILE\Desktop\diagsessions"; New-Item -ItemType Directory -Force $diag | Out-Null
& "$collector\VSDiagnostics.exe" stop 1 "/output:$diag\online.diagsession"

# Narrow the report to one netcode area (one substring per run, i.e. also UdpInputSyncPeer or RelayServer)
dotnet run --project src/PerfTools/AllocDiagsessionAnalyzer -c Release -- "$diag\online.diagsession" --include InputSyncer
```

**Tips**:
- Online frame times add a line for how often the world waited on other players' inputs. If that's high, the frames are stalled on the network or a slower window, not the CPU of the window you're looking at.
- Every window shares this machine's CPU, so online frame times are noisier than offline. Compare runs with the same test, i.e. the host's file before and after.
- `RelayServerMatch.Work()` is the in-process relay server's thread, and `InputSyncer.StepFrame` → `World.Update` is the sim on the main thread. Everything else on the main thread is netcode, menus or rendering.
- Matches run in real time, never fast forwarded, so a run takes at least its sim seconds plus a few seconds of loading and lingering.
- Each match test lays its windows out in a grid that fits the primary screen (i.e. 8 windows in 4 x 2 on 2560 x 1440), each filling its cell, so a dev can watch every window at once.

## Bots & emergent behavior tests

**Purpose**: Use this workflow ("bot tests" for short) to check bots and other emergent behavior end to end, i.e. after changing bot logic or item collision. Emergent behavior comes out of many systems interacting, so it regresses easily and is hard to reason about without playing it. Each suite runs inside one offline match that resets in place between scenarios. Each scenario hands the main character to its bot (bot takeover) or to scripted inputs, checks what happens, and logs `[TestScenario:<suite>] START / PASS / FAIL`. Auto runs fast forward, log a `DONE` summary and exit 0 or 1. See `Debugging/TestScenarios/readme.md` for the suite list, and `TestScenarioRunner.cs`'s header for the spec.

**Agentic prompt example**: "I changed CollectItemBN. Run the botinventory test scenarios, and if any fail, find out why and fix the bot logic, not the test, then rerun until they all pass."

**Suites** (in `Debugging/TestScenarios/`, numbered in each suite's `GetScenarios()` order): `botcombat`, `botinventory`, `botfairy`, `botfarm`, `botswim`, `botbombwall`, `botrockpile`, `botcrystal`, `botcling`, `jostle` (field items knocked loose by rolls and dashes) and `cuccothrow` (thrown cuccos against walls, bushes and ledges). To add a scenario, add a `TestScenario` method to the suite and its `GetScenarios()`.

**Manual change example**: in `AdHocDebugScenarios.cs`'s `RunDebugScenario`, call `AdHocTestScenario();`, and point its `TemplateRunTestScenarios` call at a scenario, i.e. `TemplateRunTestScenarios(new BotCombatTestScenarios(), startScenarioName: nameof(BotCombatTestScenarios.TestSwordDuel));`, then run the game. F10 turns on bot takeover and starts the scenario, Home resets it and Delete / Insert move to the next / previous one. Pass `autoRun: true` to run the whole suite fast forwarded without F10. Agents use the env var below instead.

**Command examples** (PowerShell, from the repo root):
```
dotnet build src/Engine/Royale2D -c Debug
$bin = "src\Engine\Royale2D\bin\Debug\net10.0-windows7.0"

# botcombat runs every scenario in the suite, botcombat:4 scenario 4 only, botcombat:1-3 scenarios 1 to 3 (1-based, as in the log lines).
# Exit code 0 if every scenario passed, 1 if any failed
$env:ROYALE2D_TEST_SCENARIOS = "botcombat"
Push-Location $bin; & ".\Zelda Battle Royale.exe"; $LASTEXITCODE; Pop-Location
Remove-Item Env:ROYALE2D_TEST_SCENARIOS
```

**Tips**:
- Auto runs turn bot logs off, so the output is mostly the scenario lines. To dig into a failure, temporarily turn bot logs back on (`logBotStories`) or add logging, and revert it once done.
- Checks count world frames, so fast forwarding doesn't change results. Bots' threaded pathfinding can still vary run to run, so rerun a scenario a few times before calling a fix reliable.
- Fix the bot, not the test, unless the test itself is wrong.
- If a bot fails because it can't move precisely enough to pass a game check (i.e. lining up for a ledge jump), consider giving that check more leeway for bots, branching on `IsBotOrTakeover()`, instead of writing precise bot positioning logic. For example, ledge jumps need a human to push into the ledge on consecutive frames, but bots keep their push count through short gaps.

## Bot stuck analysis

**Purpose**: Use this workflow to measure how often bots get stuck in a real offline match, rather than pass or fail one behavior. Each run plays a bots-only match as a spectator, with the real battle bus, storm and AI, fast forwarded, and reports **stuck incidents per 10 bot-minutes** (lower is better). Stuck means wall running, idling in a behavior that shouldn't idle, or zoochosis (moving but revisiting the same few cells), with the thresholds in `BotStuckTracker.cs`. Runs are random and noisy on purpose, so compare the mean over several runs. See `Debugging/BotStuck/readme.md` for details, and [bot_debugging.md](bots/bot_debugging.md) for bot stories, overlays, replay bot info and other bot debugging tools.

This workflow is deliberately non-deterministic and actually embraces "flakiness" since bot behavior is so complex, unpredictable and intertwined, it would be unfeasible to analyze its behavior as a whole solely by isolating and studying its components. To that end, gradients are reported, like X% bot stuckness averages, a way to "grade" a change that tries to fix stuckness in one place, ensuring it doesn't take down the statistical average elsewhere.

**Agentic prompt example**: "Measure bot stuckness with 5 seeded runs, look at the TOP and INCIDENT lines, fix the most common cause, and rerun the same command to confirm the rate dropped beyond the noise."

**Manual change example**: in `AdHocDebugScenarios.cs`'s `RunDebugScenario`, call `AdHocBotStuck();` (set its `TemplateRunBotStuck` bot count, seconds and seed as needed), then run the game. It plays in real time (Space fast forwards) and pauses with the camera locked on each stuck bot: \\ unpauses to watch it, ] moves to the next stuck bot or resumes. Agents use the env var below instead.

**Command examples** (PowerShell, from the repo root):
```
dotnet build src/Engine/Royale2D -c Debug
$bin = "src\Engine\Royale2D\bin\Debug\net10.0-windows7.0"

# Each run is a fresh windowless process, one after another. seed:N makes run k use seed N+k, so before/after runs play the same matches.
# Add replay to save each run's replay. Exit code 0 if every run reported, 1 if any crashed or hung
$env:ROYALE2D_BOT_STUCK = "runs:5,bots:30,seconds:60,seed:1000"
Push-Location $bin; & ".\Zelda Battle Royale.exe"; $LASTEXITCODE; Pop-Location
Remove-Item Env:ROYALE2D_BOT_STUCK
```

**Tips**:
- Output lines start with `[BotStuck]`, prefixed with `[R<n>]` per run. `SUMMARY` has the mean, spread and pooled rate across runs: a change only helped if the mean drops well beyond the spread.
- `TOP` lists the spots (`i,j,section`) and behaviors with the most incidents, and `INCIDENT` lines give each one's recent behavior switches. Start from the top spot or behavior.
- Many stuck spots are bad map data rather than bot logic (i.e. broken ledge tiles), so check the tiles at a spot before changing bots.
- If an incident doesn't look stuck when watched, tune the thresholds in `BotStuckTracker.cs` rather than the bots.
- To see what a stuck bot was doing, add `stories,storypf:summary` (`stories` turns on `replay` too). Each bot's story (its log lines, pathfinding queries and its `[BotStuck]` INCIDENT/RESUMED/ENDED lines) is saved once at the end of the run, to the folder in the `bot stories saved to` line. Stories keep only their latest 256K-512K characters (once over 512K, the oldest half is dropped), and `storypf:summary` drops the visited node lists so they reach further back; without it, early incidents may already be trimmed out. A run that crashes or hangs saves no stories.
- It doubles as a bot exception hunt: debug builds treat bot task exceptions as fatal, so a run that hits one crashes with `Fatal error:` and the stack trace. Use many bots and longer runs, i.e. `runs:3,bots:99,seconds:180`, and add `moonpearl` for moon pearl mode.
- `bots/bot_stuck_runs.txt` logs past runs as baselines, newest first. Before a run, compare against its latest entry by rerunning the same settings and seeds. After a run, add an entry at the top: the local date and time, the commit sha (and whether the tree had changes that affect bots), the exact `ROYALE2D_BOT_STUCK` value, the `SUMMARY` line, and one or two lines per incident (type, bot, spot, replay start time as m:ss, duration, behaviors, and the cause if known). Skip runs that only re-check a single seed while debugging.

## Bot death review

**Purpose**: Use this workflow to catch late game bot mistakes, like a roaming bot walking into the storm or a bot standing still instead of heading for the safe zone, which come out of a whole match's chaos and can't be forced with a set up scenario. Each match is a whole offline match of bots, fast forwarded, with the real battle bus, storm and AI. A match that flags a stupid death (or standing still as the storm closes in) keeps its replay, bot stories and an analysis text file next to them, to study later. See `Debugging/BotDeaths/readme.md` for what gets flagged and how to study a match. It's kept separate from bot stuck analysis, which grades how often bots get stuck early and often rather than hunting rare mistakes.

**Agentic prompt example**: "Run 5 bot death review matches, read each flagged incident's analysis, story and behaviors, write what caused it under Agent notes, and fix the most common cause."

**Command examples** (PowerShell, from the repo root):
```
dotnet build src/Engine/Royale2D -c Debug
$bin = "src\Engine\Royale2D\bin\Debug\net10.0-windows7.0"

# Each match is a fresh windowless process, about a minute for 30 bots. Add moonpearl for moon pearl mode, smart to make every bot smart,
# keepall to keep matches with nothing flagged. Exit code 0 if every match reported, 1 if any crashed or hung
$env:ROYALE2D_BOT_DEATHS = "matches:5,bots:30,seed:1000"
Push-Location $bin; & ".\Zelda Battle Royale.exe"; $LASTEXITCODE; Pop-Location
Remove-Item Env:ROYALE2D_BOT_DEATHS
```

**Tips**:
- `REPORT` lines give each flagged match's analysis file (`<replay>_deaths.txt`). Each incident lists when to start watching the replay, the bot's story file, and its behaviors leading up to it. Read the story at those frames (frame = seconds x 60).
- Add what you find under `## Agent notes` in the analysis file, so the next look at that replay starts from it.
- A flagged incident is a lead, not a verdict: check the story before changing bots, and check the tiles at the spot, since bad map data can look like a bot mistake.
