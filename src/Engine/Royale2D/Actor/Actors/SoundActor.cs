namespace Royale2D
{
    public class SoundActor : Actor
    {
        // The time to live isn't super critical since SoundManager handles an actor removed from the world just fine
        const int DefaultFramesToLive = 4 * 60;

        int framesToLive;

        public SoundActor(WorldSection section, FdPoint pos, string soundName, int framesToLive = DefaultFramesToLive)
            : base(section, pos, "empty")
        {
            this.framesToLive = framesToLive;
            PlaySound(soundName);
        }

        public override void Update()
        {
            base.Update();

            framesToLive--;
            if (framesToLive <= 0)
            {
                DestroySelf();
            }
        }
    }
}
