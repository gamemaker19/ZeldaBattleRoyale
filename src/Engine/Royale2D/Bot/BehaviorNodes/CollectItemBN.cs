namespace Royale2D
{
    public class CollectItemBNEligibility
    {
        Bot bot;
        BotItemTargeter targeter;
        public int checkFrames = 10;
        // Not a BotTimer: Bot.GetBehaviorNode() runs every other frame at best, so an absolute (frameNum + priority) % 10
        // window could alias and never be hit again, leaving the bot unable to target a new item after its first pickup
        readonly BotCooldown checkCooldown;

        // Mid-fight scans run on their own, slower cooldown, since they come on top of combat's own scans
        const int CombatInterruptCheckFrames = 30;
        // Only high value items, in BotInventoryManager.GetPickupScore terms
        const int CombatInterruptMinScore = 80;
        readonly BotCooldown combatInterruptCooldown;

        public CollectItemBNEligibility(Bot bot)
        {
            this.bot = bot;
            targeter = new BotItemTargeter(bot);
            checkCooldown = new BotCooldown(bot, checkFrames);
            combatInterruptCooldown = new BotCooldown(bot, CombatInterruptCheckFrames);
        }

        // Ranked above combat: breaks off a fight for a high value item the bot can get to before its target can. Only strict to start,
        // and once started it carries on until the pickup is done, so the bot doesn't flip flop between the item and the fight
        public async ValueTask<BehaviorNode?> GetCombatInterruptBehaviorAsync()
        {
            if (bot.behaviorNode is CollectItemBN { interruptedCombat: true } current && !current.IsDoneOrAborted())
            {
                return current;
            }

            // Keeps the dodge going, rather than letting combat below replace it and discard the pickup it paused
            if (bot.behaviorNode is DodgeBN dodgeBN && bot.pausedBehaviorNode is CollectItemBN { interruptedCombat: true } paused && !paused.IsDoneOrAborted())
            {
                return dodgeBN;
            }

            if (bot.behaviorNode is not CombatBN combatBN || combatBN.IsDoneOrAborted() || !combatInterruptCooldown.IsReady())
            {
                return null;
            }

            bool foundTarget = await targeter.InitTargetAsync(CombatInterruptMinScore, contester: combatBN.target);
            combatInterruptCooldown.MarkChecked();
            if (!foundTarget)
            {
                return null;
            }

            bot.BotLog($"Breaking off the fight with {combatBN.target.player.name} for {BotItemTargeter.DescribePickup(targeter.target)}");
            CollectItemBN collectItemBN = new(bot, targeter, interruptedCombat: true);
            targeter = new BotItemTargeter(bot);
            return collectItemBN;
        }

        public async ValueTask<CollectItemBN?> GetEligibleBehaviorAsync()
        {
            if (!checkCooldown.IsReady())
            {
                if (bot.behaviorNode is CollectItemBN current)
                {
                    return current;
                }

                return null;
            }

            bool foundTarget = await targeter.InitTargetAsync();
            checkCooldown.MarkChecked();
            if (foundTarget)
            {
                CollectItemBN collectItemBN = new(bot, targeter);
                targeter = new BotItemTargeter(bot);
                return collectItemBN;
            }

            if (bot.behaviorNode is CollectItemBN current2)
            {
                return current2;
            }

            return null;
        }
    }

    public class CollectItemBN : BehaviorNode
    {
        const int MaxCollectItemFrames = 300;
        const int MaxMoveToPotentialActionFrames = 100;
        const int MoveToItemCenterThreshold = 2;
        // Stepping toward the item from the stand spot can push straight into a wall, which no amount of waiting gets past
        const int MaxBlockedStepFrames = 15;
        int blockedStepFrames;
        FdPoint lastStepPos;

        readonly BotItemTargeter targeter;
        DropItemBN? dropItemBN;
        ValueTask<bool>? checkTargetValidTask;
        int moveToPotentialActionFrames;
        // Not counted from createdFrame, so time paused behind a dodge doesn't eat into the mid-fight time limit
        int activeFrames;

        // For the bot story
        const int PickupStatusLogFrames = 60;
        bool loggedArrival;
        int pickupFrames;
        int actionPresses;

        public readonly bool interruptedCombat;

        public CollectItemBN(Bot bot, BotItemTargeter targeter, bool interruptedCombat = false) : base(bot)
        {
            this.targeter = targeter;
            this.interruptedCombat = interruptedCombat;
        }

        public override void OnEnter()
        {
            bot.BotLog($"Going to pick up {BotItemTargeter.DescribePickup(targeter.target)}: {targeter.DescribePlan()}");
        }

        public Actor target => targeter.target;

        // Lower wins (see Bot.ChangeBehaviorNode), so negated: only a more valuable item takes over the walk to the current one
        public override int TiebreakPriorityOld() => GetTiebreakPriority();
        public override int TiebreakPriorityNew() => GetTiebreakPriority();

        int GetTiebreakPriority()
        {
            if (targeter.target is FieldItem fieldItem)
            {
                return -bot.inventoryManager.GetCandidateValue(fieldItem.inventoryItem);
            }
            return 0;
        }

        public override BehaviorInputs Update()
        {
            inputs.Clear();
            activeFrames++;

            if (dropItemBN != null)
            {
                BehaviorInputs dropInputs = dropItemBN.Update();
                if (dropItemBN.status == BehaviorStatus.Done)
                {
                    status = BehaviorStatus.Done;
                }
                else if (dropItemBN.status == BehaviorStatus.Aborted)
                {
                    AbortFieldItemTarget("DropItemBN aborted.");
                }
                return dropInputs;
            }

            if (checkTargetValidTask == null)
            {
                checkTargetValidTask = targeter.UpdateAndCheckIfValidAsync();
            }
            else if (checkTargetValidTask.Value.IsCompleted)
            {
                bool isTargetValid = checkTargetValidTask.Value.TryGetResult(bot, out bool result) && result;
                checkTargetValidTask = null;
                if (!isTargetValid)
                {
                    if (targeter.replanFoundNoPath)
                    {
                        status = BehaviorStatus.Aborted;
                        LogAbort("No path to target item after it moved.");
                    }
                    else if (targeter.target is FieldItem fieldItem && !fieldItem.isDestroyed)
                    {
                        AbortFieldItemTarget("Target item became invalid before pickup.");
                    }
                    else
                    {
                        if (targeter.target.isDestroyed) bot.BotLog($"{BotItemTargeter.DescribePickup(targeter.target)} is gone (picked up by this bot or someone else)");
                        else bot.BotLog($"{BotItemTargeter.DescribePickup(targeter.target)} can't be collected anymore");
                        status = BehaviorStatus.Done;
                    }
                    return inputs;
                }
            }

            // Ranks above combat, so it must always end on its own, or the bot would stand there while its target hits it
            if (interruptedCombat && activeFrames > MaxCollectItemFrames)
            {
                AbortFieldItemTarget("Timed out going for the item mid-fight.");
                return inputs;
            }

            if (targeter.moveBN.status == BehaviorStatus.Aborted)
            {
                status = BehaviorStatus.Aborted;
                LogAbort("Move to target item aborted.");
                return inputs;
            }

            if (targeter.moveBN.status != BehaviorStatus.Done)
                return targeter.moveBN.Update();
            else
            {
                if (!loggedArrival)
                {
                    loggedArrival = true;
                    bot.BotLog($"Arrived to pick up {BotItemTargeter.DescribePickup(targeter.target)}: {DescribePickupState()}");
                }
                AddCollectInputs(inputs, targeter.target);
                LogPickupStatusIfDue(inputs);
                return inputs;
            }
        }

        void LogPickupStatusIfDue(BehaviorInputs inputs)
        {
            if (++pickupFrames % PickupStatusLogFrames != 0) return;
            bot.BotLog($"Still trying to pick up {BotItemTargeter.DescribePickup(targeter.target)} after {pickupFrames} frames: {DescribePickupState()}, holding {MoveBN.DescribeControls(inputs.held)}, {actionPresses} Action presses, frames without the pickup action {moveToPotentialActionFrames}/{MaxMoveToPotentialActionFrames}");
        }

        string DescribePickupState()
        {
            FdPoint offset = bot.GetCurrentOrPredictedCenterPos().DirTo(targeter.target.pos);
            string needsFacing = targeter.pickupApproachDirection is Direction dir ? $", needs to face {dir}" : "";
            string room = targeter.target is FieldItem fieldItem ? $", has room: {character.inventory.HasRoomFor(fieldItem.inventoryItem.itemType)}" : "";
            return $"item offset {offset.x.intVal},{offset.y.intVal}, facing {character.dir}{needsFacing}, state {character.charState.GetType().Name}, pickup action offered: {(targeter.target is FieldItem item && CurrentPotentialActionCollects(item))}{room}";
        }

        public override GridCoordsPathData? GetCurrentPathData()
        {
            return targeter.moveBN.GetCurrentPathData();
        }

        void AddCollectInputs(BehaviorInputs inputs, Actor target)
        {
            if (character.charState is not IdleState)
            {
                return;
            }

            // Collected by touch. The stand spot can leave it out of reach, i.e. one in a bush beside the nearest walkable tile, so step
            // toward it, and give up on it if that doesn't get it
            if (target is not FieldItem fieldItem)
            {
                AddInputsTowardTargetCenter(inputs.held, target);
                if (moveToPotentialActionFrames++ >= MaxMoveToPotentialActionFrames)
                {
                    AbortFieldItemTarget("Timed out trying to touch the target collectable.");
                }
                else if (IsStepBlocked(inputs.held))
                {
                    AbortFieldItemTarget("Blocked by a wall stepping toward the target collectable.");
                }
                return;
            }

            AddInputsTowardTargetCenter(inputs.held, fieldItem);

            if (!CurrentPotentialActionCollects(fieldItem))
            {
                if (IsStepBlocked(inputs.held))
                {
                    AbortFieldItemTarget("Blocked by a wall stepping toward target item for pickup action.");
                    return;
                }

                if (moveToPotentialActionFrames >= MaxMoveToPotentialActionFrames)
                {
                    AbortFieldItemTarget("Timed out moving to target item for pickup action.");
                    return;
                }

                moveToPotentialActionFrames++;
                return;
            }

            moveToPotentialActionFrames = 0;
            if (!bot.inventoryManager.NeedsDropBeforeCollect(fieldItem.inventoryItem))
            {
                inputs.pressed.Add(Control.Action);
                if (actionPresses++ == 0) bot.BotLog($"Pressing Action to pick up {BotItemTargeter.DescribePickup(fieldItem)}");
                return;
            }

            bot.BotLog($"Dropping an item first to make room for {BotItemTargeter.DescribePickup(fieldItem)}");
            dropItemBN = new DropItemBN(bot, fieldItem);
            inputs.Clear();
        }

        bool IsStepBlocked(List<string> heldInputs)
        {
            bool blocked = heldInputs.Count > 0 && character.pos == lastStepPos;
            lastStepPos = character.pos;
            blockedStepFrames = blocked ? blockedStepFrames + 1 : 0;
            return blockedStepFrames >= MaxBlockedStepFrames;
        }

        bool CurrentPotentialActionCollects(FieldItem fieldItem)
        {
            if (character.charState is not IdleState idleState)
            {
                return false;
            }

            PotentialAction? potentialAction = idleState.GetPotentialAction();
            return potentialAction is PotentialAction action && action.IsCollectingFieldItem(fieldItem);
        }

        void AbortFieldItemTarget(string reason)
        {
            status = BehaviorStatus.Aborted;
            if (targeter.target is FieldItem fieldItem)
            {
                bot.MarkFieldItemUnpickupable(fieldItem);
            }
            else
            {
                bot.unreachableCollectables.Add(targeter.target);
            }

            LogAbort(reason);
        }

        void LogAbort(string reason)
        {
#if DEBUG
            bot.BotLog($"CollectItemBN aborted: {reason}");
#endif
        }

        void AddInputsTowardTargetCenter(List<string> heldInputs, Actor target)
        {
            FdPoint delta = bot.GetCurrentOrPredictedCenterPos().DirTo(target.pos);

            if (targeter.pickupApproachDirection is Direction approachDir)
            {
                // The item is embedded in a wall/chest tile and BotItemTargeter already determined the one
                // direction that can actually trigger the pickup's collision probe. BasicWalkMoveCode always lets
                // a held vertical input silently override a held horizontal one (and vice versa isn't safe either),
                // so we must hold exactly one key at a time: fix perpendicular alignment first if it's off by more
                // than the pickup's own alignment tolerance, otherwise hold the approach direction so the character
                // actually ends up facing the item instead of flipping away from it.
                AddSingleAxisApproachInput(heldInputs, delta, approachDir);
                return;
            }

            if (delta.x < -MoveToItemCenterThreshold) heldInputs.Add(Control.Left);
            else if (delta.x > MoveToItemCenterThreshold) heldInputs.Add(Control.Right);

            if (delta.y < -MoveToItemCenterThreshold) heldInputs.Add(Control.Up);
            else if (delta.y > MoveToItemCenterThreshold) heldInputs.Add(Control.Down);
        }

        // Matches the pixelWidth/pixelHeight tolerance Character.IsFacingAndCloseToPos is called with for field
        // item pickups (see CollectFieldItemPA.GetPriority), halved since it's a perpendicular-distance threshold.
        const int PerpendicularAlignThreshold = CollectFieldItemPA.PickupFacingTolerance / 2;

        void AddSingleAxisApproachInput(List<string> heldInputs, FdPoint delta, Direction approachDir)
        {
            bool approachIsHorizontal = approachDir == Direction.Left || approachDir == Direction.Right;
            Fd perpendicularDelta = approachIsHorizontal ? delta.y : delta.x;

            if (perpendicularDelta < -PerpendicularAlignThreshold)
            {
                heldInputs.Add(approachIsHorizontal ? Control.Up : Control.Left);
                return;
            }
            if (perpendicularDelta > PerpendicularAlignThreshold)
            {
                heldInputs.Add(approachIsHorizontal ? Control.Down : Control.Right);
                return;
            }

            heldInputs.Add(Control.FromDirection(approachDir));
        }
    }
}
