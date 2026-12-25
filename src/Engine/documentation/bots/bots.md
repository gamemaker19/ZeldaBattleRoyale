An overview of how bots (CPU players) work, and a starting point for the other bot docs. The code lives in `Royale2D/Bot/`.

## The big picture

A bot is a `Bot` attached to a `Character`. Every character has one, so a human can hand theirs over to it (F10 bot takeover). Each step, after the rest of the world has updated, `BotUpdater` runs the bots, and each one produces inputs that are read at the start of the next step, just like a human's.

Inputs are the only thing that leaves a bot. Online, only the bot input owner (the host) runs bot AI and sends the inputs, and replays play the recorded inputs back without running any AI. So bot state doesn't have to be deterministic, and bot code can be slow, async, threaded or random in ways world code can't. See the bot notes in `src/Engine/AGENTS.md`.

## Behavior nodes

Bots use a simplified take on a behavior tree: picking what to do is one flat priority list rather than a tree of selectors and sequences, and BNs nest by hand, with a parent running its child's `Update()` (see Composition below). A full behavior tree buys flexibility bots don't need: what a bot does is almost always one thing at a time (fight, loot a chest, flee the storm), chosen by "the most important thing that applies right now". A flat list says exactly that, keeps every priority visible in one place, and makes what a bot is doing one name to read in its debug text, story and replay tracks.

That could change if bots grow more advanced strategies later. A fuller, more nested behavior tree may earn its keep then, i.e. `CombatBN` as a sub-tree with its own sprawling set of subnodes for different fighting tactics.

A behavior node (BN, `BehaviorNode.cs`, one per file in `Bot/BehaviorNodes/`) is one of those things, like `ChestBN`, `CombatBN`, `EvadeStormBN` or `FarmBN`. A bot runs one BN at a time. Each update, the BN returns the held and pressed inputs for this frame, and sets its status to `Done` or `Aborted` when it's over. `OnEnter`/`OnExit` set up and release anything it holds (i.e. a chest it claimed), so other bots know what's taken.

Picking the BN replaces the tree's selector:

