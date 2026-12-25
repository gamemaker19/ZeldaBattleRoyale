using System.Diagnostics;
using Shared;

namespace Royale2D
{
    // SPEC OVERVIEW
    // Online counterpart to TestScenarioRunner: automated, agent-friendly end-to-end tests of whole online matches (netcode, desyncs,
    // disconnects, bandwidth), each played out by several game processes on this machine with bots driving every character.
    //
    // TECHNICAL DETAILS
    // MatchTestOrchestrator runs in the process the agent launches. It opens no window and only launches the game processes for each test
    // (a host plus clients), prefixes their stdout with [P<index>] into its own console, and turns their exit codes into a result.
    // This class runs inside each game process. Every process builds the same MatchTest from its name, so debug settings that affect the
    // world are identical everywhere and can't cause a desync themselves. Each process evaluates the check on its own (lockstep keeps the
    // world identical, so world checks resolve on the same frame everywhere), lingers a few seconds so the relay server's desync checks
    // catch up, then logs PASS or FAIL and exits 0 or 1. The host exits last, since its in-process relay server ending ends the match.
    // Matches always run in real time. Fast forwarding online resends unacked inputs every sim step, flooding the network and CPU, and skews
    // anything timed by the wall clock, like bandwidth and desync reports.
    // For agents: set the ROYALE2D_MATCH_TESTS environment variable and run the game from its bin folder (i.e. bin/Debug/net10.0-windows7.0):
    //   ROYALE2D_MATCH_TESTS=online        runs every online test
    //   ROYALE2D_MATCH_TESTS=online:2      runs test 2 only
    //   ROYALE2D_MATCH_TESTS=online:1-3    runs tests 1 to 3
    // The exit code is 0 if every test passed, 1 if any failed. Windows open for each test; leave them alone while it runs.
    // To run one by hand instead, call TemplateRunMatchTest from RunDebugScenario. It runs in real time and logs PASS / FAIL without
    // closing anything, and debug hotkeys and ad-hoc debug code keep working.
    public class MatchTestRunner
    {
        public const string EnvVar = "ROYALE2D_MATCH_TESTS";
        public const string LogPrefix = "[MatchTest]";

        const float LingerSeconds = 3;
        const float HostMaxWaitForClientsSeconds = 5;
        const float LeaveFlushSeconds = 0.5f;

        public readonly MatchTest test;
        public readonly bool isAutomated;
        readonly string label;
        public readonly int playerIndex;

        MatchTestContext? ctx;
        int lastCheckedFrame = -1;
        bool desyncInjected;
        bool kickSent;
        TestScenarioStatus? result;
        (float sent, float received)? resolvedNetRates;
        long lingerStartTicks;
        bool done;
        // For a window closed by hand before Exit could exit: the result if there is one, otherwise a fail
        public int exitCodeIfClosed => done ? exitCode : 1;
        long exitTicks;
        int exitCode;

        // Applies the test's debug settings, so construct it before the match starts
        public MatchTestRunner(Debug debug, string testName, int playerIndex, bool automated)
        {
            Func<MatchTest> factory = MatchTestSuite.FindTest(testName) ?? throw new ArgumentException($"No match test named \"{testName}\"");
            test = factory();
            isAutomated = automated;
            this.playerIndex = playerIndex;
            label = $"{testName} P{playerIndex}";

            debug.debugWorldHotkeys = false;
            if (automated) debug.logBotStories = false;
            // Debug builds turn these off by default, but matches use them by default, so tests cover them too
            debug.disableDirectConnections = false;
            test.configure?.Invoke(debug);
            ApplyLagOverride(debug);
            if (Environment.GetEnvironmentVariable(RelayOnlyEnvVar) == "1") debug.disableDirectConnections = true;
        }

        // ROYALE2D_MATCH_TEST_RELAY_ONLY=1 sends every input through the relay server, since processes on one machine otherwise connect directly
        public const string RelayOnlyEnvVar = "ROYALE2D_MATCH_TEST_RELAY_ONLY";

