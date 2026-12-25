namespace Royale2D
{
    public class DropItemBN : BehaviorNode
    {
        enum DropItemStage
        {
            DropLowestValueItem,
            TurnBackToTarget,
            PickUpTarget
        }

        const int MaxDropItemFrames = 180;
        const int TurnAwayDelayFrames = 2;
        const int TurnBackDelayFrames = 2;
        const int MaxTurnBackPotentialActionFrames = 30;
        const int MoveToItemCenterThreshold = 2;

        readonly FieldItem? fieldItem;
        readonly FdPoint targetPos;
        readonly bool shouldPickUpTarget;
        readonly InventoryItem replacementItem;
        DropItemStage stage;
        int elapsedFrames;
        int turnAwayDelayElapsed;
        int turnBackDelayElapsed;
        int turnBackPotentialActionFrames;
        // The lower tier being tossed for an upgrade. An upgrade is a 1:1 swap, so once it's gone the upgrade is picked up without
        // re-planning. A fresh plan would treat the upgrade as a general item needing room for unfilled reserved slots, and toss more
        // (or give up and leave both behind)
        InventoryItem? swappedLowerTierItem;

        public DropItemBN(Bot bot, FieldItem fieldItem) : base(bot)
        {
            this.fieldItem = fieldItem;
            this.targetPos = fieldItem.pos;
            this.shouldPickUpTarget = true;
            this.replacementItem = fieldItem.inventoryItem;
        }

        public DropItemBN(Bot bot, FdPoint targetPos, InventoryItem replacementItem) : base(bot)
        {
            this.targetPos = targetPos;
            this.replacementItem = replacementItem;
        }

        public override BehaviorInputs Update()
        {
            inputs.Clear();

            if (fieldItem?.isDestroyed == true)
            {
                status = BehaviorStatus.Done;
                return inputs;
            }

            elapsedFrames++;
            if (elapsedFrames > MaxDropItemFrames)
            {
                Abort("DropItemBN timed out.");
                return inputs;
            }

            if (character.charState is not IdleState)
            {
                return inputs;
            }

            if (stage == DropItemStage.DropLowestValueItem)
            {
                UpdateDropLowestValueItem();
            }
            else if (stage == DropItemStage.TurnBackToTarget)
            {
                UpdateTurnBackToTarget();
            }
            else if (stage == DropItemStage.PickUpTarget)
            {
                UpdatePickUpTarget();
            }

            return inputs;
        }

        void UpdateDropLowestValueItem()
        {
            if (swappedLowerTierItem != null && !character.inventory.items.Contains(swappedLowerTierItem))
            {
                FinishDropping();
                return;
            }

            if (!bot.inventoryManager.TryGetCollectPlan(replacementItem, out int slotToDrop))
            {
                Abort("Target item is no longer collectible.");
                return;
            }

            if (slotToDrop == -1)
            {
                FinishDropping();
                return;
            }

            // Toss away from the target so the dropped item doesn't land on it
            inputs.held.Add(FaceAwayFromTargetInput());
            if (turnAwayDelayElapsed < TurnAwayDelayFrames)
            {
                turnAwayDelayElapsed++;
                return;
            }

            // Selecting and tossing are both special actions, and only one is synced per frame
            if (character.inventory.selectedItemIndex != slotToDrop)
            {
                inputs.pressed.Add(Control.GetSelectItemControl(slotToDrop));
                return;
            }

            swappedLowerTierItem = bot.inventoryManager.GetLowerTierItemToSwap(replacementItem);
            inputs.pressed.Add(Control.Toss);
        }

        void FinishDropping()
        {
            if (shouldPickUpTarget)
            {
                stage = DropItemStage.TurnBackToTarget;
            }
            else
            {
                status = BehaviorStatus.Done;
            }
        }

        void UpdateTurnBackToTarget()
        {
            AddInputsTowardFieldItemCenter(inputs.held);
            if (turnBackDelayElapsed < TurnBackDelayFrames)
            {
                turnBackDelayElapsed++;
                return;
            }

            if (CurrentPotentialActionCollectsTarget())
            {
                stage = DropItemStage.PickUpTarget;
                return;
            }

            turnBackPotentialActionFrames++;
            if (turnBackPotentialActionFrames > MaxTurnBackPotentialActionFrames)
            {
                Abort("Timed out turning back to target item.");
            }
        }

        void UpdatePickUpTarget()
        {
            AddInputsTowardFieldItemCenter(inputs.held);
            inputs.pressed.Add(Control.Action);
        }

        bool CurrentPotentialActionCollectsTarget()
        {
            if (character.charState is not IdleState idleState)
            {
                return false;
            }

            if (fieldItem == null)
            {
                return false;
            }

            PotentialAction? potentialAction = idleState.GetPotentialAction();
            return potentialAction is PotentialAction action && action.IsCollectingFieldItem(fieldItem);
        }

        string FaceAwayFromTargetInput()
        {
            FdPoint delta = bot.GetCurrentOrPredictedCenterPos().DirTo(targetPos);
            if (delta.x.abs > delta.y.abs) return delta.x.sign < 0 ? Control.Right : Control.Left;
            return delta.y.sign < 0 ? Control.Down : Control.Up;
        }

        void AddInputsTowardFieldItemCenter(List<string> heldInputs)
        {
            FdPoint delta = bot.GetCurrentOrPredictedCenterPos().DirTo(targetPos);

            if (delta.x < -MoveToItemCenterThreshold) heldInputs.Add(Control.Left);
            else if (delta.x > MoveToItemCenterThreshold) heldInputs.Add(Control.Right);

            if (delta.y < -MoveToItemCenterThreshold) heldInputs.Add(Control.Up);
            else if (delta.y > MoveToItemCenterThreshold) heldInputs.Add(Control.Down);
        }

        void Abort(string reason)
        {
            status = BehaviorStatus.Aborted;
            if (fieldItem != null)
            {
                bot.MarkFieldItemUnpickupable(fieldItem);
            }
#if DEBUG
            bot.BotLog($"DropItemBN aborted: {reason}");
#endif
        }
    }
}
