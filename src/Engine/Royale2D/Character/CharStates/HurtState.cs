namespace Royale2D
{
    public class HurtState : CharState
    {
        public FdPoint recoilVel;
        readonly int flinchTime;

        public HurtState(Character character, FdPoint recoilUnitVec) : base(character)
        {
            baseSpriteName = "char_hurt";
            recoilVel = recoilUnitVec * 2;
            flinchTime = character.ScaleFlinchTime(15);
            intangible = true;
            canEnterAsBunny = true;
            enterVoiceSound = "flinch";
        }

        public override void OnEnter()
        {
            base.OnEnter();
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
