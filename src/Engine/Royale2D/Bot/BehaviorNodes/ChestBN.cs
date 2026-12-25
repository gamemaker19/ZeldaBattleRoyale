using Pathfinding;
using Shared;
using System.Diagnostics;

namespace Royale2D
{
    public class ChestBNEligibility
    {
        Bot bot;
        Character character => bot.character;
        readonly NoAllocList<NavMeshNode> nodePathToNearestChest = new();
        public int checkFrames = 15;
        readonly BotCooldown checkCooldown;
        // Whether the last check found a chest the bot can get to. Unopened chests can still exist that it can't, i.e. claimed by
        // another bot or behind a rock it can't lift, so this rather than whether any are left decides when there's nothing to open
        public bool lastCheckFoundChest = true;

        public ChestBNEligibility(Bot bot)
        {
            this.bot = bot;
            checkCooldown = new BotCooldown(bot, checkFrames);
        }

        public bool GoesForChests() => (bot.isSmart || !bot.inventoryManager.HasAttackingWeapon()) && lastCheckFoundChest;

        public async ValueTask<ChestBN?> GetEligibleBehaviorAsync()
        {
            if (!bot.isSmart && bot.inventoryManager.HasAttackingWeapon())
            {
                return null;
            }

            if (!checkCooldown.IsReady())
            {
                if (bot.behaviorNode is ChestBN current)
                {
                    return current;
                }

                return null;
            }

            (MoveBN? moveBN, NavMeshNode? chestNode) = await CreateMoveBNToNearestChestAsync();
            checkCooldown.MarkChecked();
            lastCheckFoundChest = moveBN != null;
            if (moveBN == null)
            {
                return null;
            }

            return new ChestBN(bot, moveBN, chestNode!);
        }

        async ValueTask<(MoveBN? moveBN, NavMeshNode? chestNode)> CreateMoveBNToNearestChestAsync()
        {
            using var nodePathToNearestChestContext = nodePathToNearestChest.Use();
            List<NavMeshNode> nodePathToNearestChestResults = nodePathToNearestChestContext.list;
            (MoveBN? moveBN, NavMeshNode? chestNode) = await CreateDirectMoveBNToNearestChestAsync();
            if (moveBN != null)
            {
                return (moveBN, chestNode);
            }

            await FindNodePathToNearestChestAsync(nodePathToNearestChestResults);
            if (nodePathToNearestChestResults.Count == 0)
            {
                bot.BotLog($"Could not find a chest node path");
                return (null, null);
            }
            if (StormCenterPathing.CanCling(bot) && !StormCenterPathing.IsRouteSurvivable(bot, "ChestBN", nodePathToNearestChestResults))
            {
                return (null, null);
            }

            chestNode = GetLastChestNode(nodePathToNearestChestResults);
            moveBN = new MoveBN(bot, nodePathToNearestChestResults, debugReason: "node path to chest");
            return (moveBN, chestNode);
        }

        async ValueTask<(MoveBN? moveBN, NavMeshNode? chestNode)> CreateDirectMoveBNToNearestChestAsync()
        {
            NavMeshNode? chestNode = await character.baseLayer.FindClosestNodeAsync(
                bot,
                bot.pathfinder,
                "TryCreateDirectMoveBNToNearestChest",
                bot.GetPathfindingGridCoords(character),
                Bot.TryCreateDirectMoveBNToNearestChestMaxVisitedTiles,
                node => IsUnopenedChestNode(node) && IsChestTargetSafe(bot, node) && !IsChestReservedByOther(node)
            );
            if (chestNode == null)
            {
                return (null, null);
            }

            MoveBN moveBN = new MoveBN(
                bot,
                destinationGridCoords: chestNode.coords,
                destinationSection: character.section,
                chestToOpen: chestNode,
                debugReason: "direct path to chest");
            return (moveBN, chestNode);
        }

        public async ValueTask FindNodePathToNearestChestAsync(List<NavMeshNode> path)
        {
            path.Clear();
            NavMeshNode? startNode = await bot.FindClosestNodeToCharacterAsync();
            if (startNode == null) return;

            await new NodePathfinder(bot.world.pathfinderNoAllocObjectPool.BorrowNodePathfinderNoAllocCache()).FindPathToNearestNodeAsync(bot, "ChestBN", path, startNode, IsUnopenedSafeChestNode, bot.GetPathfindingCostToNode, isLinkPathable: IsLinkPathable);
        }

