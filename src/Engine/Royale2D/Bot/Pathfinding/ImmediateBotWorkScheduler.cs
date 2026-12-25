namespace Royale2D
{
    // No-op scheduler: BotPathfindingQueries runs inline/synchronously whenever this scheduler is active.
    public class ImmediateBotWorkScheduler : IBotWorkScheduler
    {
        public ImmediateBotWorkScheduler(World world)
        {
        }

        public int QueueSize => 0;

        // Nothing waits, the work runs inline on the main thread, where the bots' frame budget covers it
        public float highPriorityWaitMs => 0;

        public void Start()
        {
        }

        public void Stop()
        {
        }

        public void Update()
        {
        }
    }
}
