# Performance

An overview of where the game's frame time goes, the techniques already in place, and the ones to follow in new code.

There are two frame rates to keep apart. The simulation (world steps) must always run at 60 per second with ~99 characters on lower-end machines, since netcode lockstep and gameplay timing depend on it, so the main thread's per-step budget is tight. Rendering can drop to 30 fps if the player turns on the "Render FPS" option (`Options.renderAt30Fps`), which runs two sim steps per rendered frame. So on a struggling machine, rendering cost can be traded away, but sim cost can't.

Overall, this project accounts for performance on low-end devices, instead of ignoring them. This is a pixel art game based off SNES graphics, so the expectations might be higher. Old machines across less affluent regions may be expected to still run it ok.

## CPU (general)

**Collision grid.** Actor vs actor collision doesn't check every pair. Each world section has a `ColliderGrid` (Collision/ColliderGrid.cs) that buckets every collider into 48px cells by its bounding rect. A collision query only looks at the colliders in the cells its rect overlaps, so cost scales with how crowded an area is, not with how many actors are in the section. A collider spanning several cells is deduplicated with a per-query stamp rather than a `Contains` check, which used to be quadratic in a crowded cell.

- The grid uses a `Dictionary` of `List`s rather than a `HashSet`, since `HashSet` iteration order isn't netcode safe. Keep this in mind for any new spatial structure in world code (see netcode/netcode_safety.md).
- A collider's cells are cached on it (`ColliderComponent.gridCoords`), so removing it before re-inserting on a move doesn't rescan the grid.

**Avoiding pairwise checks.** On top of the grid, some cases skip or cap pairwise work entirely, mostly for things that pile up in the same few grid cells:

- Field items (dropped items, rupees, etc) don't check their own actor collisions at all (`disableActorCollisionChecks`). Characters and other actors still find them.
- Field item wall vs wall overlaps stop after `maxFieldItemWallCollisions`, since a big pile of dropped items otherwise had every item check every other item in the pile each frame.
- Character vs character collisions are capped per query (`ActorColliderInstance.CheckActorCollision`), so a dense crowd doesn't blow up.
- Allied character wall collisions and allied damager collisions are dropped early.

**Tile collision** needs no broadphase: a collider's rect maps straight onto the section's tile grid, so only the tiles under it are checked.

When adding a new kind of actor that can exist in large numbers, think about whether it needs to check collisions itself, or only be found by others, and cap or skip its pairwise work the same way.

**The simulation stays on one thread, and stays netcode safe.** The world update must come out identical on every client (see netcode/netcode_safety.md), so it runs on the main thread only. Bot AI is the exception, since bots only affect the game through their inputs. A speedup inside the world update has to keep it deterministic: no multithreading it, no iterating a `HashSet` or anything else whose order can differ between machines, no floating point gameplay math (fixed point and the netcode safe lookup tables instead), and no caching anything that can differ per machine. Speedups that can't meet that belong in rendering or bot AI instead.

## Graphics (general)

The game is 2D on SFML, rendering at 256x224, or the window's native resolution in high fidelity mode. This was the  resolution of the original SNES game. Draw calls are the main graphics cost, so the goal is fewer of them and nothing wasted on what's off screen.

- **Tile layers as one vertex array.** `TileLayerRenderer` (World/TileLayerRenderer.cs) builds one quad per visible, non-transparent tile into a single reused `Vertex[]`, textured from the map's tileset atlas, and draws the whole layer in one call. Only tiles inside the camera rect are built. This replaced an earlier approach that drew each map layer as a big pre-rendered image.
- **Deferred, z-sorted draw queue.** Game and UI code don't draw directly. They queue `DrawableWrapper`s on the `Drawer` (Rendering/Drawer.cs), which sorts them by z index once in `PostRender` (with a no-alloc sort) and then draws them in order.
- **Culling on the way in.** Every sprite, shape and line is checked against the current view as it's queued, and anything off screen is dropped before it costs a draw call. The check for sprites uses a bounding circle around the pivot, so it stays correct under rotation without trig. Raw `Drawable` draws aren't culled, so callers of those (and loops over many objects) should use `Drawer.GetScreenRect()` to skip off-screen work themselves.
- **No per-draw allocations.** The drawer reuses one sprite batch vertex array and one shared SFML `RectangleShape`, `CircleShape`, `ConvexShape` and line vertex array for every draw, rather than creating SFML objects per call. Do the same in new rendering code.
- **Atlases.** Sprites come from packed spritesheets and tiles from a single atlas per map, so drawing doesn't swap between many small textures.
- **Sprite batching.** After the z sort, sprites that end up next to each other with the same texture and shader instance are built into one shared quad vertex array and drawn in one call (`Drawer.FlushSpriteBatch`). The draw order never changes, so anything in between (a sprite from another texture, a shape, a raw `Drawable`) starts a new batch. Most world sprites (items, projectiles, particles, shadows) share the packaged spritesheet, so they batch well. Characters mostly don't, since each skin is its own texture. To batch more, keep new sprites in an existing spritesheet rather than a texture of their own, and reuse a shader instance where the uniforms are the same.

