namespace Royale2D
{
    // Knockback from a damageless punch, half a hurt's recoil. Not intangible, so real attacks can still land during it
    public class PunchedState : CharState
    {
        const int KnockbackTime = 7;
        FdPoint recoilVel;
        readonly int flinchTime;

        public PunchedState(Character character, FdPoint recoilUnitVec) : base(character)
        {
            baseSpriteName = "char_hurt";
            recoilVel = recoilUnitVec * 2;
            flinchTime = character.ScaleFlinchTime(KnockbackTime);
            canEnterAsBunny = true;
            enterVoiceSound = "punched";
        }

        public override void Update()
        {
            base.Update();
            character.PushMove(recoilVel);
            if (time > flinchTime)
            {
                character.ChangeState(new IdleState(character));
            }
        }
    }
}
