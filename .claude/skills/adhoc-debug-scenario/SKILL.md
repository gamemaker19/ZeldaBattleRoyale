---
name: adhoc-debug-scenario
description: Set up the debug scenario the game launches into, by writing AdHocDebugTemp.cs. Use for prompts like "drop me in a match with bots", "give me the ice rod and hammer", "start me at the desert", "freeze the bots", "put me online with 2 players", "load this replay", i.e. any request to change what F5 drops the dev into.
---

Agents write ad-hoc debug scenarios to `src/Engine/Royale2D/Debugging/AdHocDebugTemp.cs`, not `AdHocDebugScenarios.cs`. When the dev asks for ad-hoc changes, they mean this file.

How it works: `Debug` declares two optional partial methods (see the `Debug` constructor in `Debugging/Debug.cs`). While `AdHocDebugTemp.cs` exists and implements them, a Debug build runs `RunScenarioOverride()` **instead of** `RunDebugScenario()`. No other file needs to change.

`AdHocDebugScenarios.cs` is the dev's own scratch file. Read it as a guide to how setups are usually done, but don't edit it unless the dev explicitly asks you to write the scenario there. Then follow the same rules in it (edit or add an `AdHoc*` method, point `RunDebugScenario()` at it), and note that it only takes effect if `AdHocDebugTemp.cs` doesn't exist.

The file shape (create it if missing):
```cs
using Shared;

namespace Royale2D
{
    // Temporary scenario override: while this file exists it replaces RunDebugScenario. Delete it to go back to AdHocDebugScenarios.cs
    public partial class Debug
    {
        static partial void MarkScenarioOverride(ref bool has) => has = true;

        partial void RunScenarioOverride()
        {
            // scenario setup
        }
    }
}
```

Where things are:
- `Debug` fields (items, start position, CPUs, bot toggles, storm, battle bus, rupees, etc.): the `Debug` partial class, mainly `Debugging/Debug.cs`
- Templates for common setups and the `DebugSpot` start locations: `Debugging/TemplateDebugScenarios.cs`
- Start positions are `"i,j,section"` or `"i,j,section,map"` CSVs passed to `SetQuickStartFromCsv` (the map, if given, also switches the quick start map), or a `DebugSpot`

HUD mocks (`Debugging/DebugHudMocks.cs`), for checking new HUD drawing for overlaps:
- `hudMock` draws everything a player could see on the HUD at once at a match moment (`HudMock` lists them, Slash cycles in game). `killFeedMock` fills the killfeed, `pinFeeds` keeps killfeed and chat feed entries up, `showAllAllianceIndicators` shows the ally and self triangles over everyone. Set them in the scenario like any other `Debug` field
- "Show X in the HUD mock" or "drop X from it" means changing what a moment draws: its `HudMock` comment plus the `HudMocks.current` checks in `World/HUD.cs`
- Keep each moment to what a real player could see at the same time, rather than adding a mock per HUD state

How to edit:
- Start each scenario fresh: write only what the request asks for, from the `Debug` defaults, without inheriting the dev's current scenario (the `AdHoc*` method `RunDebugScenario()` picks, and the quick start, spot, bots, items, online or replay it sets up). A new request replaces the previous scenario, unless it builds on it ("same as before but with bots"). Helper methods in the file are fine.
- Do carry over the dev's preferences: re-read `RunDebugScenario()` each time and copy its active lines that aren't about what's tested (i.e. music, skins, debug hotkeys, debug text/overlay modes, `pauseOnReplayDesyncReached`) to the top of the override, under a `// The dev's preferences from RunDebugScenario` comment. Settings that change how the test plays (i.e. `unkillable`, `botUpdatesDisabled`) only come along if they fit the request. Say what was carried over or left out when it isn't obvious.
- Never set or carry over `ignoreDebugInDebug`. It isn't a preference: Program.cs drops the whole `Debug` object when it's true, so the build plays like release and the scenario silently does nothing. The dev turns it on in `RunDebugScenario()` when they want to play normally.
- Interpret the prompt with judgement, the way the dev would mean it, using the existing `AdHoc*` methods and templates as a guide. Don't ask about every detail. Make the change, then say in a line or two how you read anything ambiguous ("I took 'disable the bot' to mean CPUs that stand still, not zero CPUs"). Ask first only if a reasonable reading isn't possible.
- Prefer a template over rebuilding its setup by hand.
- If a location is vague ("somewhere in the desert"), use an existing `DebugSpot` or CSV from the files if one fits, and say which.
- Only one file may implement the partial methods. Don't create a second override file.
- `AdHocDebugTemp.cs` isn't gitignored, so it shows in the dev's diff. Don't delete it unless asked (deleting it hands F5 back to `AdHocDebugScenarios.cs`).
- Don't launch the game unless asked. The dev usually runs it with F5.
- Never commit `AdHocDebugTemp.cs`, even when told to commit. Ask before committing changes to `AdHocDebugScenarios.cs`.
