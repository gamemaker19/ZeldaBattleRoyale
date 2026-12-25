namespace Royale2D
{
    public class WinState : CharState
    {
        public WinState(Character character) : base(character)
        {
            baseSpriteName = "char_win";
            immuneToBurn = true;
            canEnterAsBunny = true;
            intangible = true;
            bunnyImmune = true;
            noLowHpSound = true;
            softCollidable = true;
            enterVoiceSound = "win";
        }

        public override void Update()
        {
            base.Update();
        }

        public override void OnExit()
        {
        }

        public override bool CanChangeFrom(CharState oldState)
        {
            return oldState.canTransitionToWinState;
        }
    }
}