        // ROYALE2D_MATCH_TEST_LAG=<SimulatedLag name> (i.e. Moderate) runs any test over that simulated connection, i.e. to measure
        // bandwidth at higher pings. Child processes inherit it, and it only affects the network, so it can't desync them
        public const string LagEnvVar = "ROYALE2D_MATCH_TEST_LAG";

        static void ApplyLagOverride(Debug debug)
        {
            string? value = Environment.GetEnvironmentVariable(LagEnvVar);
            if (string.IsNullOrWhiteSpace(value)) return;
            if (!Enum.TryParse(value.Trim(), true, out SimulatedLag lag))
            {
                throw new ArgumentException($"{LagEnvVar}={value} isn't one of {string.Join(", ", Enum.GetNames<SimulatedLag>())}");
            }
            debug.TemplateTestOnlineLag(lag);
        }

        public void Update()
        {
            if (done)
            {
                if (isAutomated) UpdateExit();
                return;
            }

            if (result != null)
            {
                UpdateLinger();
                return;
            }

            if (Match.current is not OnlineMatch match || match.world == null)
            {
                // A process that already saw the world only loses it here if it got disconnected
                if (ctx != null && test.kickFrame != null && ctx.match.kickedByHost)
                {
                    Logger.Log($"{LogPrefix} {label} was kicked by the host at frame {ctx.elapsedFrames}");
                    Finish(TestScenarioStatus.Pass, linger: false);
                }
                else if (test.killedClientLagFrame != null && ctx?.match.onlineWorldHost?.inputSyncer.missedFinalFrames == true)
                {
                    Logger.Log($"{LogPrefix} {label} left for falling too far behind, at frame {ctx.elapsedFrames}");
                    Finish(TestScenarioStatus.Pass, linger: false);
                }
                else if (ctx != null)
                {
                    Finish(TestScenarioStatus.Fail("left the match before the test finished"), linger: false);
                }
                return;
            }

            World world = match.world;
            if (ctx == null)
            {
                ctx = new MatchTestContext(world, match, playerIndex);
                Logger.Log($"{LogPrefix} START {label} (player id {match.mainPlayerId})");
            }

            if (test.killedClientLagFrame is int lagFrame && match.mainPlayerId == GetKilledClientId(match))
            {
                // Before the frame check, since lagging stops this client's world
                bool drop = world.frameNum >= lagFrame && ctx.GetDepartedPlayers().Count == 0;
                if (drop != Debug.main!.dropReceivedInputs) Logger.Log($"{LogPrefix} {label} {(drop ? "stopped" : "resumed")} receiving inputs at frame {world.frameNum}");
                Debug.main.dropReceivedInputs = drop;
            }

            if (world.frameNum == lastCheckedFrame) return;
            lastCheckedFrame = world.frameNum;
            ctx.elapsedFrames = world.frameNum;
            ctx.timedOut = ctx.elapsedFrames >= test.timeoutSeconds * 60;
            ctx.UpdateNetRateStart();

            if (test.desyncInjectFrame != null && playerIndex == test.desyncInjectPlayerIndex && !desyncInjected && world.frameNum >= test.desyncInjectFrame)
            {
                desyncInjected = true;
                world.characters[0].rupees.value++;
                Logger.Log($"{LogPrefix} {label} injected a desync at frame {world.frameNum}");
            }

            // Everyone's still in lockstep, stepping one frame per update, so every process kills them on the same frame
            if (world.frameNum == test.killFrame)
            {
                match.GetCharacterByPlayerId(GetKilledClientId(match))!.Die(DamagerType.sword1);
            }

            MatchTestDeparture? departure = test.departure;
            if (departure != null && departure.playerIndex == playerIndex && world.frameNum >= departure.frame)
            {
                Logger.Log($"{LogPrefix} {label} leaving on purpose at frame {world.frameNum}");
                Finish(TestScenarioStatus.Pass, linger: false);
                return;
            }

            if (test.kickFrame is int kickFrame && ctx.isHost && !kickSent && world.frameNum >= kickFrame)
            {
                kickSent = true;
                SyncedPlayerData target = match.players.Where(p => !p.isBot && p.id != match.mainPlayerId).MaxBy(p => p.id)!;
                Logger.Log($"{LogPrefix} {label} kicking player id {target.id} at frame {world.frameNum}");
                match.SendHostCommand(target.id, HostCommand.Kick);
            }

            if (!test.allowDesync && ctx.desyncDetected)
            {
                Finish(TestScenarioStatus.Fail($"desync detected at frame {ctx.match.desyncFrameNum}"), linger: false);
                return;
            }

            TestScenarioStatus status = test.check(ctx);
            if (status.outcome == TestScenarioOutcome.Pending)
            {
                if (!ctx.timedOut) return;
                status = TestScenarioStatus.Fail($"timed out after {test.timeoutSeconds}s");
            }

            Finish(status, linger: true);
        }

