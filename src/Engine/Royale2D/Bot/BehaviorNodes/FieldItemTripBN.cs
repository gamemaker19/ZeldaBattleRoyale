namespace Royale2D
{
    // A trip to a field item that can be anywhere on the map: walks a node path to the footprint to stand on to pick it up, then picks it
    // up with a CollectItemBN aimed at it, so dumb bots can too. Smart bots' own CollectItemBN, which ranks above, usually takes over once
    // the item is in view. Subclasses pick the item and say what giving up on it means
    public abstract class FieldItemTripBN : BehaviorNode
    {
        // How often to retry planning the pickup after arriving, if the last try found nothing
        const int TargetRetryFrames = 30;
        // After arriving, how long to keep trying to plan the pickup before giving up
        const int ArrivedGiveUpFrames = 120;

        protected readonly FieldItem item;
        readonly MoveBN moveBN;
        readonly FdPoint startItemPos;
        readonly BotItemTargeter targeter;
        ValueTask<bool>? targetTask;
        int lastTargetTryFrame = int.MinValue / 2;
        int arrivedFrames;
        CollectItemBN? collectItemBN;

        protected FieldItemTripBN(Bot bot, FieldItem item, MoveBN moveBN) : base(bot)
        {
            this.item = item;
            this.moveBN = moveBN;
            startItemPos = item.pos;
            targeter = new BotItemTargeter(bot);
        }

        protected abstract void OnGaveUp();

        public override BehaviorInputs Update()
        {
            inputs.Clear();
            if (collectItemBN != null) return UpdateCollect(collectItemBN);

            if (item.isDestroyed)
            {
                bot.BotLog($"{BotItemTargeter.DescribePickup(item)} is gone (picked up by someone else)");
                status = BehaviorStatus.Done;
                return inputs;
            }

            // Nudged or knocked away, so the planned spot is stale. Not a give up, the next pick plans for where it is now
            if (item.pos != startItemPos)
            {
                bot.BotLog($"{BotItemTargeter.DescribePickup(item)} moved, replanning");
                status = BehaviorStatus.Aborted;
                return inputs;
            }

            if (moveBN.status == BehaviorStatus.Aborted)
            {
                GiveUp("the move there aborted");
                return inputs;
            }
            if (moveBN.status != BehaviorStatus.Done) return moveBN.Update();

            // Standing on the item, so the pickup's plan is just to press for it
            if (targetTask != null)
            {
                if (!targetTask.Value.IsCompleted) return inputs;

                bool found = targetTask.Value.TryGetResult(bot, out bool result) && result;
                targetTask = null;
                if (found)
                {
                    collectItemBN = new CollectItemBN(bot, targeter);
                    collectItemBN.OnEnter();
                    return UpdateCollect(collectItemBN);
                }
            }
            else if (bot.updateFrame - lastTargetTryFrame >= TargetRetryFrames)
            {
                lastTargetTryFrame = bot.updateFrame;
                targetTask = targeter.InitGivenTargetAsync(item);
            }

            if (++arrivedFrames > ArrivedGiveUpFrames) GiveUp("couldn't plan picking it up after arriving");
            return inputs;
        }

        void GiveUp(string reason)
        {
            bot.BotLog($"{GetType().Name} gave up on {BotItemTargeter.DescribePickup(item)}: {reason}");
            OnGaveUp();
            status = BehaviorStatus.Aborted;
        }

        BehaviorInputs UpdateCollect(CollectItemBN collect)
        {
            BehaviorInputs collectInputs = collect.Update();
            if (collect.IsDoneOrAborted())
            {
                status = collect.status;
                if (status == BehaviorStatus.Aborted) OnGaveUp();
            }
            return collectInputs;
        }

        public override void OnExit()
        {
            collectItemBN?.OnExit();
        }

        public override GridCoordsPathData? GetCurrentPathData()
        {
            return collectItemBN?.GetCurrentPathData() ?? moveBN.GetCurrentPathData();
        }
    }
}
