namespace Royale2D
{
    public class Fairy : Actor
    {
        public static readonly int HealthGain = Damager.GetDamageFromStr("3.5");

        public ColliderComponent colliderComponent;
        public VelComponent velComponent;
        public WanderComponent wanderComponent;

        public Fairy(WorldSection section, FdPoint pos, bool shouldFade, FdPoint? initDir = null) : base(section, pos, "fairy")
        {
            colliderComponent = AddComponent(new ColliderComponent(this));
            colliderComponent.ignoreProjFlyOverTiles = true;
            AddComponent(new ShadowComponent(this, ShadowType.Small));
            AddComponent(new CollectableComponent(this, shouldFade, delay: 10, healthGain: HealthGain));
            AddComponent(new ZComponent(this, 6));
            velComponent = AddComponent(new VelComponent(this));
            wanderComponent = AddComponent(new WanderComponent(this, colliderComponent, maxStrayDist: 20, initDir: initDir));
        }

        public override bool TryPowderTransform()
        {
            new Bee(section, pos, null);
            DestroySelf();
            return true;
        }

        public static void OnUseBottledFairy(Character character)
        {
            FdPoint pos = character.GetCenterPos() + character.directionComponent.ForwardFdVec(12);
            new Fairy(character.section, pos, true, initDir: Helpers.DirToFdVec(character.dir));
            if (PlaytestFlags.FairyReleaseLock) character.ChangeState(new FairyReleaseState(character));
        }
    }
}
