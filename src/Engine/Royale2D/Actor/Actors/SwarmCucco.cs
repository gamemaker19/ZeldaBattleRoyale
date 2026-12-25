namespace Royale2D
{
    // Flies across a circle around the provoker, through its center, ignoring walls, then vanishes.
    // Hurts the provoker and their enemies, but not their allies
    public class SwarmCucco : Actor
    {
        public const int SwarmRadius = 176;
        static readonly Fd SwarmSpeed = Fd.New(2, 50);
        const int ShadowYOffset = 32;

        BoneFormComponent boneFormComponent;
        FdPoint vel;
        Fd distLeft;

        public SwarmCucco(Actor creator, Character provoker, FdPoint center) : base(creator, center, "cucco_fly")
        {
            Fd angle = rng.RandomRange(0, 359);
            FdPoint dir = new FdPoint(NetcodeSafeMath.CosD(angle), NetcodeSafeMath.SinD(angle));
            pos = center + dir * SwarmRadius;
            vel = dir * -SwarmSpeed;
            distLeft = SwarmRadius * 2;
            xDir = vel.x < 0 ? -1 : 1;

            AddComponent(new ColliderComponent(this, isDamager: true, isWallCollider: false));
            AddComponent(new DamagerComponent(this, DamagerType.cuccoSwarm, provoker));
            AddComponent(new ShadowComponent(this, ShadowType.Large, yOffset: ShadowYOffset));
            boneFormComponent = AddComponent(new BoneFormComponent(this, AddComponent(new PoofComponent(this))));
            renderFxAbove = true;
            PlaySound("cucco");
        }

        // Sides with the provoker's allies, who it spares, while attacking the provoker like an enemy would
        public override bool AttacksOwner()
        {
            return true;
        }

        public override string GetSpriteNameToUse()
        {
            return boneFormComponent.GetSpriteName(base.GetSpriteNameToUse());
        }

        public override void Update()
        {
            base.Update();
            pos += vel;
            distLeft -= SwarmSpeed;
            if (distLeft <= 0) DestroySelf();
        }
    }
}
