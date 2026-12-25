using Shared;

namespace Royale2D
{
    public class LedgeJumpState : CharState
    {
        public CharState prevState;
        IntPoint ledgeDir;
        public int ledgeHeight;
        FdPoint startPos;
        // If you change where jumps land, change the bot pathfinder's copy too: TilePathfinder.GetCustomLedgeLanding in src/Pathfinding
        public FdPoint destPos;
        int freezeFrameIndex;
        bool landing;

        public LedgeJumpState(Character character, TileInstance tileInstance, int ledgeHeight, CharState prevState) : base(character)
        {
            baseSpriteName = character.GetSpriteNameToUse();
            keepsCape = true;
            banPickups = true;
            freezeFrameIndex = character.frameIndex == 0 ? 1 : character.frameIndex;
            this.prevState = prevState;
            enterSound = "fall";
            enterVoiceSound = "jump";
            canEnterAsBunny = true;
            superArmor = true;
            camFollowsZ = true;

            ledgeDir = tileInstance.GetLedgeDir();
            this.ledgeHeight = ledgeHeight;
            startPos = character.pos;

            if (ledgeDir.x == 0 && ledgeDir.y > 0)
            {
                InitDownJump();
            }
            else if (ledgeDir.x != 0 && ledgeDir.y == 0)
            {
                InitSideJump(isDown: false);
            }
            else if (ledgeDir.x != 0 && ledgeDir.y > 0)
            {
                InitSideJump(isDown: true);
            }
            else if (ledgeDir.x == 0 && ledgeDir.y < 0)
            {
                InitUpJump(isSide: false);
            }
            else if (ledgeDir.x != 0 && ledgeDir.y < 0)
            {
                InitUpJump(isSide: true);
            }
        }

        public override void Update()
        {
            base.Update();

            if (character.zComponent.HasLanded())
            {
                OnLand();
            }
        }

        public void InitDownJump()
        {
            destPos = startPos + (ledgeDir.ToFdPoint() * (ledgeHeight + Fd.New(3)) * 8);
        }

        // OnEnter derives z and velocity from destPos, so pushing it out works for every direction
        public void ExtendJump(int tileAmount)
        {
            destPos += ledgeDir.ToFdPoint() * tileAmount * 8;
        }

        public void OnEnterDownJump()
        {
            character.pos = destPos;
            character.zComponent.z = destPos.y - startPos.y;
            character.zComponent.zVel = Fd.New(0, 75);
            character.zComponent.useGravity = true;
        }

        public void InitSideJump(bool isDown)
        {
            // A diagonal's padding applies on both axes, so it's about the 3 tiles a straight down jump clears past the ledge.
            // CanUseLedgeJumpDest pushes the landing further out if it's still on the cliff
            Fd padding = isDown ? 2 : Fd.New(3, 50);
            destPos.x = startPos.x + (ledgeDir.x * (ledgeHeight + padding) * 8);

            destPos.y = isDown ?
                startPos.y + (ledgeHeight + padding) * 8 :
                startPos.y + ledgeHeight * 8;
        }

        public void OnEnterSideJump(bool isDown)
        {
            character.pos.y = destPos.y;
            character.zComponent.z = destPos.y - startPos.y;
            character.zComponent.zVel = 1;
            character.zComponent.useGravity = true;

            // We need to calculate the amount of time it will take for char to fall to ground to determine the right xVel to reach destPos.x at the exact right time
            Fd? timeToFall = TimeToGround(character.zComponent.z, character.zComponent.zVel, character.zComponent.GetZAcc());

            character.velComponent.vel.x = (destPos.x - startPos.x) / timeToFall!.Value;
        }

        public void InitUpJump(bool isSide)
        {
            destPos = !isSide ?
                startPos + (ledgeDir.ToFdPoint() * (ledgeHeight + Fd.New(3, 50)) * 8) :
                startPos + (ledgeDir.ToFdPoint() * (ledgeHeight + 3) * 8);
        }

        public void OnEnterUpJump(bool isSide)
        {
            character.zComponent.zVel = Fd.New(1, 75);
            character.zComponent.useGravity = true;

            Fd? timeToFall = TimeToGround(character.zComponent.z, character.zComponent.zVel, character.zComponent.GetZAcc());

            if (!isSide)
            {
                Fd moveVel = (destPos.y - startPos.y) / timeToFall!.Value;
                character.velComponent.vel.y = moveVel;
            }
            else
            {
                character.velComponent.vel = (destPos - startPos) / timeToFall!.Value;
            }
        }

