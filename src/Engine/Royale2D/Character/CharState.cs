using Shared;

namespace Royale2D
{
    public abstract class CharState
    {
        public Character character;
        public string baseSpriteName = "";
        public bool once;   // Generic flag for one-time actions, use it for any custom scenarios in derived classes as needed
        public int time;
        bool timeZeroOnce;
        public string enterSound = "";
        public bool enterSoundTiedToState;  // See PlayStateSound
        // One word naming the action, i.e. "attack", played on enter (see Character.PlayVoice). Unset for states that voice later themselves
        // Generally, set this on any new state that doesn't play the voice later on, for maximum modability
        public string enterVoiceSound = "";
        bool completed;
        public bool visible = true;
        bool projOnce;
        public int magicCost;
        public CharState? newState;
        public DamagerType? damagerType;
        public ItemType? swungSword;    // Set by sword states so the whole swing -> charge -> poke/spin chain uses the sword that started it
        public ItemType? heldShield;    // Shield drawn and blocking in this state instead of the best one owned
        public string useControl = Control.Attack;    // The button that started this action, for states that charge or act while it's held

        // Attributes of states to be evaluated on a per-state, case-by-case basis
        public bool disableFlipX;
        public bool idleOnAnimEnd;
        public bool canLedgeJump;
        public bool superArmor;
        public bool intangible;
        public bool blocksHits; // If true, attacks are blocked as if by a shield, from any direction. See Character.BlocksHit
        public bool strafe;
        public bool canEnterAsBunny; // If false, this state will never be entered as a bunny, and if already in this state when bunnified, it will immediately transition to idle
        public bool bunnyImmune; // If true, bunnifying has no effect in this state, and entering it removes any existing bunny
        public bool immuneToBurn; // If true, burning has no effect in this state, and entering it puts out any existing burn
        public bool keepsCape; // If false, entering this state takes off the magic cape. Whitelist so new attack/item states reveal by default
        public bool softCollidable; // If true, overlapping characters softly push this character apart, and melee block pushes can move it
        public bool banPickups; // If true, touching collectables (rupees, hearts, etc) won't collect them
        public bool canTransitionToWinState; // If false, winning the match waits until the character enters a state where this is true
        public bool camFollowsZ; // If true, the camera follows the character's drawn height instead of its ground position, for states with big height changes
        public bool noLowHpSound; // If true, the low health beep doesn't play in this state
        protected bool cutsOneTileClump; // If true, the damager cuts at most one tile clump in this state, even if it moves onto more
        protected bool cutTileClump;
        public bool statusEffect; // If true, like stun or freeze, exiting this state starts a short cooldown before any status effect state can be entered again
        // Pressing a direction in the state's first this many frames turns the character that way, once. For a projectile, end it
        // right before the projectile comes out
        public int pivotFrames;
        bool pivoted;

        public SyncedInputReader input => character.input;
        public Damager? damager => damagerType != null ? Damagers.damagers[damagerType.Value] : null;
        
        public CharState(Character character)
        {
            this.character = character;
        }

        public bool IsIntangible()
        {
            // Match over keeps winners safe even in states that can't transition to WinState, such as SwimState
            return intangible || character.world.gameMode.IsOver();
        }

        public virtual bool IsIntangibleTo(Damager damager) => IsIntangible();

        public virtual void Update()
        {
            // We WANT time to be 0 on the first frame of existance, 0 index simplifies a lot of calculations and is consistent with other places
            if (timeZeroOnce) time++;
            else timeZeroOnce = true;

            if (!pivoted && time < pivotFrames) UpdatePivot();

            if (character.spriteInstance.IsAnimOver() && idleOnAnimEnd)
            {
                character.ChangeState(new IdleState(character));
                return;
            }

            // This should only be used for simple projectiles that are "fire and forget" with no special logic
            // For complex ones like boomerang/hookshot, handle it yourself in the state
            FdPoint? poi = character.GetFirstPOIOrNull();
            if (poi != null && !projOnce)
            {
                Actor? proj = GetProj(poi.Value, character.dir);
                projOnce = true;
            }

            if (damager?.cutsGrass == true && !(cutsOneTileClump && cutTileClump))
            {
                TileClumpInstance? tileClumpInstance = character.baseLayer.GetTileClumpAt(GetDamagerContactPos(), TileClumpTags.Cuttable);
                if (tileClumpInstance != null)
                {
                    character.baseLayer.BreakTileClump(tileClumpInstance.Value, character, damagerType, character);
                    cutTileClump = true;
                }
            }
        }

