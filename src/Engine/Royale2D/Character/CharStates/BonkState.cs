namespace Royale2D
{
    public class BonkState : CharState
    {
        FdPoint dashUnitVelOnHit;
        bool isSmall;

        // isSmall halves the jump, for a quarter of the height and half the airtime, so half the distance
        public BonkState(Character character, FdPoint dashUnitVelOnHit, bool isSmall = false) : base(character)
        {
            baseSpriteName = "char_hurt";
            superArmor = true;
            this.dashUnitVelOnHit = dashUnitVelOnHit;
            this.isSmall = isSmall;
            enterVoiceSound = "bonk";
        }

        public override void Update()
        {
            base.Update();
            if (character.zComponent.HasLanded())
            {
                character.ChangeState(new IdleState(character));
            }
        }

        public override void OnExit()
        {
            base.OnExit();
            character.ResetComponent(new VelComponent(character), out character.velComponent);
        }

        public override void OnEnter()
        {
            base.OnEnter();
            // A bonk ends a held roll, so rolling again takes a fresh press
            character.rollHeldSinceRoll = false;

            character.PlaySound("ram");

            Fd zVel = isSmall ? Fd.New(0, 75) : Fd.New(1, 50);
            character.ResetComponent(new ZComponent(character, zVel: zVel, useGravity: true, playLandSound: true), out character.zComponent);
            character.ResetComponent(new VelComponent(character, dashUnitVelOnHit * -1, isCharPush: true), out character.velComponent);

            float shakeAmount = isSmall ? 0.5f : 1;
            float shakeX = dashUnitVelOnHit.x.abs > 0 ? shakeAmount : 0;
            float shakeY = dashUnitVelOnHit.y.abs > 0 ? shakeAmount : 0;
            character.cameraShakeComponent.Shake(shakeX, shakeY);
        }
    }
}
