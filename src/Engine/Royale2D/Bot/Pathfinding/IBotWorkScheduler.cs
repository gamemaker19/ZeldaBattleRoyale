namespace Royale2D
{
    public interface IBotWorkScheduler
    {
        int QueueSize { get; }

        float highPriorityWaitMs { get; }

        void Start();

        void Stop();

        void Update();
    }
}
