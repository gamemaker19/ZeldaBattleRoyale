using Shared;

namespace Royale2D
{
    public class IdleState : CharState
    {
        readonly NoAllocList<ActorCollision> actorCollisions = new(16);
        readonly NoAllocList<TileCollision> tileCollisions = new(16);
        // A bush in front this character could hide in, set by GetPotentialAction
        TileClumpInstance? bushInFront;
        TileClumpInstance? pushedBush;
        int bushPushFrames;
        // The field item Action would pick up, for the item help box. Display only
        public FieldItem? collectableFieldItem;
        // The item being held to use and for how long, for items that need it (see Item.holdToUse)
        InventoryItem? holdToUseItem;
        int holdToUseFrames;
        // Set when a roll over a field item was stopped by a wall, so the press picks the item up instead
        bool collectFieldItem;

        public IdleState(Character character, bool collectFieldItem = false) : base(character)
        {
            this.collectFieldItem = collectFieldItem;
            baseSpriteName = "char_idle";
            keepsCape = true;
            canTransitionToWinState = true;
            canLedgeJump = true;
            canEnterAsBunny = true;
            softCollidable = true;
            enterVoiceSound = "idle";
        }

        System.Text.StringBuilder potentialActionTextSb = new();
        public override void Update()
        {
            base.Update();

            PotentialAction? potentialAction = GetPotentialAction();
            collectableFieldItem = potentialAction?.GetCollectingFieldItem();

            string paText = character.IsMainChar() && potentialAction is PotentialAction action ? action.GetDisplayTextExternal() : "";
            if (paText != "")
            {
                character.world.hud.SetAlert1(potentialActionTextSb.Concat(Game.input.GetInputText($"Press {Control.Action} to "), paText), 2);
            }

            bool canUseItems = character.CanUseItems();
            // Swingable without a sword too, which does nothing but count toward putting out a burn
            if (canUseItems && (input.IsPressed(Control.Attack) ||(Debug.main?.cpuAttack == true && character.player.isBot && character.world.frameNum % 60 == 0)))
            {
                // Swinging straight out of invisibility would leave no time to react, so the press just uncloaks
                if (character.magicCapeOn) character.TakeOffCape();
                else character.ChangeState(new SwordSwingState(character));
            }
            else if (input.IsPressed(Control.Action) || input.IsPressed(Control.Roll))
            {
                // Roll and Action on the same input (the default) roll when moving forward and dash from standing still. On their own,
                // each always does its own thing
                bool actionPressed = input.IsPressed(Control.Action);
                // With rolling disabled, a Roll shared with Action only does Action
                bool rollPressed = input.IsPressed(Control.Roll) && !RollState.IsDisabled(character);
                bool movingForward = RollState.IsMovingForward(character);
                bool canRoll = rollPressed && (movingForward || !actionPressed) && RollState.IsOffCooldown(character) && !character.bunnyComponent.isBunny;
                bool canDash = actionPressed && !(rollPressed && movingForward) && canUseItems && character.inventory.HasItem(ItemType.pegasusBoots);
                // An action that would only show an error (i.e. "Need empty slot") yields to rolling or dashing
                bool rollOverFieldItem = PlaytestFlags.RollOverFieldItems && canRoll && movingForward && potentialAction?.GetCollectingFieldItem() != null;
                if (actionPressed && potentialAction is PotentialAction actionToExecute && !((canRoll || canDash) && actionToExecute.HasError()) && !rollOverFieldItem)
                {
                    // A press that does something else (i.e. opens a chest) starts a hold that mustn't keep rolling
                    character.rollHeldSinceRoll = false;
                    actionToExecute.ExecuteExternal();
                }
                else if (canRoll)
                {
                    character.ChangeState(new RollState(character, collectFieldItemIfBlocked: actionPressed && rollOverFieldItem));
                }
                else if (canDash)
                {
                    character.rollHeldSinceRoll = false;
                    character.ChangeState(new DashChargeState(character));
                }
                else
                {
                    // A Roll press still on cooldown (i.e. a double tap) counts as a hold, so keeping it held rolls once it's off
                    character.rollHeldSinceRoll = rollPressed && !RollState.IsOffCooldown(character);
                }
            }
            else if (input.IsPressed(Control.Item))
            {
                // While cloaked the press only uncloaks, so there's nothing to hold for
                if (character.inventory.selectedItem is InventoryItem { item.holdToUse: true } selectedItem && !character.magicCapeOn)
                {
                    if (!character.inventory.IsSelectedItemUseBlocked())
                    {
                        if (PlaytestFlags.ConsumeAnim)
                        {
                            character.ChangeState(new ConsumeState(character, selectedItem));
                        }
                        else
                        {
                            holdToUseItem = selectedItem;
                            holdToUseFrames = 0;
                        }
                    }
                }
                else
                {
                    character.inventory.UseSelectedItem(Control.Item);
                }
            }
            // Holding Roll keeps rolling as its cooldown allows. Only a hold a roll started, not i.e. one that opened a chest
            else if (character.rollHeldSinceRoll && input.IsHeld(Control.Roll))
            {
                bool movingForward = RollState.IsMovingForward(character);
                if ((movingForward || !input.IsHeld(Control.Action)) && !RollState.IsDisabled(character) && RollState.IsOffCooldown(character) && !character.bunnyComponent.isBunny)
                {
                    character.ChangeState(new RollState(character));
                }
            }
            else if (collectFieldItem && collectableFieldItem != null)
            {
                potentialAction?.ExecuteExternal();
            }
            collectFieldItem = false;
            if (!input.IsHeld(Control.Roll)) character.rollHeldSinceRoll = false;

            if (character.charState == this)
            {
                UpdateHoldToUse();
            }

            // Not once an item used above has left idle, so it can't be used and tossed on the same frame
            if (character.charState == this)
            {
                UpdateToss();
            }

            if (input.IsPressed(Control.Emote))
            {
                // Other directions are left for future emotes
                if (!input.IsHeld(Control.Left) && !input.IsHeld(Control.Right) && !input.IsHeld(Control.Up) && !input.IsHeld(Control.Down))
                {
                    character.ChangeState(new Emote1State(character));
                }
            }

            if (character.charState == this)
            {
                UpdateBushHide();
            }
        }