        // Turns to a newly pressed direction, unless the facing direction is still held (i.e. aiming a diagonal boomerang throw).
        // Up/down wins over left/right, like walking. The new direction's sprite carries on from the same point in the animation
        void UpdatePivot()
        {
            if (PlaytestFlags.Pivot == PivotMode.Off) return;
            Direction facing = character.dir;
            if (input.IsHeld(Control.FromDirection(facing))) return;

            Direction? newDir = null;
            if (PlaytestFlags.Pivot == PivotMode.TurnAroundOnly)
            {
                Direction opposite = Helpers.OppositeDir(facing);
                if (input.IsPressed(Control.FromDirection(opposite))) newDir = opposite;
            }
            else
            {
                if (input.IsPressed(Control.Left)) newDir = Direction.Left;
                else if (input.IsPressed(Control.Right)) newDir = Direction.Right;
                if (input.IsPressed(Control.Down)) newDir = Direction.Down;
                else if (input.IsPressed(Control.Up)) newDir = Direction.Up;
            }
            if (newDir == null || newDir == facing) return;

            pivoted = true;
            character.directionComponent.Change(newDir.Value);
            SpriteInstance oldSpriteInstance = character.spriteInstance;
            character.RefreshSprite();
            if (character.spriteInstance != oldSpriteInstance) character.spriteInstance.ContinueFrom(oldSpriteInstance);
        }

        // Where a regular (non-spin) sword swing checks for cuttable tile clumps
        public static FdPoint GetSwordSwingContactPos(Character character, ItemType? sword)
        {
            return character.GetCenterPos() + character.directionComponent.ForwardFdVec(GetSwordSwingContactDist(sword));
        }

        // From the center. The level 1 sword is shorter
        public static int GetSwordSwingContactDist(ItemType? sword)
        {
            return sword == ItemType.sword1 ? 14 : 20;
        }

        // Called from Character.RenderUpdate once per simulation step, see Actor.RenderUpdate
        public virtual void RenderUpdate()
        {
        }

        public virtual void Render(Drawer drawer)
        {
        }

        const float SpellRadiusMinAlpha = 0.1f;
        const float SpellRadiusMaxAlpha = 0.3f;
        const float SpellRadiusGlowSpeed = 4;

        // Ground circle showing a spell's area of effect. Flashing shows it every other rendered frame instead of glowing
        protected void RenderSpellRadius(Drawer drawer, int radius, SFML.Graphics.Color color, bool flash = false)
        {
            float alpha;
            if (flash)
            {
                if (Game.frameCount % 2 != 0) return;
                alpha = SpellRadiusMaxAlpha;
            }
            else
            {
                float glow = 0.5f + 0.5f * MathF.Sin((float)Game.time * SpellRadiusGlowSpeed);
                alpha = SpellRadiusMinAlpha + (SpellRadiusMaxAlpha - SpellRadiusMinAlpha) * glow;
            }
            color.A = (byte)(alpha * 255);

            Point pos = character.pos.ToFloatPoint();
            ZIndex zIndex = new ZIndex(character.GetBaseRenderLayerIndex(), ZIndex.LayerOffsetGroundFx, int.MinValue, 0);
            drawer.DrawCircle(pos.x, pos.y, radius, true, color, zIndex: zIndex);
        }

        public virtual void OnActorCollision(ActorCollision collision)
        {
        }

        public virtual void OnTileCollision(TileCollision collision)
        {
        }

