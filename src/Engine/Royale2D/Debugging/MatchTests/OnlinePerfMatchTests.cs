namespace Royale2D
{
    // Online stress tests to profile, usually launched with ROYALE2D_DEBUG_SCENARIO=MatchTest:<name> so the profiled exe is the host
    // (see DebugLaunchScenario.cs). Everyone is unkillable so the load stays steady, and the seed is fixed so runs are comparable.
    // Each passes once it has run PerfSeconds, or until just after the frame time window if one is set, failing only on desyncs or hangs
    public class OnlinePerfMatchTests : MatchTestSuite
    {
        public override string name => "onlineperf";

        public override List<Func<MatchTest>> GetTests() =>
        [
            PerfCrowdedMatch,
            PerfFourPlayers,
            PerfEightPlayers,
            StressFullMatch,
        ];

        const int PerfSeconds = 30;
        const int StressSeconds = 120;

        // A full 100 player match played like a real one, battle bus, storm and deaths included: 8 windows, every human on bot
        // takeover, and 92 CPU bots, whose inputs the host sends to the 7 others. For bandwidth and load at full size. Fixed seed so
        // runs are comparable. Passes once it has run StressSeconds, failing only on desyncs or hangs
        public MatchTest StressFullMatch() => new()
        {
            playerCount = 8,
            cpuCount = 92,
            configure = debug =>
            {
                debug.quickStartRngSeed = 1;
                debug.autoBotTakeover = true;
            },
            timeoutSeconds = 600,
            // 8 windows simulating 100 characters on one machine can run well under full speed
            wallClockTimeoutSeconds = StressSeconds * 4 + 120,
            check = ctx => ctx.elapsedSeconds >= StressSeconds ? TestScenarioStatus.Pass : TestScenarioStatus.Pending,
        };

        // The host runs every CPU bot's AI, so this mostly stresses the host
        public MatchTest PerfCrowdedMatch() => CreatePerfTest(playerCount: 2, cpuCount: 28);

        public MatchTest PerfFourPlayers() => CreatePerfTest(playerCount: 4, cpuCount: 12);

        // No CPU bots, so the load is mostly input syncing and relaying between many processes
        public MatchTest PerfEightPlayers() => CreatePerfTest(playerCount: 8, cpuCount: 0);

        static MatchTest CreatePerfTest(int playerCount, int cpuCount) => new()
        {
            playerCount = playerCount,
            cpuCount = cpuCount,
            configure = debug =>
            {
                debug.SetQuickStartFromCsv(Debug.DebugSpot.OpenArea);
                debug.quickStartRngSeed = 1;
                debug.autoBotTakeover = true;
                debug.unkillable = true;
                debug.freezeStorm = true;
                debug.debugItems = [ItemType.sword1];
            },
            timeoutSeconds = 600,
            wallClockTimeoutSeconds = PerfSeconds + 120,
            check = ctx => ctx.elapsedSeconds >= GetRunSeconds() ? TestScenarioStatus.Pass : TestScenarioStatus.Pending,
        };

        static int GetRunSeconds()
        {
            Debug? debug = Debug.main;
            if (debug == null || debug.frameTimeRecordSeconds <= 0) return PerfSeconds;
            return Math.Max(PerfSeconds, debug.frameTimeRecordSkipSeconds + debug.frameTimeRecordSeconds + 1);
        }
    }
}