        // For hits that don't leave idle on their own, i.e. burning or the storm. Needs a new press to start over
        public void InterruptHoldToUse()
        {
            holdToUseItem = null;
        }

        // Starts from an item press. Releasing, changing the selected item, getting hit or otherwise leaving idle cancels it
        void UpdateHoldToUse()
        {
            if (holdToUseItem == null) return;
            if (character.inventory.selectedItem != holdToUseItem || !input.IsHeld(Control.Item))
            {
                holdToUseItem = null;
                return;
            }

            holdToUseFrames++;
            if (holdToUseFrames >= PlaytestFlags.ConsumeFrames)
            {
                holdToUseItem = null;
                character.inventory.UseSelectedItem(Control.Item);
            }
            else if (character.IsMainChar())
            {
                character.world.hud.SetHoldToUseAlert(holdToUseFrames, PlaytestFlags.ConsumeFrames);
            }
        }

        // Holding into the same bush long enough hides in it
        void UpdateBushHide()
        {
            if (bushInFront is not TileClumpInstance bush || !IsHeldHelper(Control.FromDirection(character.dir)))
            {
                bushPushFrames = 0;
                return;
            }

            if (pushedBush is not TileClumpInstance prevBush || prevBush.i1 != bush.i1 || prevBush.j1 != bush.j1)
            {
                pushedBush = bush;
                bushPushFrames = 0;
            }

            bushPushFrames++;
            if (bushPushFrames >= BushHideState.EnterFrames)
            {
                character.ChangeState(new BushHideState(character, bush));
            }
        }

        public PotentialAction? GetPotentialAction()
        {
            PotentialAction? best = null;
            Fd bestPriority = default;
            using var actorCollisionsContext = actorCollisions.Use();
            List<ActorCollision> actorCollisionsResults = actorCollisionsContext.list;
            character.colliderComponent.GetMainActorCollisions(actorCollisionsResults, character.directionComponent.ForwardFdVec(2));
            using var tileCollisionsContext = tileCollisions.Use();
            List<TileCollision> tileCollisionsResults = tileCollisionsContext.list;
            character.colliderComponent.GetMainTileCollisions(tileCollisionsResults, character.directionComponent.ForwardFdVec(2));

            foreach (ActorCollision actorCollision in actorCollisionsResults)
            {
                ConsiderPotentialAction(new PotentialAction(character, new CollectFieldItemPA(character, actorCollision)), ref best, ref bestPriority);
                ConsiderPotentialAction(new PotentialAction(character, new LiftActorPA(character, actorCollision)), ref best, ref bestPriority);
                ConsiderPotentialAction(new PotentialAction(character, new BuyItemPA(character, actorCollision)), ref best, ref bestPriority);
                ConsiderPotentialAction(new PotentialAction(character, new StartDialogPA(character, actorCollision)), ref best, ref bestPriority);
                ConsiderPotentialAction(new PotentialAction(character, new PullMasterSwordPA(character, actorCollision)), ref best, ref bestPriority);
                ConsiderPotentialAction(new PotentialAction(character, new TakePortalPA(character, actorCollision)), ref best, ref bestPriority);
                ConsiderPotentialAction(new PotentialAction(character, new BreakCrystalPA(character, actorCollision)), ref best, ref bestPriority);
            }

            bushInFront = null;
            foreach (TileCollision tileCollision in tileCollisionsResults)
            {
                var liftTileClump = new LiftTileClumpPA(character, tileCollision);
                if (bushInFront == null && liftTileClump.nullableTileClumpInstance is TileClumpInstance bush &&
                    liftTileClump.GetPriority(character) != null && BushHideState.CanHideIn(character, bush))
                {
                    bushInFront = bush;
                }
                ConsiderPotentialAction(new PotentialAction(character, liftTileClump), ref best, ref bestPriority);
                ConsiderPotentialAction(new PotentialAction(character, new OpenChestPA(character, tileCollision)), ref best, ref bestPriority);
                ConsiderPotentialAction(new PotentialAction(character, new SleepPA(character, tileCollision)), ref best, ref bestPriority);
                ConsiderPotentialAction(new PotentialAction(character, new StartDialogPA(character, tileCollision)), ref best, ref bestPriority);
            }

            return best;
        }

        static void ConsiderPotentialAction(PotentialAction candidate, ref PotentialAction? best, ref Fd bestPriority)
        {
            Fd? priority = candidate.GetPriorityExternal();
            if (priority == null) return;

            // Lower values have higher priority; keep the first candidate on ties.
            if (best == null || priority.Value < bestPriority)
            {
                best = candidate;
                bestPriority = priority.Value;
            }
        }

        public override InputMoveData? MoveCode()
        {
            return BasicWalkMoveCode();
        }
    }
}
