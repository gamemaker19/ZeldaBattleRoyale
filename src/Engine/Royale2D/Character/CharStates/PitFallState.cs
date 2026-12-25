namespace Royale2D
{
    public class PitFallState : CharState
    {
        FdPoint lastLandPos;
        int state;

        public PitFallState(Character character, FdPoint lastLandPos) : base(character)
        {
            baseSpriteName = "char_fall";
            immuneToBurn = true;
            banPickups = true;
            this.lastLandPos = lastLandPos;
            idleOnAnimEnd = false;
            canEnterAsBunny = true;
            enterVoiceSound = "pit";
        }

        public override void Update()
        {
            base.Update();

            if (state == 0)
            {
                if (character.IsAnimOver())
                {
                    visible = false;
                    state = 1;
                    time = 0;
                }
            }
            else if (state == 1)
            {
                if (time > 7)
                {
                    character.damagableComponent.ApplyDamage(Damagers.damagers[DamagerType.pit], null, null);
                    state = 2;
                }
            }
            else if (state == 2)
            {
                // Damage resolves at the end of the frame, so if it was fatal we're in DieState by now and never get here
                visible = true;
                character.pos = lastLandPos;
                character.StartHazardRespawnInvuln();
                character.ChangeState(new IdleState(character));
            }
        }

        public override void OnEnter()
        {
            character.RefreshSprite();
            character.spriteInstance.Reset();
            character.ResetComponent(new VelComponent(character), out character.velComponent);
            character.ResetComponent(new ZComponent(character), out character.zComponent);

            character.colliderComponent.disabled = true;
            character.wadeComponent.disabled = true;
            character.RemoveBryanaRing();
            character.shadowComponent.disabled = true;
            character.PlaySound("char falls");
        }

        public override void OnExit()
        {
            base.OnExit();
            character.colliderComponent.disabled = false;
            character.wadeComponent.disabled = false;
            character.shadowComponent.disabled = false;
        }

        public override bool CanChangeFrom(CharState oldState)
        {
            return oldState is not PitFallState && oldState is not FallState;
        }

        public override bool CanChangeTo(CharState newState)
        {
            return newState is IdleState || newState is DeathState;
        }
    }
}
