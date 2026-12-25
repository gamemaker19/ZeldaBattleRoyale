using Shared;

namespace Royale2D
{
    public class DashState : CharState
    {
        static readonly Fd CaneBlockKnockSpeed = Fd.New(2);
        static readonly Fd CaneBlockKnockSpeedUp = Fd.New(2);

        // From the character's center, a few pixels past its edge
        const int RockPileAheadDistance = 12;
        // To each side of center, just inside the body's edges
        const int RockPileAheadHalfWidth = 6;

        int particleTime;
        bool blocked;
        // The dasher's own knockback when blocked, part of the dash's movement so it ends with the dash. Timed by frame number,
        // so a ledge jump pausing the dash can't carry it past the landing
        FdPoint blockDeflectVel;
        int blockDeflectEndFrame;

        public DashState(Character character) : base(character)
        {
            baseSpriteName = "char_dash";
            canTransitionToWinState = true;
            damagerType = character.inventory.GetSwordDashDamagerType();
            canLedgeJump = true;
            enterVoiceSound = "dash";
        }

        // The sword this frame, plus the lane ahead, since a bot can't get out of the way once the sword is on it
        public override void AddBotDanger(BotDangerZones botDangerZones)
        {
            if (damagerType == null) return;

            DashChargeState.AddDashLaneBotDanger(botDangerZones, character, damagerType.Value);
            if (character.colliderComponent.TryGetDamagerBoundingRect(out IntRect swordRect))
            {
                botDangerZones.AddMelee(swordRect, character, damagerType.Value);
            }
        }

        public override void Update()
        {
            base.Update();

            particleTime++;
            if (particleTime > 6)
            {
                particleTime = 0;
                int yPos = 10;
                if (character.dir == Direction.Down) yPos = -10;
                SparkleParticle.Spawn(character, character.pos.AddXY(0, yPos), "dust");
            }
            
            character.PlaySound("pegasus boots", true);

            // Holding the dash's own direction keeps it going
            Direction dir = character.dir;
            if ((dir != Direction.Left && input.IsHeld(Control.Left)) || (dir != Direction.Right && input.IsHeld(Control.Right)) ||
                (dir != Direction.Up && input.IsHeld(Control.Up)) || (dir != Direction.Down && input.IsHeld(Control.Down)))
            {
                character.ChangeState(new IdleState(character));
            }
        }

        public override void OnActorCollision(ActorCollision collision)
        {
            base.OnActorCollision(collision);
            if (FrozenState.TryShatterByCollision(character, collision, DamagerType.dashShatter, character.directionComponent.ForwardFdVec(1))) return;
            if (CaneBlock.TryKnock(collision, character, Helpers.DirToFdVec(character.dir), CaneBlockKnockSpeed, CaneBlockKnockSpeedUp)) return;

            // The dash keeps going, with the knockback added on top of its forward movement
            if (!blocked && collision.IsMeleeBlock())
            {
                blocked = true;
                StartMeleeBlock(collision);
                // Both are knocked diagonally apart: the blocker forward along the dash, the dasher back, each to opposite sides
                FdPoint forward = Helpers.DirToFdVec(character.dir);
                Character blocker = (Character)collision.other.actor;
                FdPoint blockerSide = GetSideAwayFromDasher(blocker, forward);
                blockDeflectVel = (forward + blockerSide) * -2;
                blockDeflectEndFrame = character.world.frameNum + 12;
                if (collision.other.collider.HasTag("shield"))
                {
                    blocker.StartBlockPush((forward + blockerSide) * 2, 12);
                }
            }
        }

        // Perpendicular to the dash, towards the side of the dasher the blocker is on
        FdPoint GetSideAwayFromDasher(Character blocker, FdPoint forward)
        {
            FdPoint side = new FdPoint(-forward.y, forward.x);
            FdPoint dasherToBlocker = blocker.GetCenterPos() - character.GetCenterPos();
            Fd sideAmount = dasherToBlocker.x * side.x + dasherToBlocker.y * side.y;
            return sideAmount < 0 ? side * -1 : side;
        }

        public static TileClumpInstance? GetRockPileAhead(Character character, Direction dir, bool fullWidth = false)
        {
            FdPoint forward = Helpers.DirToFdVec(dir);
            FdPoint side = new FdPoint(forward.y, forward.x) * RockPileAheadHalfWidth;
            FdPoint ahead = character.GetCenterPos() + (forward * RockPileAheadDistance);
            WorldSectionLayer layer = character.baseLayer;
            TileClumpInstance? rockPile = layer.GetTileClumpAt(ahead, TileClumpTags.RockPile);
            if (rockPile != null || !fullWidth) return rockPile;
            return layer.GetTileClumpAt(ahead + side, TileClumpTags.RockPile)
                ?? layer.GetTileClumpAt(ahead - side, TileClumpTags.RockPile);
        }

        public override void OnTileCollision(TileCollision collision)
        {
            base.OnTileCollision(collision);
            if (!collision.other.tileInstance.IsLedge() && !collision.didNudge)
            {
                TileClumpInstance? tileClumpInstance = collision.other.tileInstance.GetTileClumpInstanceFromNamePrefix("RockPile");
                // Bots don't line up exactly, so a wall beside the rock pile can get hit first
                if (tileClumpInstance == null && character.IsBotOrTakeover()) tileClumpInstance = GetRockPileAhead(character, character.dir, fullWidth: true);
                if (tileClumpInstance != null)
                {
                    collision.other.tileInstance.layer.BreakTileClump(tileClumpInstance.Value, character);
                    return;
                }

                if (collision.other.tileInstance.GetTileClumpInstanceFromTag(TileClumpTags.Tree) is TileClumpInstance tree)
                {
                    collision.other.tileInstance.layer.TryShakeTree(tree, character, allowItem: true);
                }

                FieldItem.JostleStuckItems(character, Helpers.DirToVec(character.dir));
                character.ChangeState(new BonkState(character, character.directionComponent.ForwardFdVec(1)));
            }
        }

        static readonly string[] cachedTags = [TileTag.Steps, TileTag.Stair];
        public override InputMoveData? MoveCode()
        {
            Fd dashSpeed = character.ApplyWeight(Fd.New(3, 75));

            bool isVertical = character.dir == Direction.Up || character.dir == Direction.Down;
            if (isVertical && character.colliderComponent.IsInTileWithTag(cachedTags))
            {
                dashSpeed /= 2;
            }

            FdPoint moveAmount = Helpers.DirToFdVec(character.dir) * dashSpeed;
            if (character.world.frameNum <= blockDeflectEndFrame)
            {
                character.PushMove(blockDeflectVel);
            }
            // Slope nudges round down to whole pixels, so any weight slowdown makes this 2
            return new InputMoveData(moveAmount, moveAmount, 2, character.ApplyWeight(3));
        }

        public override bool CanChangeFrom(CharState oldState)
        {
            return oldState is DashChargeState || oldState is LedgeJumpState;
        }
    }
}
