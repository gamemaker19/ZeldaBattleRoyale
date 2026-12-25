using Shared;

namespace Royale2D
{
    public class SwimState : CharState
    {
        int swimCooldown;
        int swimStrokeTime;
        public FdPoint swimVel;
        int lastPressActionTime;
        // Off when going back to swimming from a state that was already in the water, i.e. frozen or stunned there
        readonly bool splash;
        readonly NoAllocList<ActorCollision> actorCollisions = new(16);
        readonly System.Text.StringBuilder pickupTextSb = new();
        // Touching a waterfall ledge carries the swimmer down the falls, through its slopes, until clear of them. Only downward falls for now
        public bool fallingDownWaterfall { get; private set; }
        static readonly Fd WaterfallFallSpeed = Fd.New(2, 25);
        static readonly Fd WaterfallFallSpeedDownHeld = 3;
        static readonly Fd WaterfallSideSpeed = Fd.New(0, 75);
        static readonly Fd WaterfallExitSpeed = Fd.New(1, 50);

        public SwimState(Character character, bool splash = true) : base(character)
        {
            this.splash = splash;
            baseSpriteName = SpriteName;
            keepsCape = false;   // No shadow while swimming, so even allies would have a hard time telling where you are
            immuneToBurn = true;
            softCollidable = true;
            bunnyImmune = true;
            enterVoiceSound = "swim";
        }

        public override void Update()
        {
            base.Update();

            UpdateWaterfall();

            PotentialAction? pickup = character.CanSwim() ? GetFieldItemPickup() : null;
            if (character.IsMainChar() && pickup is PotentialAction pickupToShow)
            {
                character.world.hud.SetAlert1(pickupTextSb.Concat(Game.input.GetInputText($"Press {Control.Action} to "), pickupToShow.GetDisplayTextExternal()), 2);
            }

            if (character.input.IsPressed(Control.Action))
            {
                if (pickup is PotentialAction pickupToExecute) pickupToExecute.ExecuteExternal();
                else lastPressActionTime = 20;
            }
            else if (lastPressActionTime > 0)
            {
                lastPressActionTime--;
            }

            bool isMoveHeld = input.IsHeld(Control.Left) || input.IsHeld(Control.Right) || input.IsHeld(Control.Up) || input.IsHeld(Control.Down);
            if (swimStrokeTime == 0 && swimCooldown == 0 && lastPressActionTime > 0 && isMoveHeld)
            {
                character.PlaySound("swim");
                swimStrokeTime = 1;
                character.ChangeFrameIndex(3);
                character.spriteInstance.currentFrameTime = 0;
                character.tagsToHide.Remove("swimstroke");
            }
            if (swimStrokeTime > 0)
            {
                swimStrokeTime++;
                if (swimStrokeTime >= 30)
                {
                    swimCooldown = 1;
                    swimStrokeTime = 0;
                    character.tagsToHide.Add("swimstroke");
                }
            }
            if (swimCooldown > 0)
            {
                swimCooldown++;
                if (swimCooldown > 15)
                {
                    swimCooldown = 0;
                }
            }

            if (character.charState == this && character.CanSwim())
            {
                UpdateToss(swimming: true);
            }
        }

        void UpdateWaterfall()
        {
            if (!character.CanSwim()) return;
            ColliderComponent cc = character.colliderComponent;
            if (!fallingDownWaterfall)
            {
                // Also when already in its slopes, i.e. back to swimming after being frozen or stunned mid fall, which would otherwise be stuck in them
                if (cc.IsTouchingTileCellWithTag(TileTag.WaterfallLedge) || cc.IsTouchingTileCellWithTag(TileTag.WaterfallSlope)) SetFallingDownWaterfall(true);
            }
            else if (!cc.IsTouchingTileCellWithTag(TileTag.WaterfallLedge) && !cc.IsTouchingTileCellWithTag(TileTag.WaterfallSlope))
            {
                SetFallingDownWaterfall(false);
                swimVel = new FdPoint(swimVel.x, WaterfallExitSpeed);
                new Anim(character, character.pos, cc.GetTileVariantSpriteName(TileTag.Water, "splash_swim"), new AnimOptions { soundName = "water" });
            }
        }

        void SetFallingDownWaterfall(bool falling)
        {
            fallingDownWaterfall = falling;
            character.colliderComponent.ignoreWaterfallSlopeTiles = falling;
        }

        // Only items that can be picked up right now, so one that would just say "Need empty slot" doesn't block swim strokes
        PotentialAction? GetFieldItemPickup()
        {
            PotentialAction? best = null;
            Fd bestPriority = default;
            using var actorCollisionsContext = actorCollisions.Use();
            List<ActorCollision> actorCollisionsResults = actorCollisionsContext.list;
            character.colliderComponent.GetMainActorCollisions(actorCollisionsResults, character.directionComponent.ForwardFdVec(2));
            foreach (ActorCollision actorCollision in actorCollisionsResults)
            {
                var candidate = new PotentialAction(character, new CollectFieldItemPA(character, actorCollision));
                Fd? priority = candidate.GetPriorityExternal();
                if (priority == null || candidate.HasError()) continue;
                if (best == null || priority.Value < bestPriority)
                {
                    best = candidate;
                    bestPriority = priority.Value;
                }
            }
            return best;
        }

