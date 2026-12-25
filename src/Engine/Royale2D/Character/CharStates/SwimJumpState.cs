using Shared;

namespace Royale2D
{
    public class SwimJumpState : CharState
    {
        FdPoint lastLandPos;
        // The jump carries on the way it went in, from here. The respawn spot can be well back, i.e. the start of a narrow bridge
        FdPoint jumpFromPos;
        int state;
        bool skipJump;

        public SwimJumpState(Character character, FdPoint lastLandPos, bool skipJump, FdPoint? jumpFromPos = null) : base(character)
        {
            baseSpriteName = "char_hurt";
            this.lastLandPos = lastLandPos;
            this.jumpFromPos = jumpFromPos ?? lastLandPos;
            this.skipJump = skipJump;
            enterSound = skipJump ? "" : "fall";
            enterVoiceSound = "dive";
            canEnterAsBunny = true;
        }

        public override void Update()
        {
            base.Update();

            if (state == 0)
            {
                if (skipJump || character.zComponent.HasLanded())
                {
                    new Anim(character, character.pos, character.colliderComponent.GetTileVariantSpriteName(TileTag.Water, "splash_swim"), new AnimOptions() { soundName = "water" });
                    visible = false;
                    character.RemoveBryanaRing();
                    state = 1;
                    time = 0;
                }
            }
            else if (state == 1)
            {
                if (time > 7)
                {
                    character.damagableComponent.ApplyDamage(Damagers.damagers[DamagerType.water], null, null);
                    state = 2;
                }
            }
            else if (state == 2)
            {
                // Damage resolves at the end of the frame, so if it was fatal we're in DieState by now and never get here
                visible = true;
                character.pos = lastLandPos;
                if (character.IsOnDeepWater()) character.pos = character.lastLandPos;
                // Idle in deep water would turn back into this state, which can't change to itself, so with no dry spot to respawn
                // on, keep taking water damage until it's fatal
                if (character.IsOnDeepWater())
                {
                    visible = false;
                    state = 1;
                    time = 0;
                    return;
                }
                character.StartHazardRespawnInvuln();
                character.ChangeState(new IdleState(character));
            }
        }

        public override void OnEnter()
        {
            base.OnEnter();
            if (!skipJump)
            {
                character.ResetComponent(new ZComponent(character, zVel: Fd.New(1, 0), useGravity: true), out character.zComponent);
                FdPoint jumpDir = jumpFromPos.DirToNormalized(character.pos);
                character.ResetComponent(new VelComponent(character, jumpDir), out character.velComponent);
            }
        }

        public override bool CanChangeFrom(CharState oldState)
        {
            return oldState is not SwimState && oldState is not SwimJumpState;
        }

        public override bool CanChangeTo(CharState newState)
        {
            return newState is IdleState || newState is DeathState;
        }
    }
}