        // Areas this state is about to hurt, for bots to stay out of
        public virtual void AddBotDanger(BotDangerZones botDangerZones)
        {
        }

        // Plays the block spark and returns the attacker's knockback direction, away from the blocker. In a sword clash each side
        // gets its own collision callback and applies its own knockback. A shield holder or a body blocker (i.e. frozen) has no attack
        // state to do that, so it's pushed here
        public FdPoint StartMeleeBlock(ActorCollision collision)
        {
            bool isShieldBlock = collision.other.collider.HasTag("shield");
            new Anim(character, collision.GetIntersectCenter(), "cling", new AnimOptions { soundName = isShieldBlock ? "ding" : "tink" });
            FdPoint knockbackDir = collision.other.actor.pos.DirToNormalized(character.pos);
            character.lastMeleeBlockFrame = character.world.frameNum;
            if (collision.other.actor is Character other) other.lastMeleeBlockFrame = character.world.frameNum;
            if ((isShieldBlock || collision.IsBodyBlock()) && collision.other.actor is Character blocker)
            {
                // Lighter than the attacker's knockback
                blocker.StartBlockPush(knockbackDir * -1, 8);
            }
            return knockbackDir;
        }

        public virtual void OnEnter()
        {
            if (enterSound != "") character.PlaySound(enterSound, owner: enterSoundTiedToState ? this : null);            if (magicCost > 0) character.magic.DeductImmediate(magicCost);
            if (damagerType != null)
            {
                character.ResetComponent(new DamagerComponent(character, damagerType.Value, character), out character.damagerComponent);
            }
        }

        public virtual void OnExit()
        {
            character.damagerComponent.disabled = true;
            if (!completed) character.world.soundManager.StopSounds(this);
            if (statusEffect) character.statusEffectExitFrame = character.world.frameNum;
        }

        // Ties the sound to this state: it's cut off if the state is interrupted, but plays out if the state ends itself via Complete
        protected void PlayStateSound(string soundName, bool dontPlayIfExists = false, int throttleFrames = SoundManager.DefaultThrottleFrames)
        {
            character.PlaySound(soundName, dontPlayIfExists, throttleFrames: throttleFrames, owner: this);
        }

        // Ends the state on its own terms rather than being interrupted, so its tied sounds play out
        protected void Complete()
        {
            completed = true;
            if (!character.ChangeState(new IdleState(character))) completed = false;
        }

        // For states the player can back out of with Attack. Returns true if it cancelled. The hint gives way to any other alert, i.e. a
        // moon pearl warning during a long flute song, and comes back once it's gone
        protected bool UpdateCancel(int cancelableTime = 0)
        {
            if (character.IsMainChar() && character.world.hud.alert1Time <= 2) character.world.hud.SetAlert1(Game.input.GetInputText($"Press {Control.Attack} to cancel"), 2);
            if (time < cancelableTime || !input.IsPressed(Control.Attack)) return false;
            ChangeState(new IdleState(character));
            return true;
        }

        public virtual string GetChangeToError()
        {
            if (magicCost > 0 && character.magic.value < magicCost)
            {
                return "Not enough magic";
            }
            return "";
        }

        public virtual bool CanChangeFrom(CharState oldState)
        {
            return GetType() != oldState.GetType();
        }

        // Guards against being knocked out of a state by anything other than its own intended exits
        public virtual bool CanChangeTo(CharState newState)
        {
            return true;
        }

        public virtual Actor? GetProj(FdPoint pos, Direction dir)
        {
            return null;
        }

        public virtual InputMoveData? MoveCode()
        {
            return null;
        }

        // Lets a state show its "_move" walk-cycle sprite variant even while not actually moving
        // (e.g. walking in place while carrying something too heavy to move while holding).
        public virtual bool ForceMoveSprite()
        {
            return false;
        }

