namespace Royale2D
{
    public class LiftHeavyState : CharState
    {
        const int LiftFrameIndex = 6;

        bool lifted;
        bool thrown;
        readonly TileClumpInstance tileClumpInstance;
        readonly TileClump tileClump;
        LiftableComponent? liftedActorComponent;

        Actor? liftedActor => liftedActorComponent?.actor;

        public LiftHeavyState(Character character, TileClumpInstance tileClumpInstance, TileClump tileClump) : base(character)
        {
            this.tileClumpInstance = tileClumpInstance;
            this.tileClump = tileClump;
            canLedgeJump = true;
            keepsCape = true;

            baseSpriteName = "char_lift_heavy";
            canTransitionToWinState = true;
            enterVoiceSound = "heave";
        }

        public override void Update()
        {
            base.Update();

            if (liftedActor?.isDestroyed == true)
            {
                character.charState = new IdleState(character);
                return;
            }

            if (baseSpriteName == "char_lift_heavy")
            {
                if (character.frameIndex >= LiftFrameIndex && !lifted)
                {
                    // Blown up mid lift
                    if (!character.baseLayer.IsTileClumpStillThere(tileClumpInstance))
                    {
                        character.ChangeState(new IdleState(character));
                        return;
                    }

                    lifted = true;
                    LiftTile();
                }

                if (character.IsAnimOver())
                {
                    baseSpriteName = "char_carry";
                    softCollidable = true;
                    liftedActorComponent?.OnLiftAnimDone();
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
                    thrown = true;
                    liftedActorComponent?.Throw(character, character.directionComponent.ForwardUnitIntVec());
                }

                if (character.IsAnimOver())
                {
                    character.ChangeState(new IdleState(character));
                    return;
                }
            }
        }

        public override bool ForceMoveSprite()
        {
            return baseSpriteName == "char_carry"
                && (IsHeldHelper(Control.Left) || IsHeldHelper(Control.Right) || IsHeldHelper(Control.Up) || IsHeldHelper(Control.Down));
        }

        void LiftTile()
        {
            character.PlaySound("lift");
            if (!character.baseLayer.TransformTileClump(tileClumpInstance))
            {
                character.section.TryCreateTileClumpPickup(tileClumpInstance, character.GetCenterPos());
            }

            LiftedTile liftedTile = new LiftedTile(character, tileClumpInstance.GetCenterPos(), tileClump);
            liftedActorComponent = liftedTile.liftableComponent;

            character.parentComponent.AddChild(liftedTile, ParentPosition.FirstPOI, "bush", FdPoint.FromXY(0, -4));
            liftedTile.pos = character.parentComponent.GetChildPosition(liftedTile);
            liftedActorComponent.Lift();
        }

        public override void OnExit()
        {
            base.OnExit();
            if (!thrown && liftedActorComponent != null)
            {
                thrown = true;
                liftedActorComponent.Drop(character);
            }
        }

        public override bool CanChangeFrom(CharState oldState)
        {
            return oldState is IdleState || oldState is LedgeJumpState;
        }

        public override InputMoveData? MoveCode()
        {
            if (baseSpriteName == "char_carry")
            {
                return BasicWalkMoveCode(0);
            }
            return null;
        }
    }
}
