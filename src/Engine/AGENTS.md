Code that runs in the World Update() loop must be "netcode safe" - deterministic across clients/CPU architectures/etc. For more details, see documentation/netcode/netcode_safety.md

Code that can run in bot pathfinding queries (and thus in a separate thread) must be thread safe - typically encompasses the callbacks passed into the pathfinding functions. One common issue - be wary of collections that bots query on game/world state in such callbacks. They must be thread safe if these collections can be live-modified. See documentation/thread_safety.md

Avoid allocations in the hot path (per frame, big loops, etc). See allocations.md for more details

Bots are only synced through their inputs. Online, only the bot input owner (the host) runs bot AI and sends every bot's inputs to the other clients, which just play them back like a human's. Replays record those inputs and never run bot AI. So bot state (Bot fields, Character.botDifficulty, isSmart, bot timers, etc.) only exists meaningfully on the machine running the bot: it doesn't need to be deterministic or match across clients, can use unseeded randomness (never the shared RNG), and must never change game state except through the inputs it produces. A setting that only changes bot behavior (i.e. bot difficulty) doesn't need to be saved in replays. Replays show bot state through debug tracks (ReplayDebugData), not by re-running bots

Bot timers use bot time (Bot.updateFrame), not world time (world.frameNum). Bot time only advances when the bot updates, so bots can skip updates (i.e. throttled for perf) and resume with their cooldowns, retries and skip windows exactly where they left off, still staggered from other bots'. Use world time only to compare against something the world stamped (i.e. when a character was last hit), for logging/replays, or for code that runs whether or not the bot updates (i.e. BotPrioritizer)

Bot.isSmart can change at any time with no reset, so never store its value in anything that outlives a behavior node (Bot fields, eligibilities, reflexes, targeters, closures built in the Bot constructor): it would stay stuck at the mode the bot spawned in. Read bot.isSmart where the decision is made instead. A behavior node may copy it, since it just runs in the mode it was made in until the next pick replaces it. Likewise, any bot state must stay valid in either mode

If adding or modifying gameplay behavior, consult gameplay_corner_cases.md and game_balance.md. Don't force or block proof-of-concepts or the first few prompts or waste time on deep analysis unless asked, but do mention them for follow-up investigation. Do easy/obvious/critical fixes first. GOOD - clean up behavior on state change even on first prompt. Do a deep dive when explicitly asked. BAD - try to crawl every possible frame-perfect corner case or every item interaction on first prompt where dev is trying something out.

When adding or changing menus, follow documentation/menu_design.md

Errors a player or modder can fix (bad custom assets or skins, missing exports, corrupt options) should crash on launch rather than be skipped or silently fall back, ideally with a FatalMessageException giving a helpful message. See "Crashes" in documentation/logging.md

Gameplay or design on/off switches kept while something is playtested (not debug flags) go in PlaytestFlags.cs (PTFs) as static readonly bools, so they can be rounded up in one place

Any change to Tips.cs must keep every tip string fitting on one dialog page (each string in a tip is its own page). Vet it by running `node src/Engine/build/check_tips.js`, and fix any tip it reports by splitting it into more strings at sentence breaks or rewording it