        public override void OnEnter()
        {
            base.OnEnter();

            if (splash)
            {
                new Anim(character, character.pos, character.colliderComponent.GetTileVariantSpriteName(TileTag.Water, "splash_swim"), new AnimOptions { soundName = "water" });
            }

            if (!character.CanSwim())
            {
                character.colliderComponent.disabled = true;
                return;
            }

            SetSwimmerLook(character, true);
        }

        public override void OnExit()
        {
            base.OnExit();
            SetFallingDownWaterfall(false);
            SetSwimmerLook(character, false);
            character.colliderComponent.disabled = false;
        }

        public const string SpriteName = "char_swim";

        // How a character looks in deep water: no shadow or wade, and the stroke part only shows mid stroke. Shared by the states a
        // swimmer can be put in, i.e. frozen or stunned in the water, so they keep looking like the swimmer
        public static void SetSwimmerLook(Character character, bool inWater)
        {
            if (inWater) character.tagsToHide.Add("swimstroke");
            else character.tagsToHide.Remove("swimstroke");
            character.shadowComponent.disabled = inWater;
            character.wadeComponent.disabled = inWater;
        }

        // For those states, which don't swim, so the swim sprite stays on its first frame
        public static void HoldStill(Character character)
        {
            character.ChangeFrameIndex(0);
            character.spriteInstance.currentFrameTime = 0;
        }

        // Momentum into the wall stops, but along it carries on, so a swimmer slides along walls like a walker gets nudged along them
        public override void OnTileCollision(TileCollision collision)
        {
            base.OnTileCollision(collision);
            FdPoint moved = character.pos - posBeforeMove;
            if (moved.x == 0) swimVel.x = 0;
            if (moved.y == 0) swimVel.y = 0;
        }

        public override InputMoveData? MoveCode()
        {
            if (fallingDownWaterfall) return WaterfallMoveCode();

            FdPoint moveAmount = FdPoint.Zero;
            if (input.IsHeld(Control.Left))
            {
                moveAmount.x = -character.speed;
            }
            else if (input.IsHeld(Control.Right))
            {
                moveAmount.x = character.speed;
            }

            if (input.IsHeld(Control.Down))
            {
                moveAmount.y = character.speed;
            }
            else if (input.IsHeld(Control.Up))
            {
                moveAmount.y = -character.speed;
            }

            if (moveAmount.IsZero())
            {
                DampenSwimVel();
            }
            else
            {
                FdPoint with = swimVel.Project(moveAmount);
                FdPoint without = swimVel.WithoutComponent(moveAmount);
                without *= Fd.New(0, 95);
                swimVel = with + without;

                Fd maxSwimSpeed = Fd.New(0, 75);
                if (swimStrokeTime > 0) maxSwimSpeed = Fd.New(1, 50);
                maxSwimSpeed = character.ApplyWeight(maxSwimSpeed);

                if (with.Magnitude() < maxSwimSpeed)
                {
                    swimVel += moveAmount * Fd.New(0, 5);
                }
                else
                {
                    DampenSwimVel();
                }
            }

            Fd threshold = Fd.New(0, 25);
            if (moveAmount.x < 0 && swimVel.x < threshold) character.directionComponent.Change(Direction.Left);
            if (moveAmount.x > 0 && swimVel.x > -threshold) character.directionComponent.Change(Direction.Right);
            if (moveAmount.y < 0 && swimVel.y < threshold) character.directionComponent.Change(Direction.Up);
            if (moveAmount.y > 0 && swimVel.y > -threshold) character.directionComponent.Change(Direction.Down);

            posBeforeMove = character.pos;
            return new InputMoveData(swimVel, moveAmount, SwimNudgeSpeed, SwimNudgeSpeed);
        }

        // Too fast to swim back up, but left and right still steer, and holding down goes faster
        InputMoveData WaterfallMoveCode()
        {
            Fd x = 0;
            if (input.IsHeld(Control.Left)) x = -WaterfallSideSpeed;
            else if (input.IsHeld(Control.Right)) x = WaterfallSideSpeed;
            Fd y = input.IsHeld(Control.Down) ? WaterfallFallSpeedDownHeld : WaterfallFallSpeed;
            swimVel = new FdPoint(x, y);
            character.directionComponent.Change(Direction.Down);

            posBeforeMove = character.pos;
            return new InputMoveData(swimVel, new FdPoint(x, 0), SwimNudgeSpeed, SwimNudgeSpeed);
        }

        static readonly Fd SwimNudgeSpeed = Fd.New(0, 50);
        // Set right before the move, so a tile collision can tell which way the swimmer was actually blocked this frame
        FdPoint posBeforeMove;

        public void DampenSwimVel()
        {
            swimVel *= Fd.New(0, 95);
            if (swimVel.Magnitude() < Fd.New(0, 10)) swimVel = FdPoint.Zero;
        }

        public override bool CanChangeFrom(CharState oldState)
        {
            return oldState is not SwimState && oldState is not SwimJumpState;
        }
    }
}
