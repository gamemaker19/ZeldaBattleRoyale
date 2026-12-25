# Bots & Emergent Behavior Tests

Automated offline tests ("bot tests" for short) for bots and other emergent behavior: things that come out of many systems interacting, so they regress easily and are hard to reason about without playing them. A suite runs inside a single match, which resets in place between scenarios. Each scenario hands the main character to its bot (bot takeover) or to scripted inputs, and checks what happens. Each run logs a `[TestScenario:<suite>] START / PASS / FAIL` line, and auto runs end with a `DONE` summary. The full spec is in the header of `TestScenarioRunner.cs`.

Suites (see each suite's `GetScenarios()` for the scenario list and numbering):
- `botcombat` (`BotCombatTestScenarios.cs`): the takeover bot fights one CPU with different weapons and terrain
- `botinventory` (`BotInventoryTestScenarios.cs`): the takeover bot picks up, evicts and upgrades items, plus the master sword
- `botfairy` (`BotFairyTestScenarios.cs`): the takeover bot heals at fairy fountains and sleeps in beds when low on health, waking when an enemy comes close or it's hit
- `botfarm` (`BotFarmTestScenarios.cs`): the takeover bot cuts or lifts bushes and grass for drops when low on health or arrows
- `botswim` (`BotSwimTestScenarios.cs`): the takeover bot is forced to move to a spot across deep water, swimming with flippers
- `botbombwall` (`BotBombWallTestScenarios.cs`): the takeover bot is forced to move to a spot behind a cracked wall, bombing it open without getting hurt
- `botrockpile` (`BotRockPileTestScenarios.cs`): the takeover bot is forced to move to a spot behind a rock pile, dashing through it with the pegasus boots
- `botcrystal` (`BotCrystalTestScenarios.cs`): the takeover bot rushes a crystal drop, waits for it to land if it's still incoming, and breaks it open
- `botcling` (`BotClingTestScenarios.cs`): the takeover bot, smart and dumb, is cut off from the next circle by a ledge line (light world) and clings to dry ground instead of dying on the detour through the twilight
- `jostle` (`JostleTestScenarios.cs`): the character rolls, dashes or walks into chests, rocks and walls with items stuck in them, and each item must hop free, stay put, or hop a normal length into something liftable
- `cuccothrow` (`CuccoThrowTestScenarios.cs`): the character throws a cucco into walls and bushes and off ledges, one or more scenarios per past cucco collision bug, and it must never teleport, must land on the right side of what it hit, and must get out of whatever it landed in without moving through walls

Ways to run them, in order of recommendation:

## 1. With AI

Ask an agent in plain language. It knows to set the environment variable, read the log lines and exit code, and dig into failures. Example prompts:

- "Run the botcombat test scenarios and tell me which fail."
- "Run botinventory scenario TestBotHeartPieceFullInventory only. If it fails, find out why and fix the bot logic, not the test."
- "I changed CollectItemBN. Run every bot test scenario and make sure nothing regressed."
- "Add a botcombat scenario where the target stands behind a bush, then run it until it passes reliably."

## 2. Ad-hoc

Use this to watch a scenario play out or step through it in the debugger. In `AdHocDebugScenarios.cs`, call `AdHocTestScenario()` from `RunDebugScenario()` and point it at a scenario:

```csharp
void RunDebugScenario()
{
    ...
    AdHocTestScenario();
}

public void AdHocTestScenario()
{
    TemplateRunTestScenarios(new BotCombatTestScenarios(), startScenarioName: nameof(BotCombatTestScenarios.TestSwordDuel));
    // Ad-hoc debug code goes here, i.e.
    logBotStories = true;
}
```

Run the game (F5). The scenario is set up and waits for you:
- **F10** turns on bot takeover, which starts the scenario's clock.
- **Home** resets the current scenario.
- **Delete / Insert** move to the next / previous scenario.

PASS or FAIL shows as a HUD alert and a log line. To run the whole suite fast-forwarded without pressing F10, pass `autoRun: true`; the game stays open when it finishes.

You can also ask AI to update AdHocDebugScenarios.cs for you.

## 3. Environment variable / CLI

This is a headless run that exits with code 0 if every scenario passed and 1 if any failed. It takes priority over whatever `RunDebugScenario()` picks. Build Debug, then run the game from its bin folder:

```powershell
dotnet build src/Engine/Royale2D/Royale2D.csproj -c Debug
cd src/Engine/Royale2D/bin/Debug/net10.0-windows7.0

$env:ROYALE2D_TEST_SCENARIOS = "botcombat"        # every botcombat scenario
$env:ROYALE2D_TEST_SCENARIOS = "botinventory:4"   # scenario 4 only
$env:ROYALE2D_TEST_SCENARIOS = "botcombat:1-3"    # scenarios 1 to 3
& ".\Zelda Battle Royale.exe"; $LASTEXITCODE
Remove-Item Env:ROYALE2D_TEST_SCENARIOS
```

```bash
ROYALE2D_TEST_SCENARIOS=botcombat:1-3 ./"Zelda Battle Royale.exe"; echo $?
```

Scenario numbers are 1-based, as in the log lines. Auto runs turn bot logs off, so the output is mostly the scenario lines.
