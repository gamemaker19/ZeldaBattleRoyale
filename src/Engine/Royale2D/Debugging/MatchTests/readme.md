# Match Tests

Automated online match tests. Each test plays a whole online match between bots, across several game processes on this machine (one host plus clients, each in its own window). They check that matches play out without desyncs, hangs or crashes, and that disconnects and bandwidth behave. Every process logs `[MatchTest] START / STATS / PASS / FAIL` lines. The full spec is in the header of `MatchTestRunner.cs`.

Tests in the `online` suite (`OnlineMatchTests.cs`, numbered in `GetTests()` order):

| # | Test | Windows | What it checks |
|---|------|---------|----------------|
| 1 | `TestTwoPlayerMatchEnds` | 2 | A sword fight with a small storm ends with a winner and no desync |
| 2 | `TestSlowConnectionMatchEnds` | 3 | Same, over a simulated slow connection (latency, loss, duplicates) |
| 3 | `TestDesyncDetected` | 2 | Canary: a deliberate desync in one process gets detected |
| 4 | `TestClientLeaves` | 3 | A client leaves cleanly, and the match carries on |
| 5 | `TestFourPlayerBandwidth` | 4 | Bytes per game second stay within budget, measured in real time when the match ends (90s at most) |
| 6 | `TestBotsMakeProgress` | 2 | Two CPU bots next to two idle humans don't get stuck for 45s under online input delay (see `BotStuck/BotStuckTracker.cs`) |
| 7 | `TestHostKicksClient` | 3 | The host kicks a client mid-match, the kicked client gets the kick message, and the match carries on |
| 8 | `TestLaggingDeadClientMissesDeparture` | 4 | A dead client lags and misses some of a kicked player's last inputs. It leaves, and the others don't desync |

The `onlineperf` suite (`OnlinePerfMatchTests.cs`: `PerfCrowdedMatch`, `PerfFourPlayers`, `PerfEightPlayers`, `StressFullMatch`) holds online stress tests for profiling, usually launched with `ROYALE2D_DEBUG_SCENARIO=MatchTest:<name>` so the profiled exe is the host. `StressFullMatch` (`onlineperf:4`) is a full 100 player match played like a real one, battle bus included: 8 windows on bot takeover and 92 bots, for about 2.5 minutes. See "Online performance analysis" in `src/Engine/documentation/agentic_loops.md`.

Matches always play in real time, never fast-forwarded. Fast-forwarding online would resend unacknowledged inputs on every sim step, flooding the CPU and localhost bandwidth. Running the whole suite takes several minutes.

Ways to run them, in order of recommendation:

## 1. With AI

Ask an agent in plain language. Name the test, since every test opens several windows. Example prompts:

- "Run online match test 1 (TestTwoPlayerMatchEnds) and tell me the result."
- "I changed InputSyncer. Run TestDesyncDetected and TestClientLeaves one at a time and report any failures."
- "Run TestFourPlayerBandwidth, then set the bandwidth budgets in OnlineMatchTests to the measured numbers plus 25%."
- "Add a match test where a client leaves right as the match starts, then run just that test."

## 2. Ad-hoc

Use this to watch a test play out or debug it. In `AdHocDebugScenarios.cs`, call `AdHocMatchTest()` from `RunDebugScenario()` and point it at a test:

```csharp
void RunDebugScenario()
{
    ...
    AdHocMatchTest();
}

public void AdHocMatchTest()
{
    TemplateRunMatchTest(nameof(OnlineMatchTests.TestClientLeaves));
    // Ad-hoc debug code goes AFTER the template call. Every window runs it, so it can't desync them, i.e.
    debugItems = [ItemType.bow];
    TemplateTestOnlineLag(SimulatedLag.Moderate);
}
```

Run the game (F5). Your window hosts and opens the client windows, and the match starts once they've all joined. It plays in real time, and normal debug hotkeys work, except the world hotkeys (like Space fast-forward), which stay off online. PASS or FAIL shows as a HUD alert and a log line, and every window stays open afterwards. Code placed before the template call is overwritten by the test's own settings.

## 3. Environment variable / CLI

This is a headless run. The process you launch opens no window; it launches the game processes for each test and prints their output prefixed with `[P0]`, `[P1]`, and so on. It exits with code 0 if every test passed and 1 if any failed. Build Debug, then run the game from its bin folder:

```powershell
dotnet build src/Engine/Royale2D/Royale2D.csproj -c Debug
cd src/Engine/Royale2D/bin/Debug/net10.0-windows7.0

$env:ROYALE2D_MATCH_TESTS = "online:1"     # test 1 only
$env:ROYALE2D_MATCH_TESTS = "online:3-5"   # tests 3 to 5
$env:ROYALE2D_MATCH_TESTS = "online"       # every test, one after another
& ".\Zelda Battle Royale.exe"; $LASTEXITCODE
Remove-Item Env:ROYALE2D_MATCH_TESTS
```

Add `ROYALE2D_MATCH_TEST_LAG=Moderate` (any `SimulatedLag` name) to run the tests over a simulated slow connection, i.e. to measure bandwidth at higher pings. Each process's `STATS` line has its bytes sent and received per game second and its ping to the relay server. Add `ROYALE2D_MATCH_TEST_RELAY_ONLY=1` to turn off direct connections, so every input goes through the relay server.

```bash
ROYALE2D_MATCH_TESTS=online:1 ./"Zelda Battle Royale.exe"; echo $?
```

Leave the windows alone while a run is going. A crash in any process exits with code 2 instead of showing a popup. Any process still running after the test's wall-clock timeout gets killed, and the test fails.