        // Deterime the amount of time it will take to hit the ground given initial z position, initial z vel, and gravity, using physics kinematic equations
        public static Fd? TimeToGround(Fd initialZPos, Fd initialZVel, Fd gravity)
        {
            gravity *= -1;
            if (gravity <= 0)
            {
                return null;
            }
            Fd discriminant = (initialZVel * initialZVel) + (2 * gravity * initialZPos);
            if (discriminant < 0)
            {
                // No real solution — won't hit ground
                return null;
            }
            Fd time = (initialZVel + NetcodeSafeMath.Sqrt(discriminant.longFd)) / gravity;
            return time >= 0 ? time : null;
        }

        public void OnLand()
        {
            // Side and up jumps travel by velocity, and per-frame gravity lands a frame or so off the continuous TimeToGround estimate,
            // which can end a pixel or two short of destPos and inside whatever CanUseLedgeJumpDest only cleared at destPos
            character.pos = destPos;
            character.zComponent.z = 0;
            character.colliderComponent.disableWallCollider = false;

            Entrance? entrance = character.world.entranceSystem.GetCollidingEntrance(character);
            if (entrance != null && entrance.fall)
            {
                if (character.ChangeState(new FallState(character, entrance)))
                {
                    return;
                }
            }

            if (character.colliderComponent.IsInTileWithTag(TileTag.Water))
            {
                if (character.CanSwim())
                {
                    ChangeState(new SwimState(character));
                }
                else
                {
                    ChangeState(new SwimJumpState(character, startPos, true));
                }
            }
            else if (character.colliderComponent.IsInTileWithTag(TileTag.Pit))
            {
                ChangeState(new PitFallState(character, startPos));
            }
            else
            {
                character.PlaySound("land");
                LandMine.SetOffLandedOn(character);
                // A long jump lands somewhere the player couldn't see before jumping, so give them time to react to what's there
                FdPoint jumpDist = destPos - startPos;
                bool isLongJump = Fd.Max(jumpDist.x.abs, jumpDist.y.abs) >= Game.HalfScreenH;
                if (isLongJump)
                {
                    character.damagableComponent.StartAttackPreventingInvuln(DamagableComponent.RevealInvulnFrames);
                }
                // The suspended state can refuse to resume, i.e. a dash when bunnified mid-jump, so land idle instead of hanging.
                // A long jump's invuln also drops attacks in progress, or they could hit while the landing can't be hit back
                landing = true;
                bool dropsAttack = isLongJump && prevState is DashState or SpinAttackChargeState or BowChargeState;
                if (dropsAttack || !character.ChangeState(prevState))
                {
                    character.ChangeState(new IdleState(character));
                }
            }
        }

        public override void OnEnter()
        {
            base.OnEnter();
            // Suspending skips its exit, so a hold to eat would carry on after landing, even if hit mid-jump
            (prevState as IdleState)?.InterruptHoldToUse();
            // The suspended state's damager (i.e. dash) shouldn't hit anything mid-jump
            character.damagerComponent.disabled = true;
            character.ResetComponent(new ZComponent(character), out character.zComponent);
            character.wadeComponent.disabled = true;
            character.colliderComponent.disableWallCollider = true;
            character.frameSpeed = 0;
            character.ChangeFrameIndex(freezeFrameIndex);

            if (ledgeDir.x == 0 && ledgeDir.y > 0)
            {
                OnEnterDownJump();
            }
            else if (ledgeDir.x != 0 && ledgeDir.y == 0)
            {
                OnEnterSideJump(isDown: false);
            }
            else if (ledgeDir.x != 0 && ledgeDir.y > 0)
            {
                OnEnterSideJump(isDown: true);
            }
            else if (ledgeDir.x == 0 && ledgeDir.y < 0)
            {
                OnEnterUpJump(isSide: false);
            }
            else if (ledgeDir.x != 0 && ledgeDir.y < 0)
            {
                OnEnterUpJump(isSide: true);
            }

            character.renderAirborneAbove = true;
        }

        public override void OnExit()
        {
            base.OnExit();
            character.frameSpeed = 1;
            character.wadeComponent.disabled = false;
            character.colliderComponent.disableWallCollider = false;
            character.renderAirborneAbove = false;

            if (newState == prevState)
            {
                // Resuming, and OnEnter won't run again, so restore the damager it had
                if (prevState.damagerType != null) character.damagerComponent.disabled = false;
            }
            else
            {
                // The suspended state never resumes, so it gets its exit now (i.e. a carried object gets thrown)
                prevState.newState = newState;
                prevState.OnExit();
            }
        }

        public override bool CanChangeFrom(CharState oldState)
        {
            return oldState is IdleState || oldState is DashState || oldState is SpinAttackChargeState || oldState is LiftState || oldState is LiftHeavyState || oldState is UseShieldState || oldState is BowChargeState;
        }

        public override bool CanChangeTo(CharState newState)
        {
            return newState == prevState || (landing && newState is IdleState) || newState is FallState || newState is SwimState || newState is SwimJumpState || newState is PitFallState || newState is DeathState;
        }
    }
}
