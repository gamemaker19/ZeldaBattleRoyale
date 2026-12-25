using Pathfinding;
using Shared;

namespace Royale2D
{
    // Bots, dumb ones too, head for a field item placed in the map that they'd want (i.e. a sword in the woods), anywhere on it, like ChestBN
    // does for chests, once there are no chests left for them. Each placed item has its closest nav mesh node worked out on load (World.placedFieldItems)
    public class PlacedFieldItemBNEligibility
    {
        const int CheckFrames = 60;
        // Long enough not to keep retrying one that's really out of reach, short enough that one that failed for a passing reason comes back
        const int FailedItemSkipFrames = 30 * 60;

        readonly Bot bot;
        Character character => bot.character;
        World world => bot.world;

        readonly BotCooldown checkCooldown;
        readonly Dictionary<FieldItem, int> failedItems = [];
        // Filled on the main thread before each search and only read during it, so the pathfinding thread never sees it change
        readonly HashSet<NavMeshNode> targetNodes = [];
        readonly NoAllocList<NavMeshNode> nodePath = new();

        public PlacedFieldItemBNEligibility(Bot bot)
        {
            this.bot = bot;
            checkCooldown = new BotCooldown(bot, CheckFrames);
        }

        public async ValueTask<PlacedFieldItemBN?> GetEligibleBehaviorAsync()
        {
            if (bot.behaviorNode is PlacedFieldItemBN current && !current.IsDoneOrAborted()) return current;
            // Only once chests run out, or every bot would walk past the chests around it for the same far off item
            if (world.placedFieldItems.Count == 0 || bot.chestBNEligibility.GoesForChests() || !checkCooldown.IsReady()) return null;
            checkCooldown.MarkChecked();

            targetNodes.Clear();
            foreach ((FieldItem item, _, NavMeshNode node) in world.placedFieldItems)
            {
                if (IsWanted(item)) targetNodes.Add(node);
            }
            if (targetNodes.Count == 0) return null;

            NavMeshNode? startNode = await bot.FindClosestNodeToCharacterAsync();
            if (startNode == null) return null;

            using var nodePathContext = nodePath.Use();
            List<NavMeshNode> nodePathResults = nodePathContext.list;
            await new NodePathfinder(world.pathfinderNoAllocObjectPool.BorrowNodePathfinderNoAllocCache()).FindPathToNearestNodeAsync(bot, "PlacedFieldItemBN", nodePathResults, startNode, targetNodes.Contains, bot.GetPathfindingCostToNode, isLinkPathable: IsLinkPathable);
            // The item can be picked up by someone else while the search runs
            if (nodePathResults.Count == 0 || GetWantedItemAt(nodePathResults[^1]) is not (FieldItem target, GridCoords loadPickupCoords)) return null;
            // Where it lies now, in case it was nudged since load
            FdPoint renderPos = target.GetRenderPos();
            GridCoords itemTile = new(renderPos.y.intVal / 8, renderPos.x.intVal / 8);
            GridCoords pickupCoords = BotItemTargeter.GetWalkableFootprintOver(bot.pathfinder, target.section.baseLayer.tileGrid, itemTile) ?? loadPickupCoords;

            bot.BotLog($"PlacedFieldItemBN heading for {BotItemTargeter.DescribePickup(target)} in {target.section.name}, standing at {pickupCoords} by its nav node at {nodePathResults[^1].coords}");
            return new PlacedFieldItemBN(bot, target, new MoveBN(bot, nodePathResults, pickupCoords, target.section, debugReason: "placed field item"));
        }

        bool IsWanted(FieldItem item)
        {
            return !item.isDestroyed
                && !bot.unpickupableFieldItems.Contains(item)
                && !(failedItems.TryGetValue(item, out int skipUntil) && bot.updateFrame < skipUntil)
                && bot.inventoryManager.CanCollect(item.inventoryItem)
                && !bot.inventoryManager.IsRedundant(item.inventoryItem)
                && bot.inventoryManager.GetPickupScore(item.inventoryItem) > 0
                && !bot.IsPointInStormOrRiskZone(item.section, item.pos);
        }

        (FieldItem, GridCoords)? GetWantedItemAt(NavMeshNode node)
        {
            foreach ((FieldItem item, GridCoords pickupCoords, NavMeshNode itemNode) in world.placedFieldItems)
            {
                if (itemNode == node && IsWanted(item)) return (item, pickupCoords);
            }
            return null;
        }

        // Like ChestBN: a dumb bot evades the storm the moment it leaves the next circle, so a route out of it would just get cut short
        // and retried over and over. Read on pathfinding threads, where isSmart changing mid-search is a benign race
        bool IsLinkPathable(NavMeshNode from, NavMeshNode to)
        {
            if (!bot.IsNavMeshLinkWalkable(from, to)) return false;
            return bot.isSmart || to.mapSection == null || !bot.IsPointInStormOrRiskZone(to.mapSection, to.coords);
        }

        public void MarkFailed(FieldItem item)
        {
            failedItems[item] = bot.updateFrame + FailedItemSkipFrames;
            checkCooldown.MakeReady();
        }
    }

    public class PlacedFieldItemBN : FieldItemTripBN
    {
        public PlacedFieldItemBN(Bot bot, FieldItem item, MoveBN moveBN) : base(bot, item, moveBN)
        {
        }

        protected override void OnGaveUp() => bot.placedFieldItemBNEligibility.MarkFailed(item);
    }
}
