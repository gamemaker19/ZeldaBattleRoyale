# Thread safety

Bot pathfinding is the only gameplay-adjacent code that runs off the main thread. Why? This is by far the most demanding part of bot code, performance wise, and is relatively easy to parallelize. This doc covers what runs where, what that means for code you write, and the pitfalls that have already bitten.

## Goals

- Keep the expensive part (the pathfinding search) off the main thread, so lots of bots don't cost frame rate.
- Keep everything else single threaded. Bot decision making touches a huge amount of game state, and making all of it thread safe isn't realistic. The threaded surface should stay as small as possible.
- Let bot code that waits on a path read like straight line code, not a tangle of callbacks and flags.

## What runs where

- **On a worker thread:** only the search itself and the callbacks it calls while searching (is this tile walkable, what does this node cost, is this the tile we're looking for, etc.).
- **On the main thread:** everything else, including all bot code before and after a query.
- The split only applies on the machine running bot AI. With single threaded pathfinding (an option, and a debug toggle), queries run inline on the main thread, so the thread safety rules don't apply and code after an `await` resumes right away. Bot code still has to be correct in both modes (see below).
- Bot AI isn't netcode state (see the bot section of AGENTS.md), so when a query finishes, and thus when the bot acts on it, can vary run to run. That's fine for bots and is why none of this needs to be deterministic. It must never leak into world update code.

## Why async/await

Bot code starts a query and `await`s it. The big win is that async/await gives you a built in state machine for deferred actions. A behavior like "find a path to the chest, then if it's still there walk to it, then if the path got blocked find another" would otherwise need hand written states, fields to carry locals between frames, and per frame polling of "is my result ready yet". With `await`, the compiler builds that state machine: locals survive across the wait, control flow is ordinary `if`/loops/`try`, and the code reads in the order things happen.

The cost is that an `await` is a point where time passes and the world moves on. Every `await` is effectively "resume some frames later, in a world that may have changed", and code after it has to be written with that in mind (see below).

## Getting back to the main thread, and reentrancy safety

The main thread installs a custom synchronization context (`MainThreadDispatcher`), so code after an `await` doesn't continue on the worker. It's queued, and the game loop runs the queue (`Drain()`) at exactly one point: once per simulation step, before the world updates, one continuation at a time, each running to completion or its next `await` before the next starts.

That single fixed point is what gives continuations reentrancy safety, not just thread safety. If continuations could run anywhere on the main thread, one could land in the middle of a world or character update, during rendering, or inside another continuation, and see half updated state or modify a collection something up the stack is iterating.

Pros:

- Code after an `await` needs no locks and no reentrancy guards. It's ordinary single threaded code.
- There's one known point where async bot work resumes, with the world between steps rather than mid update, which makes ordering easy to reason about.
- Continuations never interleave with each other.

Cons and consequences:

- **Latency.** A result isn't acted on until the next drain, at least one step after the query finishes, on top of its time waiting for a worker. Async results are always a little stale.
- **Time budget.** Draining is capped at a small time slice per step, with the rest left for later steps. Under heavy bot load, results get staler still, and a continuation can resume many steps after its query finished.
- **Continuations run outside the bot's own update.** They don't follow bot update order or throttling; a bot that's skipping updates still has its continuations run. Treat code after an `await` as something that happens to the bot between updates.
- **Exceptions don't surface where they're thrown.** Code after an `await` lives in an async method, so an exception there faults that method's task rather than crashing the drain. The bot's own task handling picks it up: it rethrows in debug builds, and in release it logs and disables the bot after repeated faults. The drain itself only logs and moves on for anything that escapes a continuation directly (i.e. leftovers from an abandoned match), so it can't take down the game loop.
- **Continuations can outlive their match, or never run.** Leaving a match doesn't clear the queue, so code after an `await` can run against a world that's gone. Don't reach for global state (current match, menus) from it. Conversely, queries still waiting for a worker when the match ends are dropped, and the code awaiting them never resumes.
- **Single threaded mode skips all of this.** When the query runs inline, `await` continues immediately, nested inside whatever started the query. Code after an `await` must be correct both ways. A bug that only shows up in one mode often comes from this difference, not a race.
- **There must be only one drain point.** Draining anywhere else, or reentrantly from a continuation, breaks every guarantee above. Likewise never block the main thread on an async method's result (`.Result`, `.Wait()`): what would complete it can only run in the drain, so it deadlocks.

## Thread safety: rules for pathfinding callbacks

Callbacks run on a worker and read live bot/character/world state while the main thread is changing it. Anything a callback reads, directly or transitively, must be safe to read during a concurrent write:

- **Prefer immutable snapshots published with one reference write.** If two values must agree (i.e. a circle's center and radius), bundle them into an immutable object and replace it whole, or build a new collection and swap it in. Multi-field structs can tear.
- **Collections the main thread changes while workers read them must be thread safe** (concurrent collections). A plain list/dictionary/set written on the main thread and read in a callback is a bug, even if it's rarely written.
- **Don't enumerate a live collection in a callback.** Even overwriting one element of a `List<T>` makes a running enumerator throw. Where a plain list is read by a worker, it's walked by index and never structurally changed, and the code says so; respect that comment.
- **Callbacks are pure reads.** No writing shared state, no RNG. Debug output that has to come from a search is queued and handed to the main thread.
- Reading a single reference or primitive field the main thread overwrites is fine: the worker sees the old or new value, never a mix.
- When adding a callback or making one read something new, follow the reads all the way down. Harmless looking helpers (is this position in the storm, does the character have this item) are where these races hide.

Today callbacks close over live game state, which is flexible but means every new read is a potential race, fixed one case at a time. If callback thread safety issues keep coming up, consider switching to passing each query a frozen, curated subset of game state captured on the main thread before the query starts (the relevant inventory flags, storm circles, blocked tiles, etc.) instead of arbitrary callbacks into live state. The search would then only touch data nobody else is changing, so it's thread safe by construction rather than by audit. The cost is building the snapshot up front, and deciding exactly what a search is allowed to see.

Fix a real race when you find it, however unlikely it looks. Worker timing varies by machine and core count, and these bugs are very hard to reproduce later.

## Rules for the code around a query

- **Re-check after every `await`.** By the time it resumes, the bot may have moved, changed section, died, switched behavior or advanced along its path. Re-validate whatever the result depends on, and drop the result if it's stale.
- **Queued work always runs** while the match is running, even if the bot has moved on, so an empty result always means "found nothing", never "cancelled".
- **Anything handed to a query belongs to it until the `await` finishes,** including the list results are written into and the scratch cache borrowed for the search. Don't read, reuse or share them on the main thread in the meantime.
- **Worker exceptions crash, but late.** They're carried back to the main thread and rethrown there with the original stack, but the awaiting code may first resume with a default result.
- **Real time reactions don't wait on a worker.** Dodging and other split second decisions use small synchronous searches on the main thread, not an async query whose answer arrives frames later. These have no thread safety concerns but cost main thread time, so keep them tightly bounded.

## Debugging thread issues

- Switch to single threaded pathfinding. If a bug disappears, suspect a callback race or code after an `await` acting on stale state; if it stays, it's probably plain logic.
- A worker crash surfaces on the main thread, but its stack trace is the worker's, pointing at the callback that threw.
- "Collection was modified" from inside a pathfinding callback is almost always a live collection enumerated on the worker.