**Weak GPUs.** On integrated graphics and old drivers, the GPU itself can be the bottleneck, not draw calls:
- **Fill rate.** High fidelity mode draws straight to the window at its native resolution rather than 256x224 scaled up, so it costs far more pixels per frame. Turning it off made no visible difference on the machines it's been tried on, since this game's scenes are cheap to fill, but it may on weak or integrated GPUs with a large window or a high resolution screen, so it's one of the options the System Requirements page suggests.
- **Shaders.** Each shaded draw costs GPU time (and breaks batching), which is why there's a Disable Shaders option. Keep shaders cheap, and only shade what needs it.
- **Texture sizes.** Some older GPUs can't create a texture over 2048 pixels on a side, and some pad every texture up to a power of two in each dimension (a 1023x147 skin becomes 1024x256, a 1025 wide one 2048). Keep spritesheets and atlases within 2048 per side, ideally a bit under a power of two. The sprite export packs frames into 1024x1024 `packaged` sheets, adding sheets as needed, so a packed sprite can't break this. Only sheets listed in the sprite workspace's `spritesheetsToNotPack` ship as is, so keep those small. i.e. `quake_lightning` used to ship whole at 3328x2240 (about 30 MB of GPU memory, and unloadable on 2048 GPUs) for 37 full screen frames that are mostly empty. Its frames are now trimmed to what they draw (with offsets adjusted so nothing moves) and packed like everything else, about 18% of the original pixels.

## Loading

