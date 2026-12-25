namespace Royale2D
{
    // Stands still briefly after letting a bottled fairy out, see PlaytestFlags.FairyReleaseLock
    public class FairyReleaseState : CharState
    {
        const int Duration = 30;

        public FairyReleaseState(Character character) : base(character)
        {
            baseSpriteName = "char_idle";
            softCollidable = true;
            enterVoiceSound = "fairy";
        }

        public override void Update()
        {
            base.Update();
            if (time >= Duration)
            {
                character.ChangeState(new IdleState(character));
            }
        }
    }
}
