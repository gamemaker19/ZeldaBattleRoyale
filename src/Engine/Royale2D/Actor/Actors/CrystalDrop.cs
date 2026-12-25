namespace Royale2D
{
    // A crystal that fell from the sky, broken open for loot with the action button. See CrystalBreakState
    public class CrystalDrop : Actor
    {
        public const string SpriteName = "crystal";
        // More often than dig spots, less than a fairy's heal
        const int SparkleInterval = 8;
        // Within the crystal sprite, from its center
        const int SparkleSpreadX = 5;
        const int SparkleSpreadY = 7;
        // Sparkles keep going this long into growing, then stop
        const int SparkleFramesAfterGrow = 30;

        public ZComponent zComponent;
        public ShadowComponent shadowComponent;
        // Whoever is breaking it open, holding it overhead
        public Character? breaker;
        // While it's growing in a break, in world frames
        public int? growStartFrame;

        public CrystalDrop(WorldSection section, FdPoint pos) : base(section, pos, SpriteName)
        {
            ColliderComponent colliderComponent = AddComponent(new ColliderComponent(this));
            colliderComponent.disableActorCollisionChecks = true;
            shadowComponent = AddComponent(new ShadowComponent(this, ShadowType.Small));
            AddComponent(new WadeComponent(this));
            // Falls from the same height and draws above the map like a landing character, bouncing once
            zComponent = AddComponent(new ZComponent(this, startZ: ZComponent.FallThroughStartZ, useGravity: true, bounce: true));
            renderAirborneAbove = true;
        }

        public override void Update()
        {
            base.Update();
            // Above everything while being broken open
            renderFxAbove = breaker != null;
            zLayerOffset = renderFxAbove ? ZIndex.LayerOffsetEverythingAbove : ZIndex.LayerOffsetActor;
            UpdateSparkles();
        }

        // Cosmetic, so only where the local camera is. Once per step, like dig spot sparkles, so the rate doesn't depend on frame rate
        void UpdateSparkles()
        {
            if (growStartFrame is int startFrame && world.frameNum - startFrame >= SparkleFramesAfterGrow) return;
            if (world.frameNum % SparkleInterval != 0 || world.camera.section != section || !world.camera.enabled) return;

            FdPoint sparklePos = GetRenderPos().AddXY(Helpers.RandomRange(-SparkleSpreadX, SparkleSpreadX), Helpers.RandomRange(-SparkleSpreadY, SparkleSpreadY));
            SparkleParticle.Spawn(this, sparklePos, "sword_sparkle", host: this);
        }

        public bool CanBeBroken()
        {
            return breaker == null && !isDestroyed && zComponent.HasLanded();
        }
    }
}