        static byte GetKilledClientId(OnlineMatch match)
        {
            return match.players.Where(p => !p.isBot).Select(p => p.id).OrderDescending().ElementAt(1);
        }

        void Finish(TestScenarioStatus status, bool linger)
        {
            result = status;
            // Taken now so the linger, where the match is over and processes start leaving, doesn't skew it
            resolvedNetRates = ctx?.GetNetRatesPerGameSec();
            lingerStartTicks = Stopwatch.GetTimestamp();
            if (!linger) Exit();
        }

        // Keeps the match running so desync reports for the last frames arrive, and so the host's relay server outlives the clients
        void UpdateLinger()
        {
            float seconds = SecondsSince(lingerStartTicks);
            if (seconds < LingerSeconds) return;

            if (isAutomated && playerIndex == 0 && seconds < LingerSeconds + HostMaxWaitForClientsSeconds && ctx != null
                && ctx.match.players.Any(p => !p.isBot && p.id != ctx.match.mainPlayerId && !p.disconnected))
            {
                return;
            }

            Exit();
        }

        void Exit()
        {
            TestScenarioStatus status = result!.Value;
            if (status.outcome == TestScenarioOutcome.Pass && !test.allowDesync && ctx?.desyncDetected == true)
            {
                status = TestScenarioStatus.Fail($"desync detected at frame {ctx.match.desyncFrameNum}");
            }

            if (ctx != null)
            {
                string rates = resolvedNetRates is (float sentRate, float receivedRate)
                    ? $"sentPerGameSec={sentRate:0} receivedPerGameSec={receivedRate:0}"
                    : "rates=n/a (ended before frame " + MatchTestContext.NetRateStartFrame + ")";
                Logger.Log($"{LogPrefix} STATS {label} frames={ctx.elapsedFrames} {rates} relayPingMs={ctx.match.mainPlayer.ping?.ToString() ?? "n/a"}");
            }

            bool passed = status.outcome == TestScenarioOutcome.Pass;
            Logger.Log(passed ? $"{LogPrefix} PASS {label}" : $"{LogPrefix} FAIL {label}: {status.failure}");
            Match.current?.world?.hud.SetAlert1($"{(passed ? "PASS" : "FAIL")} {label}", 300);
            done = true;
            exitCode = passed ? 0 : 1;

            bool isDeparting = test.departure?.playerIndex == playerIndex;
            if (!isAutomated && !isDeparting) return;

            // Leave cleanly so the others see a departure instead of waiting on a timeout, and give the goodbye packets time to go out
            Match.current?.Leave("", !isAutomated);
            exitTicks = Stopwatch.GetTimestamp();
        }

        void UpdateExit()
        {
            if (SecondsSince(exitTicks) >= LeaveFlushSeconds)
            {
                Environment.Exit(exitCode);
            }
        }

        static float SecondsSince(long ticks)
        {
            return (Stopwatch.GetTimestamp() - ticks) / (float)Stopwatch.Frequency;
        }
    }
}
