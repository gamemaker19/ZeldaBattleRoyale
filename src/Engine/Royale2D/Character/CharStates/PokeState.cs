namespace Royale2D
{
    public class PokeState : CharState
    {
        SpinAttackChargeState? lastSpinAttackChargeState;
        bool canMove;
        FdPoint clangVel;

        // pokedBush is for a poke started by poking a bush, which already cut it
        public PokeState(Character character, ItemType? swungSword, SpinAttackChargeState? lastSpinAttackChargeState, bool canMove, FdPoint clangVel = default, bool pokedBush = false) : base(character)
        {
            cutsOneTileClump = true;
            cutTileClump = pokedBush;
            this.swungSword = swungSword;
            this.lastSpinAttackChargeState = lastSpinAttackChargeState;
            this.canMove = canMove;
            this.clangVel = clangVel;
            baseSpriteName = "char_poke";
            softCollidable = true;
            idleOnAnimEnd = lastSpinAttackChargeState == null;
            damagerType = SwordSwingState.GetSwordDamagerType(swungSword);
            strafe = true;
            enterVoiceSound = "poke";
        }

        public override void Update()
        {
            base.Update();

            if (lastSpinAttackChargeState != null && character.IsAnimOver())
            {
                character.ChangeState(lastSpinAttackChargeState);
            }
        }

        public override bool CanChangeFrom(CharState oldState)
        {
            return oldState is SpinAttackChargeState;
        }

        public override InputMoveData? MoveCode()
        {
            if (!canMove) return null;
            return BasicWalkMoveCode();
        }

        public override void OnEnter()
        {
            base.OnEnter();
            if (clangVel.IsNonZero())
            {
                character.ResetComponent(new VelComponent(character, clangVel, isCharPush: true), out character.velComponent);
            }
        }

        public override void OnActorCollision(ActorCollision collision)
        {
            base.OnActorCollision(collision);

            if (clangVel.IsZero() && collision.IsMeleeBlock())
            {
                clangVel = StartMeleeBlock(collision);
                character.ResetComponent(new VelComponent(character, clangVel, isCharPush: true), out character.velComponent);
            }
        }

        public override void OnExit()
        {
            base.OnExit();
            character.ResetComponent(new VelComponent(character), out character.velComponent);
        }
    }
}
