# Bot Stuck Monkey Tester

Measures how often bots get stuck in a real offline match, rather than passing or failing. Each run plays a bots-only match as a spectator, with the real battle bus, storm and AI and almost nothing mocked, fast-forwarded. The one exception is landings: bots land anywhere with equal odds rather than favoring chests (LandingHeatmap), so runs cover the whole map. It reports **stuck incidents per 10 bot-minutes** (lower is better). Runs are random and noisy on purpose, so compare the mean over several runs.

What counts as stuck, defined in `BotStuckTracker.cs` with all thresholds in one place:
- **WallRun**: holding a direction for 4s while staying within 12px.
- **Idle**: standing still for 6s in a behavior that isn't meant to stand still. A bot with no behavior at all is reported as **NoBehavior**.
- **Zoochosis**: moving the whole time for 15s, but revisiting the same few cells over and over (each cell 3+ times on average). Health, item, rupee or arrow changes, or nearby characters taking damage, count as progress and reset the 15s window.

## Running it

Build Debug, then run from the bin folder:

```powershell
dotnet build src/Engine/Royale2D/Royale2D.csproj -c Debug
cd src/Engine/Royale2D/bin/Debug/net10.0-windows7.0

$env:ROYALE2D_BOT_STUCK = "runs:5,bots:30,seconds:60"
& ".\Zelda Battle Royale.exe"; $LASTEXITCODE
Remove-Item Env:ROYALE2D_BOT_STUCK
```

Settings, comma separated:
- `runs`: number of runs (default 1). Each run is a fresh process, one after another.
- `bots`: number of bots (default 30, max 99).
- `seconds`: world seconds measured after every bot has dropped (default 60).
- `seed:N`: run k uses seed N+k, so before and after comparisons play the same matches.
- `replay`: saves each run's replay, so an incident can be watched at its frame.
- `moonpearl`: plays moon pearl mode.
- `noswim`: nobody can swim. Flippers are switched off in the match's rules, so bots never path through water and anyone knocked into deep water is put back on land. Use it to measure everything else when swimming issues get in the way. Replays keep it, since it's a match rule.
- `flippers`: everyone spawns with flippers, added to the match's spawn items, so swimming issues come up far more often. Bots can still drop them for better items. Can't be combined with `noswim`. Replays keep it, since it's a match rule.
- `boots`: everyone spawns with pegasus boots, added to the match's spawn items, so dashing issues come up far more often. Bots can still drop them for better items. Replays keep it, since it's a match rule.
- `ban:ITEMS`: switches items off in the match's rules, so they never show up, i.e. `ban:shovel+pegasusBoots` (item type names joined by `+`, case insensitive). Use it as a control without newer bot item use. Banning `flippers` is the same as `noswim`. Replays keep it, since it's a match rule.
- `stories`: keeps bot stories on, which log stuck incidents too. They're only saved with the replay, into a `<replay>_botstories` folder next to it, so this turns on `replay` too.
- `storypf:full|summary|none`: how much of each pathfinding query bot stories record. `summary` drops the visited node lists, which are most of a story's size.
- `map:NAME`: plays that map, i.e. `map:oot` (default lightworld).
- `rushers:N`: exactly N bots rush the master sword, instead of the random roll (see GetMasterSwordBN.cs). Rushers aim their landing at the sword, unlike the other bots' unbiased landings.

Debug builds treat a bot task exception as fatal, so a run that hits one crashes with `Fatal error:` and its stack trace in the output, and counts as a failure. Runs with many bots and longer `seconds` double as an exception hunt.

Output lines start with `[BotStuck]`. Each run's lines are prefixed with `[R<n>]`:
- `RUN`: the run's headline, plus incident counts by type.
- `INCIDENT`: one line per incident, with its spot (`i,j,section`), the behaviors involved and its recent behavior switches.
- `TOP`: the spots and behaviors with the most incidents.
- `SUMMARY`: across runs, the mean, spread and per-run values of the headline, plus the pooled rate (all incidents over all bot-minutes).

The exit code is 0 if every run reported, and 1 if any run crashed or hung.

## Before / after recipe (for agents)

1. Run `runs:5,bots:30,seconds:60,seed:1000` and note the `SUMMARY` mean and pooled rate.
2. Make the bot change.
3. Run the exact same command again and compare. A drop well beyond the stddev means the change helped.
4. Use `INCIDENT` and `TOP` lines to pick what to fix next. Add `replay` to watch the worst incidents.

## Watching

To watch stuck bots yourself, call `AdHocBotStuck()` from `RunDebugScenario()` in `AdHocDebugScenarios.cs`. It plays in real time (Space fast-forwards) and logs the report at the end.

When a bot gets stuck, the match pauses with the camera locked on it:
- **\\** (the usual debug unpause) unpauses so you can watch it.
- **]** moves on to the next bot that got stuck in the meantime and is still stuck, pausing on it. If there isn't one, it unlocks the camera and resumes.

Bots that get stuck while you're watching one wait in a queue rather than taking the camera. If what you see isn't really stuck, tune the thresholds in `BotStuckTracker.cs`.