        private static readonly FdPoint[] contactPosArr =
        {
            FdPoint.FromXY(16, -16),
            FdPoint.FromXY(16, 0),
            FdPoint.FromXY(16, 16),
            FdPoint.FromXY(0, 16),
            FdPoint.FromXY(-16, 16),
            FdPoint.FromXY(-16, 0),
            FdPoint.FromXY(-16, -16),
            FdPoint.FromXY(0, -16),
        };
        public virtual FdPoint GetDamagerContactPos()
        {
            FdPoint center = character.GetCenterPos();
            if (this is SpinAttackState)
            {
                int off = 0;
                if (character.directionComponent.direction == Direction.Down) off = 0;
                if (character.directionComponent.direction == Direction.Up) off = 4;
                if (character.directionComponent.direction == Direction.Left) off = 2;
                if (character.directionComponent.direction == Direction.Right) off = 6;

                if (character.frameIndex == 0) return center;
                if (character.frameIndex == 2) return center + contactPosArr[(0 + off) % 8];
                if (character.frameIndex == 3) return center + contactPosArr[(1 + off) % 8];
                if (character.frameIndex == 4) return center + contactPosArr[(2 + off) % 8];
                if (character.frameIndex == 5) return center + contactPosArr[(3 + off) % 8];
                if (character.frameIndex == 6) return center + contactPosArr[(4 + off) % 8];
                if (character.frameIndex == 7) return center + contactPosArr[(5 + off) % 8];
                if (character.frameIndex == 8) return center + contactPosArr[(6 + off) % 8];
                if (character.frameIndex == 9) return center + contactPosArr[(7 + off) % 8];
            }

            return GetSwordSwingContactPos(character, swungSword);
        }

        static readonly string[] cachedTags = [TileTag.Steps, TileTag.Stair];
        public InputMoveData BasicWalkMoveCode(Fd? speedModifierOrNull = null)
        {
            Fd speedModifier = speedModifierOrNull ?? 1;
            if (Debug.main != null && speedModifier == 1) speedModifier = Debug.main.GetCharSpeedModifier(character);

            IntPoint inputDir = GetHeldMoveDir();
            if (!strafe)
            {
                if (inputDir.x < 0) character.directionComponent.Change(Direction.Left);
                else if (inputDir.x > 0) character.directionComponent.Change(Direction.Right);
                if (inputDir.y > 0) character.directionComponent.Change(Direction.Down);
                else if (inputDir.y < 0) character.directionComponent.Change(Direction.Up);
            }

            return DirMoveCode(inputDir, speedModifier);
        }

        // Each axis is -1, 0 or 1
        protected IntPoint GetHeldMoveDir()
        {
            IntPoint dir = IntPoint.Zero;
            if (IsHeldHelper(Control.Left)) dir.x = -1;
            else if (IsHeldHelper(Control.Right)) dir.x = 1;
            if (IsHeldHelper(Control.Down)) dir.y = 1;
            else if (IsHeldHelper(Control.Up)) dir.y = -1;
            return dir;
        }

        // Walks in one of the 8 compass directions (each axis -1, 0 or 1) at walk speed times speedModifier
        protected InputMoveData DirMoveCode(IntPoint dir, Fd speedModifier)
        {
            FdPoint moveAmount = FdPoint.Zero;

            Fd speedToUse = character.speed * speedModifier;
            Fd diagonalSpeedToUse = character.diagonalSpeed * speedModifier;
            Fd verticalSpeedToUse = speedToUse;
            Fd? maxVerticalNudgeSpeed = null;
            if (character.colliderComponent.IsInTileWithTag(cachedTags))
            {
                verticalSpeedToUse /= 2;
                diagonalSpeedToUse /= 2;
                // Otherwise pressing diagonally into the stair side walls nudges along them at full speed, climbing stairs faster than walking straight
                maxVerticalNudgeSpeed = verticalSpeedToUse;
            }

            if (dir.x != 0 && dir.y != 0)
            {
                moveAmount.x = diagonalSpeedToUse * dir.x;
                moveAmount.y = diagonalSpeedToUse * dir.y;
            }
            else
            {
                moveAmount.x = speedToUse * dir.x;
                moveAmount.y = verticalSpeedToUse * dir.y;
            }

            return new InputMoveData(moveAmount, moveAmount, speedToUse, character.diagonalSpeed * speedModifier, maxVerticalNudgeSpeed);
        }

