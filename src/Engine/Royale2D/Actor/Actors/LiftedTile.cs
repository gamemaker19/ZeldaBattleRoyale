namespace Royale2D
{
    // Generic actor for things like rocks, bushes, signs, etc after they are picked up and can be thrown
    public class LiftedTile : Actor
    {
        public Character owner;
        public ZComponent zComponent;
        public VelComponent velComponent;
        public DamagerComponent damagerComponent;
        public ColliderComponent colliderComponent;
        public LiftableComponent liftableComponent;
        const int BurnOutFrames = 120;
        // Frames until a burning bush burns away, wherever it is. The carrier goes back to idle, see LiftState
        int? burnOutTime;
        bool burnOutTimeResetOnThrow;

        // A bush lifted while on fire keeps burning, and its throw sets whoever it hits alight
        public LiftedTile(Character owner, FdPoint pos, TileClump tileClump, bool isBurning = false) : base(owner, pos, Assets.GetMapSpriteName(tileClump.liftSprite))
        {
            string fadeSpriteName = tileClump.GetBreakSpriteName();
            colliderComponent = AddComponent(new ColliderComponent(this, true, true, hitboxOverride: GetHitbox(tileClump), wallHitboxOverride: GetWallHitbox(tileClump)), true);
            zComponent = AddComponent(new ZComponent(this));
            velComponent = AddComponent(new VelComponent(this));
            AddComponent(new ShadowComponent(this, ShadowType.Large, disabled: true));
            DamagerType damagerType = isBurning ? DamagerType.burningBush : tileClump.liftDamagerType;
            damagerComponent = AddComponent(new DamagerComponent(this, damagerType, owner), true);
            if (isBurning)
            {
                // Only for the flame drawn on it, since it has nothing to hurt
                AddComponent(new BurnableComponent(this)).Burn(int.MaxValue, damagerType, owner);
                burnOutTime = BurnOutFrames;
            }
            liftableComponent = AddComponent(new LiftableComponent(this, zComponent, velComponent, colliderComponent, 3, 0, true, tileClump.isHeavy, fadeSpriteName, tileClump.breakSound));
            AddComponent(new ShieldableComponent(this, owner, false, velComponent));
            this.owner = owner;
        }

        // Engine side rather than in the lift sprites, which each map can override
        static IntRect GetHitbox(TileClump tileClump)
        {
            if (tileClump.HasTag(TileClumpTags.Bush)) return new IntRect(-7, -7, 7, 7);
            if (tileClump.HasTag(TileClumpTags.Rock)) return tileClump.isHeavy ? new IntRect(-12, -12, 12, 12) : new IntRect(-8, -7, 8, 8);

            // Pots, signs and anything else fill their clump
            int halfW = tileClump.cols * 4;
            int halfH = tileClump.rows * 4;
            return new IntRect(-halfW, -halfH, halfW, halfH);
        }

        // Much smaller than the hitbox so thrown objects don't snag on walls and corners
        static IntRect GetWallHitbox(TileClump tileClump)
        {
            int halfSize = tileClump.isHeavy ? 2 : 1;
            return new IntRect(-halfSize, -halfSize, halfSize, halfSize);
        }

        // Where it flies until it lands, since walls break it. Only thrown ones hurt
        public override void AddBotDanger(BotDangerZones botDangerZones)
        {
            if (!liftableComponent.isThrown) return;

            const int MaxFrames = 300;
            Fd z = zComponent.z;
            Fd zVel = zComponent.zVel;
            Fd zAcc = zComponent.GetZAcc();
            int framesLeft = 0;
            while ((zVel > 0 || z > 0) && framesLeft < MaxFrames)
            {
                zVel += zAcc;
                z += zVel;
                framesLeft++;
            }

            int distance = (velComponent.vel.Magnitude() * framesLeft).intVal;
            botDangerZones.Add(BotDangerZones.GetSweptRect(this, colliderComponent.GetColliderBoundingRect(), velComponent.vel, distance, true), damagerComponent);
        }

        public override void Update()
        {
            base.Update();
            if (burnOutTime == null || isDestroyed) return;
            // A fresh countdown once it leaves the hand, so a throw never burns out before it can land
            if (liftableComponent.isThrown && !burnOutTimeResetOnThrow)
            {
                burnOutTimeResetOnThrow = true;
                burnOutTime = BurnOutFrames;
            }
            burnOutTime--;
            if (burnOutTime <= 0)
            {
                DestroySelf();
            }
        }

        public override void OnShieldBlock()
        {
            liftableComponent.CheckDestroy();
        }
    }
}
