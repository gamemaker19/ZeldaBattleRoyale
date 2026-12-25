Tools for seeing what bots are doing and why. For automated workflows built on these (i.e. measuring how often bots get stuck), see [agentic_loops.md](../agentic_loops.md), in particular [Bot stuck analysis](../agentic_loops.md#bot-stuck-analysis). For how bots work, see [bots.md](bots.md).

Most of this lives in `Debug` (`Debugging/DebugBots.cs`), so it needs a Debug build with `ignoreDebugInDebug` off (set at the top of `RunDebugScenario()` in `AdHocDebugScenarios.cs`). Set flags in `RunDebugScenario()`, or toggle them at runtime with the dev console commands below. `TemplateMidBotVisibility()` and `TemplateMaxBotVisibility()` turn on a bundle of them at once.

## Bot stories

A bot story is one character's bot history, kept in memory (`Bot/BotStory.cs`): every `bot.BotLog(...)` line plus every pathfinding query it made, in frame order, each prefixed with `[Frame N]`. Every character has one, so takeover bots do too.

- **Off by default.** Turn on with `logBotStories` or the `bl` console command. Debug builds only; in release `BotLog` never formats its message, so log calls are free to leave in.
- **Writing log lines:** `bot.BotLog($"...")` from the main thread. The message is an interpolated string handler, so nothing is formatted or allocated when stories are off.
- **Pathfinding detail:** `botStoryPathfinding` (`blp full|summary|none`). `Full` logs a summary line plus the first 100 visited nodes of each query; the visited lists are ~80% of a story's size. `Summary` keeps just the summary line, and `None` logs no queries.
- **Size cap:** each story keeps its latest 256K-512K characters: once over 512K, it drops the oldest half. A busy bot fills that in roughly 40s-2min on `Full`, or 4-9min on `Summary`, so prefer `Summary` when you need a longer history.
- **Stuck incidents:** when a `BotStuckTracker` is running, its `[BotStuck] INCIDENT/RESUMED/ENDED` lines are logged into the stuck bot's story too.
- **Getting them out:** stories are only written to disk alongside a saved replay, into a `<replay name>_botstories` folder next to the `.bin` (`bot_story_<player>.txt` per character), including the auto saved `lastreplay`. They're a snapshot at save time, so anything already trimmed is gone. With exactly one character in the world, entries are also echoed live to the console.
- **Break on log:** `bbl` toggles a debugger break on the next `BotLog` of the spectated bot, or else the bot nearest your character. `bbl` again turns it off.

## Overlays

- **Bot debug text** (`botDebugTextMode`, `btn`/`bts`/`bta` for none/spectated/all): over each bot, its id, smart/dumb, difficulty, SUSPENDED/SKIPPED and current behavior node. A skipped bot also gets a throttled icon (`bot_throttled`) drawn over it. Both stay up for half a second after the last skip, since a skipped bot usually updates the very next step.
- **Paths and nav mesh** (`showBotGridCoordsPath` + `showNavMesh`, F4 with debug world hotkeys): the bots' current grid paths. Needs `singleThreadedPathfinding`, since otherwise a worker thread can change a path while it's drawn (it logs a warning and draws nothing).
- **Hit zones** (`showBotHitZones`, `bz`): where the spectated bot's preferred weapon would hit, drawn as the positions a target would have to be at.
- **Spectate filter** (`sfs`/`sfd`/`sfa`): limits next/prev spectate cycling to smart bots, dumb bots, or all.

## Controlling bots

- **Behavior:** `forceBehaviorNode` makes every bot run one behavior (i.e. `Combat`, `EvadeStorm`, `MoveTo` with `forceMoveToTarget`). `forcedBotHeldInputs` makes specific bots skip their behavior and just hold inputs.
- **Mode and difficulty:** `forceDumbBots`, `forceSmartBots`, `forcedSmartBotCount`, `forceBotDifficulty`, `forceBotDodgeChancePercent`, `forceBotSpinChargeChancePercent`.
- **Updates:** `botUpdatesDisabled` (End with debug world hotkeys) freezes CPU bots' AI, while a takeover bot still plays. `unbudgetedBots` gives every bot its full update every frame, ignoring the frame budget (always on for tests, stuck runs and fast forward).
- **World:** `mockStormCenterPos` replaces the storm center bots path toward. `cpuCount` sets the bot count, and `cpuAttack` makes idle bots press attack once a second. The `chests` command opens every chest (offline only).

## Bot info in replays

Replays never run bot AI. They replay the inputs the bots produced, so bot state is only shown through debug tracks recorded during the match (`Replays/ReplayDebugData.cs`). Every non-replay match records them, release builds included. Per bot, only changes are stored:

- `behaviorNode`: the behavior node's class name
- `botSmart`, `botDifficulty`
- `botSuspended`, `botSkipped`: whether the bot was suspended or skipped an update for perf

The **Bot Info** option (Options menu, `Options.showBotDebugText`, works in release) shows the bot debug text over every bot in any match, and in replays reads it from these tracks. For anything beyond these tracks, save the replay with bot stories on and read the `_botstories` folder next to it, matching story frames to replay frames.

To add a track, add a name to `ReplayDebugTrackNames` and record it from `Bot` (only changes are stored, so per-frame calls are cheap). Bot state doesn't have to be deterministic (see the bot notes in `src/Engine/AGENTS.md`), which is why it's recorded rather than recomputed.

## Stuck detection

`Debugging/BotStuck/` measures how often bots get stuck in a real offline match: wall running, idling, no behavior, or zoochosis (moving but revisiting the same few cells). Run it automated with `ROYALE2D_BOT_STUCK` (see [Bot stuck analysis](../agentic_loops.md#bot-stuck-analysis)), or call `AdHocBotStuck()` to watch it in real time, pausing on each stuck bot. Thresholds and details are in `Debugging/BotStuck/readme.md`.

Bots also unstick themselves from diagonals while following a path (`MoveBN`): after holding a diagonal with no movement for 6 frames, they hold each direction alone in turn to slide free (i.e. off a slope hit head-on), before the 60 frame no progress repath. Each step is logged to the bot story ("Stuck on a diagonal…", "Unstuck a diagonal…" or "…both were blocked").

## Bot-only gameplay leeway (ongoing investigations)

Some recurring bot problems are worked around by making game checks more lenient for bots rather than with more bot logic. These are hacks, not fixes: the underlying cause is still open, and bots play by slightly different rules than humans. They all check `Character.IsBotOrTakeover()`, so a human under bot takeover (F10) gets them too, which matters when testing with takeover. Search for `IsBotOrTakeover()` to find them, and keep this list in sync when adding or removing one.

- **Ledges** (`CharMoveStrategy.UpdateBotLedgePush`, `CanUseLedge`): bots sometimes take very long to jump down ledges.
  - Bots keep their 30-frame push through gaps of up to 10 frames (no contact, or a state that can't ledge jump). They also count it across any tile of the same ledge (same layer and direction), so sliding along a ledge, including stepping along a diagonal ledge's staircase of tiles, doesn't restart the timer. For humans, any gap or tile change restarts it.
  - On the other hand, bots only count a ledge they overlap along its edge by at least 2px, so grazing a corner doesn't start a push.
  - Suspected causes, per the code comment: zero-input frames while a repath is pending, diagonal steering sliding along the ledge, soft collision with other bots, attack states, and online predicted-position jitter.
  - Tainted ledges: a ledge tile gets tainted for the section when a jump from it fails after a full push (by anyone), or as soon as a bot touches or grazes it from its high side, whichever way it's moving, if it drops there but the landing is blocked (`TaintUnjumpableTouchedLedges`). Bots stop pathing through tainted ledges (`Bot.CanUseLedgeTileForPathfinding`) and treat them as walls, nudging off them instead of pushing to jump. Humans are unaffected. Many broken ledges are bad map data, so check the tiles first.
- **Lifting tile clumps** (`PotentialAction.BotTileClumpCenterOffsetLeeway`, 8px): bots can lift a bush, rock, etc. from up to half the clump plus 8px off its center, so a path that lines them up on a bush's edge still lifts it. Too high a value lifts at unbelievable angles, but lowering it made bots waltz back and forth beside bushes, which still needs investigating.
- **Doors** (`Character.GetDoorOpenMaxDistFromCenter`): bots can be off center by half the door's width or height plus 4px, measured across their approach. Human players get 8px of horizontal leeway when facing up or down and 4px of vertical leeway when facing left or right.
- **Picking up field items** (`CollectFieldItemPA`):
  - Bots pick up an item they're standing on (within `BotFieldItemOverlapLeeway`, 8px) whichever way they face. They walk to the item's center, which can leave it under or just behind them.
  - Bots also ignore items they tossed themselves for a short while, so they don't pick them right back up.
- **Master Sword** (`MasterSwordPedestal.IsInPullRange`): bots always use the facing-down pull range whatever their facing, so approaching from below doesn't make them flip-flop.
- **Beds** (`SleepState`): bots never get into beds, but a takeover bot can start in one (the human was sleeping). It hops out on any side, since it has no idea how to get out.

Features bots are excluded from entirely, rather than given leeway: hiding in bushes (`BushHideState.CanHideIn`) and getting into beds (`PotentialAction` bed priority).

## Tips

- Cross-check a replay with its corresponding bot story folder to quickly identify issues.
- After an attempted fix, you can watch the same replay to see if the bot(s) that got stuck, no longer get stuck. Just expect a desync message if it worked or changed their behavior otherwise
  - This only tests changes to game rules (movement, collision, bot leeway), since replays play back the bots' recorded inputs instead of running their AI. Past the desync, those inputs no longer match the situation. For bot logic changes, rerunning the same seed is an option, but an unreliable one: bot AI doesn't have to be deterministic (it can use unseeded randomness), and with multithreaded pathfinding on, results arrive after a varying number of frames, so the match can play out differently from the first frames on. Don't count on the same incident happening again, and compare stuck rates over several runs instead.
  - Another way to verify your fix is to try to quick-start into a location/situation the bot would have triggered it (see if it repros before the fix and if it doesn't after). This won't always work or be easy if the setup is extremely specific.
- Use an ai agent to help automate investigations. Point it at replays/bot stories saved on disk, or tell it to look at them after doing an agentic loop to test bot stuckness. (I found that a first manual pass at watching the replay can be helpful to get a grounding on what the basic situation is, that you can provide to the agent as context)
  - After a stuck run, have the agent fill in `AdHocTestReplay()` in `AdHocDebugScenarios.cs` with one `TemplateTestReplay(replayName, botName)` line per stuck bot, grouped under a comment per run, each with its replay start time (m:ss) and what was flagged (or your read on it, once you've watched it). The optional second argument spectates that bot as soon as the replay starts (a CPU's number like "10" is enough), so validating each incident is uncommenting one line and running. Replace the list wholesale for each new batch of runs, since replays recorded before a game rule change desync quickly.