        // A dumb bot evades the storm the moment it leaves the next circle, so a route out of it to a chest inside would just get cut short
        // and retried over and over. Read on pathfinding threads, where isSmart changing mid-search is a benign race
        bool IsLinkPathable(NavMeshNode from, NavMeshNode to)
        {
            if (!bot.IsNavMeshLinkWalkable(from, to)) return false;
            return bot.isSmart || to.mapSection == null || !bot.IsPointInStormOrRiskZone(to.mapSection, to.coords);
        }

        NavMeshNode? GetLastChestNode(List<NavMeshNode> nodes)
        {
            for (int i = nodes.Count - 1; i >= 0; i--)
            {
                if (nodes[i].type == NavMeshNodeType.Chest)
                {
                    return nodes[i];
                }
            }

            return null;
        }

        bool IsUnopenedSafeChestNode(NavMeshNode node)
        {
            return IsUnopenedChestNode(node) && IsChestTargetSafe(bot, node) && !IsChestReservedByOther(node);
        }

        bool IsChestReservedByOther(NavMeshNode node)
        {
            // Read once, since this runs in pathfinding on a worker thread and the main thread can clear it at any time
            Character? reservedBy = node.chestReservedBy;
            return reservedBy != null && reservedBy != character && reservedBy.IsAlive();
        }

        public static bool IsUnopenedChestNode(NavMeshNode node)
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

            return !tileClumpInstance.Value.tileClump.name.EndsWith("Open", StringComparison.Ordinal);
        }

        public static bool IsChestTargetSafe(Bot bot, NavMeshNode node)
        {
            return IsChestClumpSafe(bot, node);
        }

        static bool IsChestClumpSafe(Bot bot, NavMeshNode node)
        {
            if (node.mapSection == null)
            {
                return false;
            }

            // Bots don't pay to play gambling games
            if (node.mapSection.gamblingGameType != GamblingGameType.None)
            {
                return false;
            }

            if (node.chestCoords == null)
            {
                return false;
            }

            // Where the bot stands to open it, which can be in the storm when the chest is right at its edge
            if (bot.IsPointInStormOrRiskZone(node.mapSection, node.coords))
            {
                return false;
            }

            TileClumpInstance? tileClumpInstance = node.mapSection.baseLayer.GetTileClumpInstance(node.chestCoords.Value);
            if (tileClumpInstance == null)
            {
                return !bot.IsPointInStormOrRiskZone(node.mapSection, node.chestCoords.Value);
            }

            for (int i = tileClumpInstance.Value.i1; i <= tileClumpInstance.Value.i2; i++)
            {
                for (int j = tileClumpInstance.Value.j1; j <= tileClumpInstance.Value.j2; j++)
                {
                    if (bot.IsPointInStormOrRiskZone(node.mapSection, new GridCoords(i, j)))
                    {
                        return false;
                    }
                }
            }

            return true;
        }
    }

    public class ChestBN : BehaviorNode
    {
        MoveBN moveBN;
        OpenChestBN openChestBN;
        NavMeshNode chestNode;

        public ChestBN(Bot bot, MoveBN moveBN, NavMeshNode chestNode) : base(bot)
        {
            this.moveBN = moveBN;
            this.openChestBN = new OpenChestBN(bot, chestNode);
            this.chestNode = chestNode;
        }

        public override void OnEnter()
        {
            chestNode.chestReservedBy = character;
        }

        public override void OnExit()
        {
            if (chestNode.chestReservedBy == character)
            {
                chestNode.chestReservedBy = null;
            }
        }

        public override BehaviorInputs Update()
        {
            inputs.Clear();

            if (moveBN.status != BehaviorStatus.Done && !ChestBNEligibility.IsUnopenedChestNode(chestNode))
            {
                status = BehaviorStatus.Aborted;
                return inputs;
            }

            if (!ChestBNEligibility.IsChestTargetSafe(bot, chestNode))
            {
                status = BehaviorStatus.Aborted;
                return inputs;
            }

            if (moveBN.status == BehaviorStatus.Done)
            {
                if (openChestBN.status == BehaviorStatus.Done)
                {
                    status = BehaviorStatus.Done;
                }
                else if (openChestBN.status == BehaviorStatus.Aborted)
                {
                    status = BehaviorStatus.Aborted;
                }
                else
                {
                    inputs = openChestBN.Update();
                }
            }
            else if (moveBN.status == BehaviorStatus.Aborted)
            {
                status = BehaviorStatus.Aborted;
            }
            else
            {
                inputs = moveBN.Update();
            }

            return inputs;
        }

        public override GridCoordsPathData? GetCurrentPathData()
        {
            return moveBN.status == BehaviorStatus.Done ? openChestBN.GetCurrentPathData() : moveBN.GetCurrentPathData();
        }
    }
}
