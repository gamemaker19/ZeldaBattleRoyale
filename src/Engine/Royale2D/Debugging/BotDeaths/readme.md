# Bot Death Review

Plays whole offline matches of bots as a spectator, fast forwarded, with the real battle bus, storm and AI, and flags stupid deaths. Late game bot mistakes come out of a whole match's chaos, so nothing is forced or skipped ahead. A match that flags anything keeps its replay, its bot stories and an analysis text file, all next to each other in the replays folder, to study later. Unlike the bot stuck harness (`Debugging/BotStuck`), which grades how often bots get stuck early and often, this one hunts rarer mistakes that take a whole match to show up.

What gets flagged, defined in `BotDeathTracker.cs` with all thresholds in one place:
- **StormDeath**: died to the storm with no combat (fighting, dodging or being hit) in the last 10s, while the safe zone was still at least 24px. Not flagged if the bot was clinging to safe ground in the 10s before, with no survivable route to the next circle (i.e. cut off by a wall or river), and neither is standing still while clinging. Storm deaths during combat are listed but not flagged (**StormDeathInCombat**), since fights muddle them.
- **StormIdle**: stood still for 3s out of combat while in the storm, or outside the next circle once it's shrinking or 15s from shrinking, as long as the safe zone is at least 24px. Catches a bot that finished something and didn't head for the center. Smaller safe zones are skipped, since every bot crowded into one stands within a few px of where it is.
- **PearlDeath** (moon pearl mode): died to the storm after its pearl ran out. Flagged when, at 10s left, a pearl was on the ground within half the straight line distance it could walk in that time and no other bot was closer to it, or when the bot was flagged for one of the pearl incidents below first. This is a heuristic: straight lines underestimate paths, which is why it only counts pearls well within reach. Flagged even in combat, since fighting with a nearly empty pearl and one in reach is the mistake.
- **PearlIdle** (moon pearl mode): stood still for 3s out of combat with under 40s of pearl (where bots start putting pearls first), while there was a pearl it could go for (one on the ground, or a shown drop for smart bots, since dumb bots only go for pearls on the ground). Waiting right at a pearl, or at a drop that lands before its own pearl runs out, doesn't count, and nor does being frozen, stunned or hurt.
- **PearlNeglect** (moon pearl mode): at 20s or less, out of combat, with a pearl on the ground within two screens, and not in MoveToMoonPearlBN for 5s.
- **PearlStall** (moon pearl mode): under 40s, out of combat, in MoveToMoonPearlBN, but staying within 32px of one spot for 3s. Catches a bot that moves but goes nowhere, which PearlIdle misses. Waiting within 64px of a drop that hasn't landed doesn't count.

## Running it

Build Debug, then run from the bin folder:

```powershell
dotnet build src/Engine/Royale2D/Royale2D.csproj -c Debug
cd src/Engine/Royale2D/bin/Debug/net10.0-windows7.0

$env:ROYALE2D_BOT_DEATHS = "matches:5,bots:30,seed:1000"
& ".\Zelda Battle Royale.exe"; $LASTEXITCODE
Remove-Item Env:ROYALE2D_BOT_DEATHS
```

A 30 bot match takes about a minute. Settings, comma separated:
- `matches`: number of matches (default 1). Each is a fresh process, one after another.
- `bots`: number of bots (default 30, max 99). Fewer bots end matches sooner, but late game situations get rarer.
- `seed:N`: match k uses seed N+k. Bots aren't deterministic, so the same seed won't replay the same match, but it keeps the item and storm layout.
- `map:<name>`: the map (default lightworld), i.e. `map:darkworld`.
- `moonpearl`: plays moon pearl mode. `nomoonpearl` turns it off on a map that defaults to it (darkworld).
- `circle:N`: the Twilight Start Circle custom setting, to skip straight to the late game's smaller circles. Bots always land in its safe zone, even when it's too small for them to spread out.
- `smart`: every bot is smart, ignoring the smart bot cap.
- `minutes`: world minutes before a match that never ends is cut off (default 20).
- `keepall`: keeps the replay, stories and analysis even when nothing is flagged.
- `alive:N`: only flags incidents once N or fewer characters are alive, to focus on the late game. Moon pearl mode especially has a burst of early incidents when everyone's first pearl runs out at once. Earlier incidents are still listed under Not flagged, with the alive count.

Output lines start with `[BotDeaths]`, prefixed with `[M<n>]` per match: `FLAGGED` as each one happens, then where the replay, stories and analysis were saved. `SUMMARY` counts flagged matches and incidents, and `REPORT` lines list each analysis file. The exit code is 0 if every match reported, and 1 if any crashed or hung.

## Studying a flagged match

The analysis file, `<replay>_deaths.txt`, lists each flagged incident with the time to start watching the replay from (20s before it started), the bot's story file, where it was and what the storm was doing, and its behaviors over the 45s before. Open the bot's story in the `<replay>_botstories` folder at those frames (frame = seconds x 60) for its log lines and pathfinding queries, and watch the replay from the listed time. Write what you find under `## Agent notes` at the end of the analysis file, so the next look at that replay starts from it.
