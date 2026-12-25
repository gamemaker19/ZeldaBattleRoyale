namespace Royale2D
{
    public class MagicPowderState : CharState
    {
        public const int MagicCost = 2;

        public MagicPowderState(Character character) : base(character)
        {
            baseSpriteName = "char_powder";
            softCollidable = true;
            enterSound = "magic powder 1";
            enterVoiceSound = "powder";
            idleOnAnimEnd = true;
            magicCost = MagicCost;
        }

        public override void Update()
        {
            base.Update();
        }

        public override Actor? GetProj(FdPoint pos, Direction dir)
        {
            return Projectiles.CreatePowderProj(character); 
        }

        public override bool CanChangeFrom(CharState oldState)
        {
            return oldState is IdleState;
        }
    }
}
