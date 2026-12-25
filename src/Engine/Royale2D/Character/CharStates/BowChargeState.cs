using Shared;

namespace Royale2D
{
    // Entered by keeping the item key held after a bow shot. Releasing it changes back to BowState, which fires the next arrow,
    // charged if held long enough. Releasing right away lowers the bow instead, so a press held a bit long doesn't fire a surprise second arrow
    public class BowChargeState : CharState
    {
        const int ChargeTime = 60;
        const int CancelTime = 20;
        const int SparkleTravelDist = 14;    // About one arrow length

        public bool isSilver;
        int particleTime;
        bool particleAlt;

        public BowChargeState(Character character, bool isSilver) : base(character)
        {
            this.isSilver = isSilver;
            baseSpriteName = "char_bow_charge";
            canTransitionToWinState = true;
            softCollidable = true;
            canLedgeJump = true;
            strafe = true;
        }

        public override void Update()
        {
            base.Update();

            particleTime++;
            if (particleTime > 6)
            {
                particleTime = 0;
                particleAlt = !particleAlt;
                Direction direction = character.directionComponent.direction;
                FdPoint tipPos = character.pos + GetArrowTipOffset(direction).ToFdPoint();
                // Like spin charge, the sparkle travels from the back of the arrow to its tip as it charges
                int distBehindTip = SparkleTravelDist - (MyMath.ClampMax(time, ChargeTime) * SparkleTravelDist) / ChargeTime;
                FdPoint sparklePos = tipPos - character.directionComponent.ForwardFdVec(distBehindTip);
                int shakeOffset = particleAlt ? -2 : 2;
                bool vertical = direction is Direction.Up or Direction.Down;
                IntPoint shake = vertical ? new IntPoint(shakeOffset, 0) : new IntPoint(0, shakeOffset);
                SparkleParticle.Spawn(character, sparklePos + shake.ToFdPoint(), "sword_sparkle");
                if (IsCharged() && !once)
                {
                    once = true;
                    character.PlayVoice("charge");
                    new Anim(character, tipPos, "spin_particle_ready");
                }
            }

            if (!input.IsHeld(useControl) || time >= PlaytestFlags.BowChargeMaxHoldFrames)
            {
                if (time < CancelTime || !character.ChangeState(new BowState(character, isSilver, fromBowCharge: true, charged: IsCharged()) { useControl = useControl }))
                {
                    character.ChangeState(new IdleState(character));
                }
            }
        }

        // Letting go can fire right away
        public override void AddBotDanger(BotDangerZones botDangerZones)
        {
            BowState.AddArrowLaneBotDanger(botDangerZones, character, isSilver, IsCharged());
        }

        bool IsCharged()
        {
            return time > ChargeTime;
        }

        // Where the nocked arrow drawbox's tip is in the char_bow_charge sprites
        static IntPoint GetArrowTipOffset(Direction direction)
        {
            return direction switch
            {
                Direction.Up => new IntPoint(-5, -16),
                Direction.Left => new IntPoint(-15, 2),
                Direction.Right => new IntPoint(15, 2),
                _ => new IntPoint(2, 13),
            };
        }

        public override bool CanChangeFrom(CharState oldState)
        {
            return oldState is BowState || oldState is LedgeJumpState;
        }

        public override InputMoveData? MoveCode()
        {
            return BasicWalkMoveCode();
        }
    }
}
