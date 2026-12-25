namespace Royale2D
{
    // One online match test. Every process in the match builds it from its name and runs the same configure and check,
    // so world-affecting debug settings always match across processes
    public class MatchTest
    {
        // Total game processes: one host plus clients
        public int playerCount = 2;
        public int cpuCount;
        // Applied to Debug in every process before the match starts
        public Action<Debug>? configure;
        // Called every world frame while the test runs. Returning Pending at the timeout fails the test
        public required Func<MatchTestContext, TestScenarioStatus> check;
        // World seconds
        public int timeoutSeconds = 120;
        // The orchestrator kills every process and fails the test if they haven't all exited by then
        public int wallClockTimeoutSeconds = 180;
        // When false, any desync the relay server reports fails the test
        public bool allowDesync;
        public MatchTestDeparture? departure;
        // The host kicks the client with the highest player id at this frame
        public int? kickFrame;
        // The client with the second highest player id dies at this frame, on every process
        public int? killFrame;
        // From this frame, the killed client gets no inputs until a player departs, so it misses some of theirs. It passes once that makes it leave
        public int? killedClientLagFrame;
        // The process with this player index changes its own world state at this frame, so the relay server should detect a desync
        public int? desyncInjectFrame;
        public int desyncInjectPlayerIndex = 1;
    }

    // A process that leaves the match partway through
    public class MatchTestDeparture
    {
        public int playerIndex;
        public int frame;
    }
}
