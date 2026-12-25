*NOTE: The following only apply to game logic code, i.e. code that runs in World.Update() loop, and code that changes simulation state for everyone.*

**Netcode safety** (also known as **desync safety**) refers to writing deterministic gameplay code that will not desync online matches played or replays watched.

## General

- No floats, use Fd.cs (fast decimal) class
  - This includes float math helpers (MyMath.CosD/SinD, Math.Sin/Cos/Sqrt, MathF). Use NetcodeSafeMath equivalents
  - Avoid Fd.New(float) outside of constants; prefer Fd.New(int, int)
- Avoid .Keys property on dictionary, or enumerating through dictionaries. This doesn't guarantee netcode safety/consistent ordering.
  - If you need to iterate, keep an explicitly ordered List alongside (i.e. Items.orderedItems)
- Similarly, avoid hash sets unless order does not matter
- Never use GetHashCode() of strings or objects for game logic. String hashes are randomized per process, object hashes per instance
- Sorting must have a total order: comparators need a final tie-breaker (i.e. playerId) or use a stable sort. List.Sort / Array.Sort / SortNoAlloc are unstable
- Never depend on file system enumeration order (Directory.GetFiles etc.) for anything that feeds game logic. Sort the results (ordinal) first; order differs between Windows and Linux
- In general for string comparisons, always prefer ordinal

## RNG

- Only Match.netcodeSafeRng for game logic. Never System.Random, Random.Shared, Guid, or time-based seeds
- Never draw from the shared RNG outside game logic (rendering, UI, sounds, particles, bot AI). An extra or missing draw desyncs every roll after it. Use a separate NetcodeSafeRng seeded from settings.rngSeed + a salt (i.e. Assets.CreateBotSkinRng)
- Whether a draw happens must depend only on game state, never on local state (debug flags, options, IsMainChar)
- NOTE: RNG is fine for non-gameplay logic (i.e. rendering) or bot logic that runs host side only (as those only generate host-side bot inputs), as long as it uses a separate RNG object and not the shared one

## Time

- Use world.frameNum, never Game.frameCount, DateTime, Stopwatch, or delta time

## Inputs and local state

- Game logic reads input only through character.input (SyncedInputReader). Never Game.input, Menu.current, chat state, or Options
- Local-only state must never change game logic: mainCharacter/IsMainChar(), specCharacter, camera, HUD, Options.main, Debug.main settings, ping, player.disconnected (arrives asynchronously from the server). Gating purely cosmetic things (sounds, HUD text) on them is fine
- Debug hotkeys/cheats that mutate game state (health, kills, teleports) desync online matches and replays. Route them through a synced input or accept that they break both
- Code that modifies logical game state must only live in Update(). No match-altering behavior in things like Render(), etc.
- Bot AI may run on worker threads and be nondeterministic, but it must only produce inputs (which get synced), never mutate game state directly

## Lists and ordering

- world.characters must exactly match the non-spectator match.players, in order (asserted in World). Never add characters for spectators or viewers
- match.players includes spectators, and a replay always adds one (its viewer). Game logic that counts or indexes players must skip spectators, or use world.characters
- Actors must only be created/added/removed from game logic, never from render/UI code. Section actor list order is update order
- Render()/RenderUpdate() must never modify game state
- Component.GetRenderOffset and Actor.GetRenderPos are NOT render-only, despite the names. Game logic reads them (quake distance, storm checks, child positions, boomerang homing), so offsets must be the same on every client. Never compute one from Helpers.RandomRange or other local state; a local shake roll here once caused a quake desync

## Replays

- Anything that affects game logic must be derivable from replay data: settings, rngSeed, player list, inputs. A new setting that affects gameplay must go in MatchSettings and the replay
- Static state that persists across matches (caches, debug queues) must not leak into a new match's game logic

## Strings and parsing

- Use ordinal comparisons (StringComparison.Ordinal) and invariant-culture parsing for data that feeds game logic