        // Swimmers can't toss flippers, or a moon pearl in the storm, or they'd drown
        protected void UpdateToss(bool swimming = false)
        {
            Inventory inventory = character.inventory;
            if (input.IsPressed(Control.Toss))
            {
                if (CanTossSlot(inventory.selectedItemIndex, swimming)) inventory.DropSelectedItem(inventory.selectedItemIndex);
            }
            // From the inventory menu, which picked the amount a few frames ago, so it's clamped to what's there now
            else if (input.TryGetPressedDropItem(out int dropSlot, out int dropQuantity))
            {
                if (CanTossSlot(dropSlot, swimming)) inventory.DropItemQuantity(dropSlot, dropQuantity);
            }
            else if (input.IsPressed(Control.DropRupees))
            {
                inventory.DropRupees(Math.Min(input.GetSpecialActionArg(), character.rupees.value));
            }
            else if (input.IsPressed(Control.DropArrows))
            {
                inventory.DropArrows(Math.Min(input.GetSpecialActionArg(), character.arrows.value));
            }
            // Half rounded down, so only stacks of 2 or more. A lone item or one without a quantity stays, so this never tosses it whole
            else if (input.IsPressed(Control.TossHalfItem))
            {
                int slot = inventory.selectedItemIndex;
                if (inventory.items[slot] is InventoryItem { item.usesQuantity: true, quantity: > 1 } item && CanTossSlot(slot, swimming))
                {
                    inventory.DropItemQuantity(slot, item.quantity / 2);
                }
            }
            else if (input.IsPressed(Control.TossPassiveItem))
            {
                if (CanTossSlot(Inventory.PassiveSlotIndex, swimming)) inventory.DropSelectedItem(Inventory.PassiveSlotIndex);
            }
            else if (input.IsPressed(Control.TossAllArrows)) inventory.DropArrows(character.arrows.value);
            else if (input.IsPressed(Control.TossHalfArrows)) inventory.DropArrows(character.arrows.value / 2);
            else if (input.IsPressed(Control.TossAllRupees)) inventory.DropRupees(character.rupees.value);
            else if (input.IsPressed(Control.TossHalfRupees)) inventory.DropRupees(character.rupees.value / 2);
        }

        bool CanTossSlot(int slot, bool swimming)
        {
            if (!swimming || character.inventory.items[slot] is not InventoryItem item || !character.inventory.IsNeededToSwim(item.itemType)) return true;
            if (character.IsMainChar())
            {
                character.world.hud.SetAlert1(item.itemType == ItemType.flippers ? "Can't toss flippers while swimming" : "Can't toss the moon pearl now");
                Game.PlaySound("error");
            }
            return false;
        }

        protected bool IsHeldHelper(string control)
        {
            if (Debug.main?.framePerfectWalk == true)
            {
                return input.IsPressed(control);
            }
            return input.IsHeld(control);
        }

        public void ChangeState(CharState newState)
        {
            character.ChangeState(newState);
        }
    }

    public struct InputMoveData
    {
        public FdPoint moveAmount;
        public FdPoint inputMoveAmount;
        public Fd nudgeSpeed;
        public Fd diagonalNudgeSpeed;
        public Fd? maxVerticalNudgeSpeed;

        public InputMoveData(FdPoint moveAmount, FdPoint inputMoveAmount, Fd nudgeSpeed, Fd diagonalNudgeSpeed, Fd? maxVerticalNudgeSpeed = null)
        {
            this.moveAmount = moveAmount;
            this.inputMoveAmount = inputMoveAmount;
            this.nudgeSpeed = nudgeSpeed;
            this.diagonalNudgeSpeed = diagonalNudgeSpeed;
            this.maxVerticalNudgeSpeed = maxVerticalNudgeSpeed;
        }
    }
}
