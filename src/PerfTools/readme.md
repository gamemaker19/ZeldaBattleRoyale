## Overview

Internal performance tooling for working on Royale2D itself, not shipped with the game or the editors. Open `PerfTools.sln`.

**AllocDiagsessionAnalyzer** and **CpuDiagsessionAnalyzer** decode a Visual Studio `.diagsession` performance capture (.NET Object Allocation and CPU Usage respectively) into a plain-text hot-path report readable by a human or an AI agent, instead of needing to open it in VS's own (GUI-only) profiler viewer. Their shared code (input handling, stack views, call trees) is in **DiagsessionCommon**.

## Usage

From this folder:
```
dotnet run --project AllocDiagsessionAnalyzer -- [path to .diagsession file, extracted diagsession folder, or .etl file] [--include <substring>]... [--exclude <substring>]...
dotnet run --project CpuDiagsessionAnalyzer -- (same arguments)
```

Each writes its report to `<input-name>.alloc.txt` / `<input-name>.cpu.txt` next to the input, and also prints it to stdout. Captures go in a `diagsessions` folder on the Desktop (`PathConstants.diagsessionsFolderPath`), including ones saved from VS's profiler. With no path, picks the most recent `.diagsession` there (so pass the path if the latest capture is the other kind). Both report an "All samples" view and a "Steady state" view (every thread after match/world loading finishes, since loading otherwise dominates short captures), each with rates per second and per 60 Hz frame (also for the more settled second half), a per-second timeline, a ranking of methods by inclusive cost, a leaf-frame ranking and a merged call tree. `--include`/`--exclude` add a custom view of only the stacks with (or without) a frame containing that text, i.e. `--include Royale2D.Bot.Update`.
- Alloc: exact bytes per allocation, decoded from VS's own events, plus allocated types from the CLR's AllocationTick samples.
- CPU: CPU time by thread role (main thread, bot pathfinding workers, JIT, GPU driver and audio threads), a main-thread-only steady state view with ms per frame against the 16.7 ms budget, and unresolved native code shown as `[module]`. Only on-CPU time is sampled, so waits (vsync, locks) never show up.

## Capturing

To capture without opening VS (run from the game's bin folder so it finds its assets):
```
"C:\Program Files\Microsoft Visual Studio\18\Community\Team Tools\DiagnosticsHub\Collector\VSDiagnostics.exe" start 1 /launch:<full path to the game's exe> /loadConfig:"<Collector folder>\AgentConfigs\DotNetObjectAllocBase.json"
"<Collector folder>\VSDiagnostics.exe" stop 1 /output:%USERPROFILE%\Desktop\diagsessions\capture.diagsession
```
Use `CpuUsageBase.json` instead for a CPU capture. Build the game with `dotnet build -c Debug -p:Optimize=true -p:TieredCompilation=false --no-incremental` first, then rebuild normally afterwards (also `--no-incremental`) so F5 isn't left on it.
- `Optimize=true` keeps the Debug quick start, but without optimizations every async method call heap allocates its state machine and all code runs slower, which buries the real hot paths. The reports warn when a capture comes from an unoptimized build.
- To pick the stress test without editing `AdHocDebugScenarios.cs`/`Program.cs`, set `ROYALE2D_DEBUG_SCENARIO` (i.e. `CrowdBrawl:99`, `PairwiseFights:99`, `OfflineWithBots:16`) in the game's environment. See `Debugging/DebugLaunchScenario.cs`.
- When the main thread is saturated (i.e. `TemplateCrowdBrawl`), a speedup shows up as more frames per second, not less CPU per second, so CPU captures can't show it. Set `ROYALE2D_FRAME_TIMES=<skip sim seconds>,<record sim seconds>` alongside `ROYALE2D_DEBUG_SCENARIO` (or `Debug.frameTimeRecordSeconds` by hand) for the game to write `r2d_frametimes.txt` (fps, sim speed, update/render percentiles) and a per-frame `r2d_frametimes.csv` to the Desktop; with the env var it then closes itself. Run it without the profiler attached, since profiling slows the game. Its window is in sim time, so runs at different speeds measure the same part of the match.
- `TieredCompilation=false` compiles every method fully optimized on first call. Otherwise the first ~10 seconds run unoptimized tier 0 code while the JIT recompiles hot methods, which inflated the main thread's time per frame about 2-3x in a 30 second capture. The trade off is slower startup, with JIT time on the main thread right after loading, so leave the first few seconds after loading out of comparisons (i.e. `--from`).