- **One priority list.** `Bot.GetBehaviorNode` is a single ordered if/else chain, highest priority first, i.e. combat near the top and chests near the bottom. Reprioritizing is moving a line, and the comments beside the entries say why each sits where it does. Each entry asks its BN's **eligibility** class (i.e. `ChestBNEligibility`, next to its BN) whether the BN applies, and if so for a ready-made BN with its route already found. That way a BN is only picked if it can actually be carried out: an unreachable chest fails its eligibility, and the bot falls through to the next thing instead of picking it and aborting. Eligibilities keep their own check cooldowns, since most checks pathfind and can't run every frame.
- **Always re-picking.** The world changes under the bot, i.e. an enemy shows up mid-chest run, so it keeps re-asking the list. Since eligibilities pathfind, the pick is async. The current BN keeps running meanwhile, so the bot never stands around waiting on a worker thread, and as soon as one pass finishes the next starts. A pass that returns the same kind of BN only replaces the current one if its `TiebreakPriority` is better by enough, so the bot doesn't throw away progress or flip-flop between near-equal options. i.e. combat only switches to a new target that's less than half as far away.
- **Expensive eligibility tiers.** The current BN's tier (`ExpensiveEligibilityTier`) skips checking itself and everything below it. Those checks couldn't win anyway, since they're lower priority, and re-checking the current BN would just replan what the bot is already doing, so skipping them saves most of the pathfinding a pass would do.
- **Urgent BNs.** Some behaviors can't wait for an async pass, which can take frames with pathfinding queued. The battle bus has to come first, since nothing else applies while the bot is riding it, and a dodge has to start now or the bot gets hit. So these (`GetUrgentBehaviorNode`) are cheap, synchronous checks that run every frame and switch in right away. A dodge is brief, so it pauses the current BN instead of ending it, and resumes it afterwards rather than replanning from scratch. `CanResume` checks it's still valid first, i.e. that the combat target didn't die or leave during the dodge.
- **Composition.** There are no composite nodes. Most behaviors are "walk somewhere, then do something", which arguably reads better as a few lines of code in one BN (at least at the code's current level of complexity), with direct access to its own state, than as a tree of generic nodes. A BN that needs another behavior creates it as a child, calls its `Update()` and returns (or adds to) its inputs, and reads its `status` to decide what's next. So each parent is its own small, hand-written sequence:
  - Most BNs walk with a `MoveBN` child (combat and item collecting through their targeter's), so path following and its unsticking logic live in one place.
  - `ChestBN` runs a `MoveBN` to the chest, then an `OpenChestBN`.
  - `FieldItemTripBN` runs a `MoveBN` to the item, then hands off to a `CollectItemBN`, which can itself run a `MoveBN` or a `DropItemBN` to free a slot.
  - Side tasks: `CombatBN` runs a `RevealBushHiderBN`, and `GetMasterSwordBN` a `DropItemBN`.

  Children are invisible to the bot: they're never picked or checked by an eligibility, and preempting the parent replaces the whole stack. Nesting is usually two levels, at most three. Below `MoveBN`, path legs are `GridCoordsPathData`, not BNs.
- **Reflexes.** Some actions are opportunities, not plans: taking a shot that happens to line up, rolling into a tree on the way, swatting a bee. Making them BNs would mean dropping the current plan for a single press. So `Bot/Reflexes/` are one frame presses layered over whatever the BN is doing. They run after the BN in priority order, and only the first that fires adds its presses, so two reflexes never mix conflicting inputs.

To add a behavior: write the BN and its eligibility, then add one line to `GetBehaviorNode` at the right priority (with a tier, if its check is expensive).

To test one behavior in isolation, `Debug.forceBehaviorNode` (or the training mode's forced behavior) makes every bot pick only that BN, still through its eligibility, so higher priority BNs don't preempt it. Urgent BNs still run first. `MoveTo` with `forceMoveToTarget` walks bots to a set spot. To force a new BN, add it to `ForceBehaviorNode` and `GetForcedBehaviorNodeAsync`.

## Pathfinding

Pathfinding is two levels: a nav mesh of hand-placed nodes for getting across the map, and A\* over the tile grid for the local terrain in between. Long trips plan over the nodes, and tiles only come into play near the bot.

Why two levels: bots could pathfind anywhere with tile A\* alone, but its cost grows with the area it has to search, so crossing a map that way is far too slow, let alone for ~99 bots. A sparse nav mesh is cheap to search instead: like guidelights in the dark, its nodes steer a bot across the map in a general course. Tile A\* then only handles what's close: getting onto and off the nav mesh, short trips, and reacting to what the map can't know ahead of time (the storm, hazards, danger, a blocked path). Links don't have to be clear of obstacles, since the tile paths between nodes route around them. The map maker's side of this, and how to place nodes well, is in the editor's Bot Nav Mesh guide (`docs/editor/mapmaking/nav_mesh.html`).

- **Nav mesh.** Map makers place nav nodes and links between them in the map editor (manual travel nodes, plus generated ones at entrances, chests, fairy fountains and whirlpools). The export works out a tile path along every link and saves it in `navmesh.json`, failing the export if a link has none. At runtime (`World/NavMesh.cs`), a bot finds the node nearest it, runs A\* over the node graph, then walks each link's precomputed tile path (`GridCoordsPathData`, walked by `MoveBN`).
- **Live tile A\*.** `TilePathfinder` (`src/Pathfinding`, shared with the map editor so the exporter's paths follow the same rules) runs A\* over the tile grid. It's used for the legs on and off the nav mesh, repaths (i.e. no progress, a blocked precomputed path, a ledge it couldn't jump), short trips like combat and item pickups, and smart bots' shortcuts. Costs steer it away from the storm, hazards like spikes and cacti, and danger (`DangerPathfindingCostMultiplier`).

**Perf.** Live A\* over tiles is by far the most expensive thing bots do, and with ~99 bots it adds up fast. To keep it bounded:

- Every search has a visited tile cap (the `...MaxVisitedTiles` constants at the top of `Bot.cs`, mostly 2048), and gives up past it.
- Most travel follows the precomputed nav link paths instead of searching (`Bot.UseNavMeshTilePaths`).
- Only smart bots look for shortcuts off the nav mesh; dumb bots follow their node path strictly.
- Eligibilities check on cooldowns, and the tier system skips re-checks.
- Search state comes from a pool of no-alloc caches (`PathfinderNoAllocObjectPool`).

The cost of fewer nodes or lower caps is bots getting stuck, which puts the burden on the map maker, so caps are a tradeoff.

**Why multithreaded.** Even bounded, a busy frame can have many searches at once, and running them on the main thread would hitch it. Since bot results only ever reach the game as inputs, it doesn't matter when they arrive, so queries run on worker threads (`ThreadedBotWorkScheduler`, through `BotPathfindingQueries`) and the bot keeps acting on its current BN and path meanwhile. Smart bots' queries go in a high priority queue. The thread count is the Bot Pathfinding Threads option (Single runs everything inline through `ImmediateBotWorkScheduler`, as does `Debug.singleThreadedPathfinding`). The catch: anything a query reads, like its tile pathable and cost callbacks, runs off the main thread and must be thread safe, see [thread_safety.md](../thread_safety.md). It also means bot results vary run to run, even with the same seed.

## Combat

Only smart bots fight. They go for the closest enemy on screen they can reach, holders of legendary items first. Every attack bots know (the sword, item weapons, even a lifted bush) is described once, in `BotWeapons.cs`, with what it costs and when it's worth using. Its hit area comes from the attack's own sprite and projectile data, so bots stay accurate when those change. Each frame the bot checks every weapon it can use against its target: if one would hit, it attacks, if a short step would line one up, it steps, and otherwise it walks at the target. On top of that come a few tactics, like charging spins, staying out of melee against a stronger sword, and breaking stalemates between two bots stalling each other.

"Armed" means the bot has something that does damage right now. A stun or a shield alone doesn't count. Much more than combat goes by it, i.e. dumb bots stop opening chests once armed. An unarmed smart bot that lifts a bush or pot with an enemy around counts as armed for a few seconds, to throw it at them.

Outside of fights, reflexes take shots that happen to line up, put up protection after being hit, and dodge projectiles. Every attack shares one cooldown, which is most of what difficulty tunes.

## Inventory management

Bots fill their slots by a few rules (the full spec is the comment at the top of `BotInventoryManager.cs`):

- **Reserved slots.** One slot is kept for a melee weapon and one for a piece of heart. Bots go out of their way to fill them and never drop what's in them, except to swap the melee weapon for a better one.
- **Values.** Every item bots use has a value, and they leave alone anything without one. An upgrade (i.e. a better sword, bow or glove) replaces the lower tier, and copies of what the bot already has only go in spare slots.
- **Full inventory.** A bot drops its least valuable item for a more valuable one nearby. Otherwise it picks up anything into spare slots, however low its value.
- **Using things up.** Potions get drunk and bottled fish eaten when the bot runs low. Heart pieces are mostly kept, and eaten to deny them to a master sword user coming for the bot, or when low with nothing else to heal with. Eating either takes a short hold that any hit interrupts, so bots only start with no enemy close, and hold off on attacking until it's done.

Only smart bots pick up items they come across. They break off a fight for a valuable item they can reach before their target can, and farm grass, bushes and trees for drops when low on health, magic or arrows. Dumb bots open chests until they're armed, and otherwise only go for items placed in the map and legendary drops.

## Smart and dumb bots, and the frame budget

Running every bot at full quality would be too slow, and too deadly: smart bots everywhere would wipe the match out in minutes. So each step, `BotPrioritizer` ranks the bots and makes a handful of them **smart**, and the rest **dumb**. Smart bots are perf intensive: they fight, take shortcuts and run the expensive behaviors, all of which pathfind a lot. Dumb bots are perf friendly: they mostly follow precomputed nav mesh paths and hold position when there's nothing to do. The prioritizer's goals:

- **Quality where it's seen.** The bots closest to a human come first, then the best equipped. Smart bots fight, pick up field items, roam and take shortcuts. Dumb bots don't fight, skip chests once armed, and hold position unless the storm is coming for them.
- **Perf.** Only smart bots get the expensive behaviors, and priority orders who gets updated and pathfound first.
- **Pacing.** It avoids under and overpopulation for each storm circle. Underpopulated, only bots near a human can be smart, so far off ones don't kill each other off screen. Overpopulated, armed smart bots roam to thin the field.
- **Stability.** Hysteresis on rank and range, and a minimum time between changes, so bots near a cutoff don't flip back and forth. Legendary item holders, rushers and Gladiator bots are always smart.

The full rules are in the spec comment in `BotPrioritizer.cs`. Smartness is separate from difficulty (`BotDifficulties`), which tunes attack cooldowns and how often bots dodge, charge spins, dash attack and so on.

Three more pieces keep bots inside the frame:

- `BotUpdater` runs bots last in the step, smart ones first by priority, then dumb ones longest skipped first. Bots that don't fit in the step's time left are **skipped**: they keep holding their last directions but press nothing new. No bot skips more than 4 steps in a row.
- `BotGovernor` sizes the smart bot count (10 at the start, at least 4, no cap) to what the machine keeps up with, from how many bots got skipped and how long smart bots' pathfinding waits for a worker. It cuts fast and grows slowly.
- Bot timers run on bot time (`Bot.updateFrame`), which only advances when the bot updates, so a skipped bot resumes its cooldowns where it left off.

The Bot Throttling option (on by default) can be turned off to disable both: no bot is skipped, and the smart count stays at its starting value.

Tests, stuck runs and fast forward set `unbudgetedBots`, which skips none and keeps the starting smart count, so results don't depend on the machine.

## Things that look like bot issues, but are not

- **Dumb bots standing still.** Dumb bots hold position (`HoldPositionBN`) when they're safe from the storm and have nothing to do, i.e. they're armed (so they skip chests) or no chests are left. You mostly see them in replays and spectating, since the bots near you are usually smart unless the area is very busy. So a bot standing still on screen as you play isn't out of the realm of possibility, but it may be worth checking the bot debug text if they're smart or not, and more details.
- **Bots jittering, or stopping and going.** If the bot debug text shows SKIPPED, with the throttled icon over the bot, it's the frame budget: skipped steps hold the last directions with no corrections, so bots overshoot and correct. Throttling, not AI. Check the frame times before the bots.
- **Bots ignoring you, or walking past items.** Dumb bots never fight or pick up field items (except the ones placed in the map and legendary drops). The bot debug text shows smart/dumb.
- **A bot dropping a fight and walking off.** It likely just turned dumb: its rank fell past the cutoff, it went out of range of every human while the match was underpopulated, or `BotGovernor` cut the smart count under load.

## Common bot stuck issues

- **Check the map data first.** Many stuck spots are broken tiles, i.e. ledge tiles that don't drop where they look like they do, or solid tiles with no tags in a cliff face. OOT's tiles in particular come from a hand-drawn map. Look at the tiles at the spot before changing bots.
- **Hazards and the storm can run A\* past its visited tile cap.** Every tile near a hazard or in the storm costs more, which gives A\* that much more room to search around the path before it reaches the end. Hazards arranged poorly (i.e. spikes lining a long corridor) can run a search past 2048 visited tiles, so it finds nothing and the bot stands there. Live path updates already retry without hazard costs, and walk the precomputed path through the storm, but other searches don't, so it can still happen.
- **Too few nav nodes.** The bot has to find a node within its visited tile cap of where it stands. In a big area with no nodes nearby (or none reachable from where it ended up, i.e. after a ledge drop), it can't plan any trip. Add nodes in the map editor.
- **Flip-flopping between two BNs.** Two eligibilities whose conditions disagree, i.e. one sends the bot toward a target in a spot the other then pulls it out of. The story's BN switches show it, as do the stuck harness's `INCIDENT` lines. The fix usually goes in one eligibility's conditions.

## Other bot docs

- [bot_debugging.md](bot_debugging.md): bot stories, overlays, dev console commands, replay bot info, stuck detection, and the bot-only gameplay leeway list.
- [bot_stuck_runs.txt](bot_stuck_runs.txt): past bot stuck runs, kept as baselines to compare new runs against.
- [agentic_loops.md](../agentic_loops.md): the automated bot workflows, under Bots & emergent behavior tests, Bot stuck analysis and Bot death review.
- `Royale2D/Debugging/BotStuck/readme.md`, `Royale2D/Debugging/BotDeaths/readme.md` and `Royale2D/Debugging/TestScenarios/readme.md`: details of those harnesses.
- The **BOT PRIORITIZER SPEC** comment at the top of `Royale2D/Bot/BotPrioritizer.cs`: the full smart/dumb and priority rules.
- The bot notes in `src/Engine/AGENTS.md`: bots are only synced through their inputs, bot time vs world time, and never storing `isSmart`.
- [thread_safety.md](../thread_safety.md): what code running in pathfinding queries has to watch out for.
