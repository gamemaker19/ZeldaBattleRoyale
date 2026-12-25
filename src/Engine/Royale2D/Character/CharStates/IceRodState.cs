namespace Royale2D
{
    public class IceRodState : CharState
    {
        public const int MagicCost = 4;

        public IceRodState(Character character) : base(character)
        {
            baseSpriteName = "char_icerod";
            softCollidable = true;
            idleOnAnimEnd = true;
            enterSound = "ice rod";
            enterVoiceSound = "ice";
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
            return Projectiles.CreateIceRodProj(character);
        }
    }
}
