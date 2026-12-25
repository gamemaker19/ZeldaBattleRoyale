namespace Royale2D
{
    // Sizes the smart bot count to what this machine keeps up with. Two signals mean it's struggling: bots skipped to stay in the
    // frame budget (see BotUpdater), which covers everything bots cost the main thread, physics from their fights included, and smart
    // bots' pathfinding waiting too long for a worker, so they'd act on stale paths. It cuts fast and grows slowly, with no cap.
    // Only the bot input owner runs bots, so it's only updated there. It never touches bots, BotPrioritizer reads smartBotCount
    public class BotGovernor
    {
        const int StartSmartBotCount = 10;
        const int MinSmartBotCount = 4;

        const float StrugglingSkipFraction = 0.1f;
        // Grows on how full frames are on average rather than on skips, since an occasional hitch from anything skips every bot that
        // step. Smart bots' physics and fights still raise the average, so growth stops before frames run late
        const float HeadroomWorkFraction = 0.7f;
        // How much each step moves the smoothed values, about a second's worth
        const float Smoothing = 1 / 60f;
        const float StrugglingSmartWaitMs = 300;
        const float HeadroomSmartWaitMs = 100;

        const int StrugglingFramesToCut = 30;
        const int CutCooldownFrames = 60;
        const int HeadroomFramesToGrow = 180;

        public int smartBotCount { get; private set; } = StartSmartBotCount;
        public float skipFraction { get; private set; }
        public float workFraction { get; private set; }

        readonly World world;
        int strugglingFrames;
        int headroomFrames;
        int framesSinceCut = CutCooldownFrames;

        public BotGovernor(World world)
        {
            this.world = world;
        }

        public void Update()
        {
            // Unbudgeted runs (tests, fast forward) keep the starting count, so they don't depend on the machine's speed
            if (!world.IsOfflineOrBotInputOwner() || Debug.main?.forcedSmartBotCount != null || Debug.main?.botsUnbudgeted == true) return;

            if (!Options.main.botThrottling)
            {
                // The option can be turned off mid match, after the count was cut
                smartBotCount = StartSmartBotCount;
                return;
            }

            BotUpdater botUpdater = world.botUpdater;
            float stepSkipFraction = botUpdater.botCountLastStep == 0 ? 0 : botUpdater.skippedLastStep / (float)botUpdater.botCountLastStep;
            skipFraction += (stepSkipFraction - skipFraction) * Smoothing;
            workFraction += (Game.lastFrameWorkFraction - workFraction) * Smoothing;
            float smartWaitMs = world.botWorkScheduler.highPriorityWaitMs;

            bool struggling = skipFraction > StrugglingSkipFraction || smartWaitMs > StrugglingSmartWaitMs;
            bool headroom = workFraction < HeadroomWorkFraction && smartWaitMs < HeadroomSmartWaitMs;
            strugglingFrames = struggling ? strugglingFrames + 1 : 0;
            headroomFrames = headroom ? headroomFrames + 1 : 0;
            framesSinceCut++;

            if (strugglingFrames >= StrugglingFramesToCut && framesSinceCut >= CutCooldownFrames && smartBotCount > MinSmartBotCount)
            {
                SetSmartBotCount(Math.Max(MinSmartBotCount, smartBotCount - Math.Max(1, smartBotCount / 5)), smartWaitMs);
                framesSinceCut = 0;
            }
            else if (headroomFrames >= HeadroomFramesToGrow && IsSmartBotCountReached())
            {
                SetSmartBotCount(smartBotCount + 1, smartWaitMs);
                headroomFrames = 0;
            }
        }

        // Only grows when the count is actually what limits smart bots, or it would creep up while range rules or a lack of
        // bots keep fewer smart, then let a burst of them turn smart at once
        bool IsSmartBotCountReached()
        {
            BotPrioritizer botPrioritizer = world.botPrioritizer;
            return botPrioritizer.currentSmartCount >= smartBotCount && smartBotCount < botPrioritizer.aliveBotCount;
        }

        void SetSmartBotCount(int count, float smartWaitMs)
        {
            // Shared.Logger.Log($"BotGovernor: smart {smartBotCount} -> {count} (skipped {skipFraction:P0}, frame work {workFraction:P0}, smart wait {smartWaitMs:0}ms)");
            smartBotCount = count;
        }
    }
}
