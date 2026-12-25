using Pathfinding;
using Shared;

namespace Royale2D
{
    // Bots picked by LegendaryDropChase, smart or dumb, go for a dropped master sword or found triforce. Ranks right below the master
    // sword rush, so only combat and the like come first, which is what makes it a contest when several chasers meet there
    public class LegendaryItemBNEligibility
    {
        const int CheckFrames = 30;

        readonly Bot bot;
        Character character => bot.character;
        World world => bot.world;

        readonly BotCooldown checkCooldown;
        readonly NoAllocList<NavMeshNode> nodePath = new();

        public LegendaryItemBNEligibility(Bot bot)
        {
            this.bot = bot;
            checkCooldown = new BotCooldown(bot, CheckFrames);
        }

        public async ValueTask<LegendaryItemBN?> GetEligibleBehaviorAsync()
        {
            if (bot.behaviorNode is LegendaryItemBN current && !current.IsDoneOrAborted()) return current;
            if (!checkCooldown.IsReady()) return null;
            checkCooldown.MarkChecked();

            if (world.legendaryDropChase.GetChaseFor(character) is not (FieldItem item, GridCoords pickupCoords, NavMeshNode endNode)) return null;
            if (!bot.IsPointOfInterestSafe(item.section, item.pos)) return null;

            NavMeshNode? startNode = await bot.FindClosestNodeToCharacterAsync();
            if (startNode == null) return null;

            using var nodePathContext = nodePath.Use();
            List<NavMeshNode> nodePathResults = nodePathContext.list;
            await new NodePathfinder(world.pathfinderNoAllocObjectPool.BorrowNodePathfinderNoAllocCache()).FindBestPathAsync(bot, "LegendaryItemBN", nodePathResults, startNode, endNode, bot.GetPathfindingCostToNode, isLinkPathable: bot.IsNavMeshLinkWalkable);
            if (nodePathResults.Count == 0)
            {
                bot.BotLog($"No node path to the dropped {BotItemTargeter.DescribePickup(item)}, leaving it to other chasers");
                world.legendaryDropChase.Leave(character, item);
                return null;
            }
            if (StormCenterPathing.CanCling(bot) && !StormCenterPathing.IsRouteSurvivable(bot, "LegendaryItemBN", nodePathResults, pickupCoords, item.section))
            {
                world.legendaryDropChase.Leave(character, item);
                return null;
            }
            // It can be picked up or nudged while the search runs
            if (item.isDestroyed) return null;

            bot.BotLog($"LegendaryItemBN heading for the dropped {BotItemTargeter.DescribePickup(item)} in {item.section.name}, standing at {pickupCoords}");
            return new LegendaryItemBN(bot, item, new MoveBN(bot, nodePathResults, pickupCoords, item.section, debugReason: "legendary item"));
        }
    }

    public class LegendaryItemBN : FieldItemTripBN
    {
        public LegendaryItemBN(Bot bot, FieldItem item, MoveBN moveBN) : base(bot, item, moveBN)
        {
        }

        protected override void OnGaveUp() => world.legendaryDropChase.Leave(character, item);

        // Stops once LegendaryDropChase no longer has this bot chasing it (i.e. it became redundant), since a replacement gets picked
        public override BehaviorInputs Update()
        {
            if (!item.isDestroyed && world.legendaryDropChase.GetChaseFor(character)?.item != item)
            {
                bot.BotLog($"No longer chasing the dropped {BotItemTargeter.DescribePickup(item)}");
                inputs.Clear();
                status = BehaviorStatus.Aborted;
                return inputs;
            }
            // Ranks above evading the storm, so a drop the storm swallowed would pull chasers to their deaths
            if (!item.isDestroyed && !bot.IsPointOfInterestSafe(item.section, item.pos))
            {
                bot.BotLog($"The dropped {BotItemTargeter.DescribePickup(item)} is in the storm, leaving it");
                world.legendaryDropChase.Leave(character, item);
                inputs.Clear();
                status = BehaviorStatus.Aborted;
                return inputs;
            }
            return base.Update();
        }
    }
}
