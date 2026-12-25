namespace Royale2D
{
    // Charts for how much bot work is running, drawn as their own column next to the main perf charts.
    // Adding one is a field, a line in Record and an entry in charts
    public class BotLoadPerfMetrics
    {
        public bool enabled;

        readonly PerfMetric<float> activeBotsPM = CreateCount("Active Bots");
        readonly PerfMetric<float> smartBotsPM = CreateCount("Smart Bots");
        readonly PerfMetric<float> smartTargetPM = CreateCount("Smart Target");
        readonly PerfMetric<float> skippedBotsPM = CreateCount("Skipped Bots");
        readonly PerfMetric<float> queueSizePM = CreateCount("Bot Queue");
        readonly PerfMetric<float> smartQueueWaitPM = new() { label = "Smart Wait", averageFormat = "0", displayLatestValue = true };
        readonly PerfMetric<float>[] charts;

        public BotLoadPerfMetrics()
        {
            charts = [activeBotsPM, smartBotsPM, smartTargetPM, skippedBotsPM, queueSizePM, smartQueueWaitPM];
        }

        static PerfMetric<float> CreateCount(string label)
        {
            return new PerfMetric<float> { label = label, valueSuffix = "", averageFormat = "0", displayLatestValue = true };
        }

        public void Record(World? world)
        {
            if (!enabled) return;

            int activeBots = 0;
            int smartBots = 0;
            if (world != null)
            {
                foreach (Character character in world.characters)
                {
                    if (!character.player.isBot || character.isDestroyed || !character.IsAlive()) continue;
                    activeBots++;
                    if (character.bot.isSmart) smartBots++;
                }
            }

            activeBotsPM.AddValue(activeBots);
            smartBotsPM.AddValue(smartBots);
            smartTargetPM.AddValue(Debug.main?.forcedSmartBotCount ?? world?.botGovernor.smartBotCount ?? 0);
            skippedBotsPM.AddValue(world?.botUpdater.skippedLastStep ?? 0);
            queueSizePM.AddValue(world?.botWorkScheduler.QueueSize ?? 0);
            smartQueueWaitPM.AddValue(world?.botWorkScheduler.highPriorityWaitMs ?? 0);
        }

        public int chartCount => enabled ? charts.Length : 0;

        // Stacked downward from y. Returns the y below the last one
        public int Render(Drawer drawer, int x, int y, int width, int height, int gap)
        {
            if (!enabled) return y;

            foreach (PerfMetric<float> chart in charts)
            {
                chart.Render(drawer, x, y, width, height);
                y += height + gap;
            }
            return y;
        }
    }
}
