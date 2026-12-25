using Shared;

namespace Royale2D
{
    public class OpenChestBN : BehaviorNode
    {
        const int MaxOpenChestFrames = 15;
        readonly NavMeshNode chestNode;
        readonly FieldItem? firstDroppedFieldItemBeforeOpen;
        bool capturedDroppedFieldItems;
        // What the chest left on the ground, picked up one at a time. A big chest's items always land there, so without this the
        // bot would walk off without them, and dumb bots never go for field items on their own
        readonly List<FieldItem> droppedFieldItems = [];
        BotItemTargeter? targeter;
        ValueTask<bool>? targetTask;
        CollectItemBN? collectItemBN;
        int elapsedFrames;

        public OpenChestBN(Bot bot, NavMeshNode chestNode) : base(bot)
        {
            this.chestNode = chestNode;
            firstDroppedFieldItemBeforeOpen = GetFirstDroppedFieldItem();
        }

        public override BehaviorInputs Update()
        {
            inputs.Clear();

            CaptureDroppedFieldItems();
            if (collectItemBN != null) return UpdateCollect(collectItemBN);
            if (targetTask != null) return UpdateTargetTask(targetTask.Value);
            if (IsWaitingForDroppedFieldItemsToLand()) return inputs;
            if (droppedFieldItems.Count > 0)
            {
                FieldItem next = droppedFieldItems[0];
                droppedFieldItems.RemoveAt(0);
                if (!next.isDestroyed)
                {
                    targeter = new BotItemTargeter(bot);
                    targetTask = targeter.InitGivenTargetAsync(next);
                }
                return inputs;
            }

            if (!IsUnopenedChestNode(chestNode) || elapsedFrames >= MaxOpenChestFrames)
            {
                status = BehaviorStatus.Done;
                return inputs;
            }

            elapsedFrames++;
            inputs.held.Add(Control.Up);
            inputs.pressed.Add(Control.Action);
            return inputs;
        }

        public override GridCoordsPathData? GetCurrentPathData() => collectItemBN?.GetCurrentPathData();

        FieldItem? GetFirstDroppedFieldItem()
        {
            return character.lastChestDroppedFieldItems.Count > 0 ? character.lastChestDroppedFieldItems[0] : null;
        }

        void CaptureDroppedFieldItems()
        {
            if (capturedDroppedFieldItems) return;
            FieldItem? first = GetFirstDroppedFieldItem();
            if (first == null || first == firstDroppedFieldItemBeforeOpen) return;
            capturedDroppedFieldItems = true;
            droppedFieldItems.AddRange(character.lastChestDroppedFieldItems);
        }

        bool IsWaitingForDroppedFieldItemsToLand()
        {
            foreach (FieldItem item in droppedFieldItems)
            {
                if (!item.isDestroyed && !item.zComponent.HasLanded()) return true;
            }
            return false;
        }

        // Skipped if it can't be picked up, i.e. a small chest's item that was dropped for not fitting
        BehaviorInputs UpdateTargetTask(ValueTask<bool> task)
        {
            if (!task.IsCompleted) return inputs;
            targetTask = null;
            if (task.TryGetResult(bot, out bool found) && found && targeter != null)
            {
                collectItemBN = new CollectItemBN(bot, targeter);
                collectItemBN.OnEnter();
                return UpdateCollect(collectItemBN);
            }
            return inputs;
        }

        BehaviorInputs UpdateCollect(CollectItemBN collect)
        {
            BehaviorInputs collectInputs = collect.Update();
            if (collect.IsDoneOrAborted()) collectItemBN = null;
            return collectInputs;
        }

        bool IsUnopenedChestNode(NavMeshNode node)
        {
            if (node.type != NavMeshNodeType.Chest)
            {
                return false;
            }

            if (node.mapSection == null)
            {
                throw new Exception($"Chest nav mesh node {node.id} at {node.coords} has no map section.");
            }

            if (node.chestCoords == null)
            {
                throw new Exception($"Chest nav mesh node {node.id} in section {node.mapSection.name} at {node.coords} has no chest coords.");
            }

            TileClumpInstance? tileClumpInstance = node.mapSection.baseLayer.GetTileClumpInstance(node.chestCoords.Value);
            if (tileClumpInstance == null)
            {
                throw new Exception($"Chest nav mesh node {node.id} in section {node.mapSection.name} has chest coords {node.chestCoords.Value}, but that coord does not map to a tile clump.");
            }

            return !tileClumpInstance.Value.tileClump.name.EndsWith("Open");
        }
    }
}
