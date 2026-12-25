namespace Royale2D
{
    // A paid round of targets for the section. Only one round runs at a time
    public class ShootingGallery
    {
        public const int Price = 20;
        public const int ArrowsGiven = 10;
        const int TargetCount = 10;
        const int FramesBetweenTargets = 2 * 60;
        const int TargetY = 56;

        readonly WorldSection section;
        int targetsLeft;
        int framesUntilNextTarget;
        ShootingTarget? lastTarget;

        public bool isRunning => targetsLeft > 0 || lastTarget?.isDestroyed == false;

        public ShootingGallery(WorldSection section)
        {
            this.section = section;
        }

        public void Start()
        {
            targetsLeft = TargetCount;
            framesUntilNextTarget = 1;
        }

        public void Update()
        {
            if (targetsLeft == 0) return;

            framesUntilNextTarget--;
            if (framesUntilNextTarget > 0) return;

            lastTarget = new ShootingTarget(section, new FdPoint(section.pixelWidth, TargetY));
            targetsLeft--;
            framesUntilNextTarget = FramesBetweenTargets;
        }
    }
}
