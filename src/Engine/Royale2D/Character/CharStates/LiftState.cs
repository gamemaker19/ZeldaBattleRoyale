namespace Royale2D
{
    public class LiftState : CharState
    {
        bool thrown;
        const int BurningHeldFramesToBurn = 60;
        int burningHeldFrames;
        public LiftableComponent liftedActorComponent;

        public Actor liftedActor => liftedActorComponent.actor;
        // Done lifting and not yet throwing, the only time a throw can be started
        public bool isCarrying => baseSpriteName == "char_carry";

        public LiftState(Character character, LiftableComponent liftedActorComponent) : base(character)
        {
            this.liftedActorComponent = liftedActorComponent;
            canLedgeJump = true;
            keepsCape = true;

            baseSpriteName = "char_lift";
            canTransitionToWinState = true;
            enterSound = "lift";
            enterVoiceSound = "lift";
        }

        public override void Update()
        {
            base.Update();

            if (liftedActor.isDestroyed)
            {
                character.charState = new IdleState(character);
                return;
            }

            UpdateBurnFromHeld();

            if (baseSpriteName == "char_lift")
            {
                if (character.IsAnimOver())
                {
                    baseSpriteName = "char_carry";
                    softCollidable = true;
                    liftedActorComponent.OnLiftAnimDone();
                }
            }
            else if (baseSpriteName == "char_carry")
            {
                if (input.IsPressed(Control.Action) && !character.damagableComponent.preventAttack)
                {
                    baseSpriteName = "char_throw";
                }
            }
            else if (baseSpriteName == "char_throw")
            {
                if (!thrown)
                {
                    // Went through an entrance on the frame the throw started
                    if (character.damagableComponent.preventAttack)
                    {
                        baseSpriteName = "char_carry";
                        return;
                    }

                    thrown = true;
                    liftedActorComponent.Throw(character, character.directionComponent.ForwardUnitIntVec());
                }

                if (character.IsAnimOver())
                {
                    character.ChangeState(new IdleState(character));
                    return;
                }
            }
        }

        // Holding something on fire for too long sets the carrier alight too, unless their gloves protect them. Only once they're
        // not already burning, since re-burning every frame would keep restarting the burn before it ever ticks
        void UpdateBurnFromHeld()
        {
            if (thrown || character.inventory.HasGlove() || liftedActor.GetComponent<BurnableComponent>() is not BurnableComponent heldBurn || heldBurn.burnTime <= 0)
            {
                burningHeldFrames = 0;
                return;
            }

            burningHeldFrames++;
            if (burningHeldFrames >= BurningHeldFramesToBurn && character.burnableComponent.burnTime <= 0 && heldBurn.damagerType is DamagerType damagerType)
            {
                burningHeldFrames = 0;
                // Credited to no one when they lit it themselves, since self hits are ignored and the burn would never hurt
                Character? arsonist = heldBurn.arsonist == character ? null : heldBurn.arsonist;
                character.burnableComponent.Burn(BurnableComponent.GetBurnTime(1), damagerType, arsonist);
            }
        }

        public override void OnEnter()
        {
            base.OnEnter();
            character.parentComponent.AddChild(liftedActor, ParentPosition.FirstPOI, "bush");
            liftedActorComponent.Lift();
        }

        public override void OnExit()
        {
            base.OnExit();
            if (!thrown)
            {
                thrown = true;
                liftedActorComponent.Drop(character);
            }
        }

        public override bool CanChangeFrom(CharState oldState)
        {
            return oldState is IdleState || oldState is LedgeJumpState || oldState is BushHideState;
        }

        public override InputMoveData? MoveCode()
        {
            if (baseSpriteName == "char_carry")
            {
                return BasicWalkMoveCode(1);
            }
            return null;
        }
    }
}
