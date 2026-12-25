namespace Royale2D
{
    public class FireRodState : CharState
    {
        public const int MagicCost = 4;

        public FireRodState(Character character) : base(character)
        {
            baseSpriteName = "char_firerod";
            softCollidable = true;
            idleOnAnimEnd = true;
            enterSound = "fire rod";
            enterVoiceSound = "fire";
            magicCost = MagicCost;
            // Fired on the fourth frame of the animation
            pivotFrames = 8;
        }

        public override void Update()
        {
            base.Update();
        }

        public override Actor? GetProj(FdPoint pos, Direction dir)
        {
            return Projectiles.CreateFireRodProj(character);
        }

        public override bool CanChangeFrom(CharState oldState)
        {
            return oldState is IdleState;
        }
    }
}
