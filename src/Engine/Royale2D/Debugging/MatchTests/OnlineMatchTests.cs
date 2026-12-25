namespace Royale2D
{
    // Whole online matches between bots (every human character runs bot takeover), checking they play out without desyncs or hangs
    public class OnlineMatchTests : MatchTestSuite
    {
        public override string name => "online";

        public override List<Func<MatchTest>> GetTests() =>
        [
            TestTwoPlayerMatchEnds,
            TestSlowConnectionMatchEnds,
            TestDesyncDetected,
            TestClientLeaves,
            TestFourPlayerBandwidth,
            TestBotsMakeProgress,
            TestHostKicksClient,
            TestLaggingDeadClientMissesDeparture,
        ];

        const int BotProgressSeconds = 45;

        // Per process, in bytes per game second. Set ~25% over measured rates, last measured at host ~7.2k sent / 5.7k received,
// clients ~5.9k / 6.5k.
        // The host sends more since it sends the bots' inputs. Raise them only for an intended increase
        const int MaxHostSentPerGameSec = 10000;
        const int MaxHostReceivedPerGameSec = 7000;
        const int MaxClientSentPerGameSec = 7000;
        const int MaxClientReceivedPerGameSec = 8500;

        const int DepartureFrame = 5 * 60;
        const int FramesToRunAfterDeparture = 10 * 60;

        public MatchTest TestTwoPlayerMatchEnds() => new()
        {
            playerCount = 2,
            cpuCount = 2,
            configure = ConfigureQuickFight,
            check = PassWhenMatchOver,
        };

        public MatchTest TestSlowConnectionMatchEnds() => new()
        {
            playerCount = 3,
            cpuCount = 1,
            configure = debug =>
            {
                ConfigureQuickFight(debug);
                // Hammers instead of swords, since two bots' swords can clang off each other forever. Hammers never run out, unlike the lamp
                debug.debugItems = [ItemType.hammer];
                debug.TemplateTestOnlineLag(SimulatedLag.Slow);
            },
            check = PassWhenMatchOver,
            wallClockTimeoutSeconds = 300,
        };

        // Canary for the desync checks every other test relies on: one process changes its own copy of the world, which must be caught
        public MatchTest TestDesyncDetected() => new()
        {
            playerCount = 2,
            configure = ConfigureQuickFight,
            desyncInjectFrame = 2 * 60,
            allowDesync = true,
            timeoutSeconds = 20,
            wallClockTimeoutSeconds = 60,
            check = ctx => ctx.desyncDetected ? TestScenarioStatus.Pass : TestScenarioStatus.Pending,
        };

        public MatchTest TestClientLeaves() => new()
        {
            playerCount = 3,
            cpuCount = 1,
            configure = ConfigureFight,
            departure = new() { playerIndex = 2, frame = DepartureFrame },
            timeoutSeconds = 60,
            check = ctx => CheckDeparture(ctx, PlayerDisconnectType.Left),
        };

        // Like TestClientLeaves, but the relay server drops the client, and the kicked process passes once it's been kicked
        public MatchTest TestHostKicksClient() => new()
        {
            playerCount = 3,
            cpuCount = 1,
            configure = ConfigureFight,
            kickFrame = DepartureFrame,
            timeoutSeconds = 60,
            check = ctx => CheckDeparture(ctx, PlayerDisconnectType.Kicked),
        };

        // A dead client, who no one waits on, falls far enough behind to miss some of a kicked player's last inputs. It must leave without
        // desyncing the two players still fighting
        public MatchTest TestLaggingDeadClientMissesDeparture() => new()
        {
            playerCount = 4,
            configure = debug =>
            {
                ConfigureFight(debug);
                debug.unkillable = true;
                debug.freezeStorm = true;
            },
            killFrame = DepartureFrame - 4 * 60,
            killedClientLagFrame = DepartureFrame - 2 * 60,
            kickFrame = DepartureFrame,
            timeoutSeconds = 60,
            wallClockTimeoutSeconds = 90,
            check = CheckLaggingDeadClientDeparture,
        };

        // Measured when the match ends, or at the cap if it's still going
        public MatchTest TestFourPlayerBandwidth() => new()
        {
            playerCount = 4,
            cpuCount = 4,
            configure = ConfigureFight,
            timeoutSeconds = 100,
            wallClockTimeoutSeconds = 150,
            check = ctx => ctx.IsMatchOver() || ctx.elapsedFrames >= 90 * 60 ? CheckBandwidth(ctx) : TestScenarioStatus.Pending,
        };

        // Two CPU bots start next to two idle humans, and must not get stuck (see BotStuckTracker) under online input delay.
        // Only the host tracks them, since only it runs the CPU bots' AI and knows what they're trying to do
        public MatchTest TestBotsMakeProgress()
        {
            BotStuckTracker? tracker = null;
            return new()
            {
                playerCount = 2,
                cpuCount = 2,
                configure = debug => debug.SetQuickStartFromCsv(Debug.DebugSpot.OpenArea),
                timeoutSeconds = BotProgressSeconds + 10,
                wallClockTimeoutSeconds = BotProgressSeconds + 60,
                check = ctx =>
                {
                    if (ctx.isHost)
                    {
                        tracker ??= new BotStuckTracker(ctx.world);
                        tracker.Update();
                        if (tracker.incidents.FirstOrDefault() is BotStuckIncident incident)
                        {
                            return TestScenarioStatus.Fail($"bot stuck: {incident.Describe(ctx.world.frameNum)}");
                        }
                    }
                    return ctx.elapsedFrames >= BotProgressSeconds * 60 ? TestScenarioStatus.Pass : TestScenarioStatus.Pending;
                },
            };
        }

        // Everyone starts together with a sword, so bots fight right away
        static void ConfigureFight(Debug debug)
        {
            debug.SetQuickStartFromCsv(Debug.DebugSpot.OpenArea);
            debug.autoBotTakeover = true;
            debug.debugItems = [ItemType.sword1];
        }

        // Also starts a small storm on everyone, so the match can't drag on
        static void ConfigureQuickFight(Debug debug)
        {
            ConfigureFight(debug);
            debug.debugStorm = true;
        }

        static TestScenarioStatus PassWhenMatchOver(MatchTestContext ctx)
        {
            return ctx.IsMatchOver() ? TestScenarioStatus.Pass : TestScenarioStatus.Pending;
        }

        // The departing process exits before its check runs, so this only runs on the others
        static TestScenarioStatus CheckDeparture(MatchTestContext ctx, PlayerDisconnectType expectedType)
        {
            List<SyncedPlayerData> departed = ctx.GetDepartedPlayers();
            if (departed.Count > 1) return TestScenarioStatus.Fail($"{departed.Count} players departed, expected 1");
            if (departed.Count == 0) return TestScenarioStatus.Pending;
            if (departed[0].disconnectType != expectedType)
            {
                return TestScenarioStatus.Fail($"departure was {departed[0].disconnectType}, expected {expectedType}");
            }

            // Keep going for a while, so the departed player's final inputs are agreed on and the match keeps running after them
            return ctx.elapsedFrames >= DepartureFrame + FramesToRunAfterDeparture ? TestScenarioStatus.Pass : TestScenarioStatus.Pending;
        }

        // Only resolves on the two players still fighting, since the kicked and lagging ones leave first
        static TestScenarioStatus CheckLaggingDeadClientDeparture(MatchTestContext ctx)
        {
            if (ctx.elapsedFrames < DepartureFrame + FramesToRunAfterDeparture) return TestScenarioStatus.Pending;

            List<PlayerDisconnectType> types = ctx.GetDepartedPlayers().Select(p => p.disconnectType).ToList();
            bool expected = types.Count == 2 && types.Contains(PlayerDisconnectType.Kicked) && types.Contains(PlayerDisconnectType.Disconnected);
            return expected ? TestScenarioStatus.Pass : TestScenarioStatus.Fail($"departures were [{string.Join(", ", types)}], expected one kicked and one disconnected");
        }

        static TestScenarioStatus CheckBandwidth(MatchTestContext ctx)
        {
            if (ctx.GetNetRatesPerGameSec() is not (float sentPerSec, float receivedPerSec))
            {
                return TestScenarioStatus.Fail($"match ended before frame {MatchTestContext.NetRateStartFrame}, too short to measure");
            }

            int maxSent = ctx.isHost ? MaxHostSentPerGameSec : MaxClientSentPerGameSec;
            int maxReceived = ctx.isHost ? MaxHostReceivedPerGameSec : MaxClientReceivedPerGameSec;

            List<string> failures = [];
            if (sentPerSec > maxSent) failures.Add($"sent {sentPerSec:0} bytes per game second, budget is {maxSent}");
            if (receivedPerSec > maxReceived) failures.Add($"received {receivedPerSec:0} bytes per game second, budget is {maxReceived}");
            return TestScenarioStatus.FromFailures(failures);
        }
    }
}
