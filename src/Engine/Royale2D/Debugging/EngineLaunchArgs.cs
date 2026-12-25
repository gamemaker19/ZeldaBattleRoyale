namespace Royale2D
{
    public class EngineLaunchArgs
    {
        public QuickStartType QuickStartType;
        public int CpuCount;
        public int AutoStartPlayerCount;
        public int? WindowX;
        public int? WindowY;
        // The window's inside size, i.e. to fit a grid cell. The window fills it at any scale
        public uint? WindowWidth;
        public uint? WindowHeight;
        // Set for each process of a match test (see MatchTestRunner)
        public string? MatchTestName;
        public int PlayerIndex;
        // Launched by MatchTestOrchestrator rather than TemplateRunMatchTest, so it skips RunDebugScenario and exits when done
        public bool MatchTestAutomated;
        // Set for each run launched by BotStuckOrchestrator, in its env var format (see BotStuckConfig)
        public string? BotStuckSettings;
        public int BotStuckRunIndex;
        // Set for each match launched by BotDeathOrchestrator, in its env var format (see BotDeathConfig)
        public string? BotDeathSettings;
        public int BotDeathMatchIndex;
    }

    public enum QuickStartType
    {
        None,
        Offline,
        Host,
        Client,
        HostIfDebugging,    // If using this, press Ctrl+F5 initially to start as client, then F5 to start as host with debugging
        ClientIfDebugging,  // If using this, press Ctrl+F5 initially to start as host, then F5 to start as client with debugging
        Replay
    }
}
