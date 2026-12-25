namespace Royale2D
{
    public class StunState : CharState
    {
        public FdPoint recoilVel;
        public Fd distTravelled;
        public const int DefaultStunTime = 60;
        public int stunTime { get; private set; }
        public int framesLeft => stunTime - time;
        // Stunned while swimming, so it shakes on the water looking like the swimmer, and goes back to swimming after
        public bool inWater { get; private set; }

        public StunState(Character character, FdPoint recoilUnitVel, int stunTime = DefaultStunTime) : base(character)
        {
            this.stunTime = character.ScaleStatusEffectTime(stunTime);
            inWater = character.IsOnDeepWater();
            baseSpriteName = inWater ? SwimState.SpriteName : "char_idle";
            // Like swimming, which a bunny can't do. Quake reapplies every frame, so this stops its bunnify landing once stunned
            bunnyImmune = inWater;
            softCollidable = true;
            enterSound = "enemy hit";
            enterVoiceSound = "stun";
            recoilVel = recoilUnitVel * 2;
            canEnterAsBunny = true;
            statusEffect = true;
        }

        public override void Update()
        {
            base.Update();

            distTravelled += recoilVel.Magnitude();
            if (distTravelled > PlaytestFlags.StunKnockbackDist)
            {
                recoilVel = FdPoint.Zero;
            }

            character.PushMove(recoilVel);
            if (inWater) SwimState.HoldStill(character);

            // Recovers into a swim when in water, see Character.ChangeState
            if (time > stunTime)
            {
                character.ChangeState(new IdleState(character));
            }
        }

        // Restarts the stun without re-entering the state, so the enter sound and shake don't retrigger
        public void ResetStunTime(int stunTime)
        {
            this.stunTime = character.ScaleStatusEffectTime(stunTime);
            time = 0;
        }

        public override void OnEnter()
        {
            base.OnEnter();
            character.shakeComponent.disabled = false;
            if (inWater) SwimState.SetSwimmerLook(character, true);
        }

        public override void OnExit()
        {
            base.OnExit();
            character.shakeComponent.disabled = true;
            if (inWater) SwimState.SetSwimmerLook(character, false);
        }

        /*
        public override bool CanChangeFrom(CharState oldState)
        {
            return oldState is IdleState;
        }
        */
    }
}