Match start is the place to load. Map assets, skins (`Assets.LoadMatchSkins`), minimaps and tile data all load on the main thread as the world is created, while the screen is black. Anything first loaded mid-match freezes the game for as long as it takes, a visible hitch (online, everyone's game waits on the slowest player). So load what a match needs up front, the way `Assets.LoadMapAssets` and `Assets.LoadMatchSkins` do, and only load lazily as a fallback, like `Skin.texture` for a skin nobody was expected to use.

Starting a match has a deliberate delay (`Match.StartDelaySeconds`, 2 seconds outside debug builds) so the transition feels like LTTP loading a game rather than a jarring cut. The world is created early in that delay (`Match.pendingWorldHost`), after a short black screen, so its loading counts toward the delay instead of being added on top of it. It's only updated and drawn once the delay is over. Loading only lengthens the wait if it takes longer than the delay itself.

## Bots and pathfinding

- **Pathfinding is by far the most expensive part of bots**, so it runs off the main thread by default, on worker threads (`ThreadedBotWorkScheduler`, Bot/Pathfinding/ThreadedBotWorkScheduler.cs). Smart bots' pathfinding goes in a high priority queue ahead of everyone else's. Anything a pathfinding query touches must be thread safe (see thread_safety.md). Pathfinding is also allowed a modest allocation budget for the sake of thread safety (see allocations.md).
- **On the main thread, bot AI itself is cheap.** Running every bot's `Update()` is about 1 ms or less for 100 bots (on a decent CPU). The real main thread cost is indirect: bot inputs make characters move, fight, swing, shoot and throw, and the physics, collision and gameplay code doing that work is what adds up. Smart bots do much more of it than dumb ones, so the number of smart bots is effectively the main thread knob.
- **"Smart" vs "dumb" bots.** Only a handful of bots, the ones near human players and then the best equipped, are "smart" and get the expensive, higher quality behaviors (combat, item collecting, path shortcuts). Everyone else runs a cheaper "best effort" set of behaviors. This allows even 100 bot matches to run smoothly, at the cost of weak bot AI off-screen. `BotGovernor` sizes the smart bot count to what the machine keeps up with, and `BotUpdater` skips bots that don't fit in the frame's remaining time (smart bots go first, and no bot skips more than a few steps in a row). The full rules, including why this also matters for match pacing, are in the spec at the top of [Bot/BotPrioritizer.cs](../Royale2D/Bot/BotPrioritizer.cs).

## Bundle size

Release builds are self-contained and trimmed: the build scripts (src/Engine/build) remove the unused parts of the bundled .NET runtime, which takes the engine download from about 31 MB to 9.5 MB zipped (and the relay server from about 29 MB to 7 MB). The game's own assemblies are kept whole so reflection over game types still works, and the build fails on any new trim warning. See Build in the [engine readme](../readme.md) for details, and [dependencies.md](../../../documentation/dependencies.md) for what trimming means when adding or updating a dependency.

Assets are the bigger share of the download now. The top offenders are skins (assets/skins, about 23 MB) and music (assets/music, about 27 MB). Check what a new batch of assets adds to the zipped build.

## Replay size

Replays (Replays/ReplayData.cs) only store each player's input bits per frame, plus chat, state hashes for desync detection and the match setup, and are re-simulated on playback, so they stay small next to recording world state. Bots are recorded the same way, by their inputs. A few things keep them down:

- Trailing frames where nobody pressed anything are trimmed, and everything past the leave option showing is cut off (except up to a desync, kept for debugging).
- Debug tracks (`ReplayDebugTrack`, i.e. a bot's behavior node) only store changes, and repeated strings are stored once in `debugStrings` and referenced by index.

The file is compressed with Deflate (`ReplayFiles.SaveToFile`). Inputs repeat a lot frame to frame (held directions, idle or eliminated players), so replays come out 30-50x smaller, i.e. a 99 bot match that was 5 MB is about 120 KB, and a long match costs little more than a short one. This is why per frame data isn't stored sparsely or run length encoded by hand: compression already catches the repetition. Data that doesn't repeat (i.e. per frame hashes or positions) still adds up, so prefer storing changes.

## Allocating memory

Avoid allocating in hot paths (per frame, big loops), since the GC pauses it eventually triggers cause stutters, especially on lower-end machines. Weigh the complexity against the win. See [allocations.md](allocations.md) for the patterns and budgets.

## Memory leaks and cleanup

Leaks don't show up in a single match, only across many, so they're easy to miss in testing and hurt players who keep the game open for hours.

**Dispose native resources.** SFML objects wrap native memory the GC doesn't see, and some hold more than memory: textures and render textures hold GPU memory, and each `Sound` and `Music` holds one of OpenAL's limited sources (`Music` also keeps its file open and streams it on its own thread). Any SFML object (`Texture`, `RenderTexture`, `Image`, `Shader`, `SoundBuffer`, `Sound`, `Music`, `Font`, SFML's `Sprite` and shapes) that's created repeatedly should be disposed when it's replaced or no longer used. This isn't about stutters (allocating causes those, see Allocating memory) but about when those resources are given back: a forgotten one keeps them until the GC finalizes it, and since the engine rarely allocates, collections of long lived objects are rare, so leaked ones can pile up for a long time. The cost is creeping memory and GPU memory, and once OpenAL runs out of sources, new sounds silently failing to play. Ones created once and kept for the whole session (i.e. `Assets`' sounds, the `Drawer`'s shared shapes) don't need it.
- i.e. `SoundManager` disposes each `Sound` when it's removed from its pool or everything stops, and `MusicManager` disposes the old `Music` whenever the music changes
- Short lived ones: `using`, i.e. `using Image image = texture.CopyToImage();`
- Long lived ones: dispose them where whatever owns them is torn down, in one place, i.e. `Assets.UnloadMapAssets` (map textures), `TextureManager.Cleanup` (a world's render textures, on leaving a match) and `Skin.Unload` (skins a new match doesn't use, see `Assets.LoadMatchSkins`)
- Never dispose something that may still be drawn. A texture referenced by a queued draw, a sprite or a world that's still around must outlive them
- The debug GPU memory report (V) estimates every texture's size, and is the quickest way to see whether textures pile up across matches

**Be wary of long lived containers.** A list or dictionary that outlives a match, whether a cache, pool, registry or gameplay container, keeps everything in it alive, and everything those reference in turn. Static ones, and ones on a static singleton (`Assets`, `Options`, `Game`), deserve extra scrutiny:
- **What does each entry reference?** One reference to an actor, section or world keeps that whole match alive, tiles, characters and all. Clear references to match objects when an object goes back into a pool or cache.
- **Is it bounded?** A cache keyed by something open ended (player names, positions, frame numbers) grows forever. Key caches by a small, fixed set (sprite names, item types), or clear them at a natural point, like leaving a match.
- **Pools only ever grow.** A pool keeps as many objects as were ever in use at once, so one huge burst sizes it for the rest of the session. Clear or trim pools between matches. `List.Clear()` also keeps the list's capacity, so a list that once held 100k items stays that big. Recreate it or call `TrimExcess()` after a spike, if it's long lived.
- **Anything holding match objects belongs to the world or match, never static.** It then goes away with the match, so the GC cleans up the container and everything it references with no extra code, and nothing can leak into the next match. i.e. `World.particlePool` reuses finished particles within a match. It used to be static, where pooled particles kept their last host actor, and through it the previous match's whole world, alive. Reach for a static container only when the data really spans matches and holds no match objects (assets, options, caches keyed by sprite name).
- Static events and callbacks are containers too: a subscriber that never unsubscribes stays alive.
- **A short lived owner doesn't make a container exempt.** A list on a world, section or actor goes away with it, but within its lifetime stale entries still cost something every time it's iterated or searched, so a list that only ever grows gets slower all match. Remove entries as soon as they're dead. i.e. `ColliderGrid` takes a collider out of its cells as soon as it moves away from them or its actor leaves the section (`WorldSection.RemoveActor`), so a query only ever sees live colliders. It deliberately keeps a cell's list once it's empty, so the next actor there doesn't allocate a new one, which is fine since that's bounded (one per cell) and queries only look up the cells they overlap, so empty ones cost nothing.

**Stop threads and background work with their owner.** A thread, a queued task or a pending `await` is a resource too: it keeps running, and keeps alive everything it references, until it ends. Anything that starts one should stop it in the same teardown path that cleans up the rest of the owner:
- A world's pathfinding workers are stopped when leaving a match (`ThreadedBotWorkScheduler.Stop`, from `Match.Leave`, which also covers a world still waiting out the start delay). Stopping drops queued queries that haven't started, and returns their borrowed pathfinding caches to the pool, since otherwise they'd stay marked in use forever.
- Make new threads background threads (`IsBackground = true`), like the pathfinding workers and the relay's TCP threads, so a missed stop can never keep the game or server from exiting. That's a safety net, not the cleanup.
- Work already running when its owner is torn down still finishes. A pathfinding query running at match end completes, and the bot code awaiting it resumes once more on the main thread (at the next `MainThreadDispatcher.Drain`), against a world that's already gone. Code after an `await` must tolerate that: it can update its own (dead) world's objects harmlessly, but must never change anything outside that world, like global state or whatever `Match.current` now points to.
- Never leave an infinite loop, timer or retry running with nothing to stop it. Give it a stop flag or condition owned by whatever started it.

**The relay server is held to an even higher standard.** A game client restarts every session, but a relay server can run for weeks, hosting match after match, so even a slow leak eventually takes it down, along with every match on it. And when a player hosts the relay embedded in their game client, its leaks become that player's too. Everything a match creates should end with it:
- Per-match state lives on the `RelayServerMatch` (players, desync hashes, its command queue, its thread and Lidgren server), so it all goes when the match does. Its one shutdown path removes it from `RelayServer.matches` and shuts its server down. Keep any new per-match state there, and any new cleanup in that path, rather than in something server-wide.
- Server-wide containers (`RelayServer.matches`, `TcpMessageServer`'s connections) must remove their entries when a match or connection ends, on every path, including errors and timeouts.
- Per-player or per-frame containers must evict as they go, not only at match end, i.e. desync hashes are removed once a frame is evaluated, and only wait on players still connected, so a player who drops can't leave them growing for the rest of the match.

## Netcode bandwidth

Every client sends its inputs to every other player every tick, and the host also sends every bot's inputs, so the host's upload is the biggest cost in a match with many bots. See [netcode/bandwidth.md](netcode/bandwidth.md) for how it adds up and how to measure it.

## Profiling

**Not every change needs measuring first.** The game has to run well on weak machines that aren't available to test on, and a win that looks tiny on a fast dev machine may be large on a weak one, so timing it on the dev machine can't settle it either way. Easy, low risk wins (i.e. batching draw calls, cutting an allocation) are worth taking on their own merits. To compare before and after, prefer measures that mean the same on any machine: draw calls (`Drawer.drawCallCountInFrame`), bytes allocated per frame, work done per step. For bot load, `Debug.forcedSmartBotCount` keeps the smart bot count fixed so runs are comparable. Profiling is still the tool for finding bottlenecks you don't know about (after all, a bottleneck even on a fast machine, is probably going to apply to a slow one too):

1. **Quick look in game.** In a debug build, P toggles the perf metrics overlay (O shows it without the graphs): frame times, allocations per frame, GC pauses and bot load.
2. **Manual profiling.** Run a release build under Visual Studio's Performance Profiler (Debug > Performance Profiler) with CPU Usage or .NET Object Allocation Tracking. Profile a stress scenario (i.e. a 99 bot match, set up with the adhoc-debug-scenario skill) rather than a quiet one.
3. **Diagsession tools.** Captures (`.diagsession`) can be turned into plain text hot path reports with CpuDiagsessionAnalyzer and AllocDiagsessionAnalyzer, instead of opening VS's viewer. See the [perf tools readme](../../PerfTools/readme.md) for how to capture from the command line and run them.
4. **Streamlined workflow.** For a repeatable, AI-powered profile, measure, fix and re-measure loop (including frame time measurement without the profiler, and online match profiling), see the profiling sections of [agentic_loops.md](agentic_loops.md).
5. **Baselines.** Past runs are logged in [agentic_perf_runs/](agentic_perf_runs/), one file per metric (CPU, frame times, allocations, bandwidth), to compare new runs against.
