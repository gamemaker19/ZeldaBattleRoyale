namespace Royale2D
{
    public class ShakeComponent : Component
    {
        const int RngSeedSalt = 0x5AE4A;

        // Render-only, read through Actor.GetShakeOffset
        public FdPoint shakeAmount;
        readonly NetcodeSafeRng rng;

        public ShakeComponent(Actor actor, int seedOffset) : base(actor)
        {
            rng = new NetcodeSafeRng(actor.match.settings.rngSeed ^ RngSeedSalt ^ seedOffset);
        }

        public override void Update()
        {
            base.Update();
            shakeAmount = FdPoint.FromXY(rng.RandomRange(-1, 1), rng.RandomRange(-1, 1));
        }
    }
}
