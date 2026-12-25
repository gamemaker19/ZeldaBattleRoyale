using Pathfinding;
using Shared;

namespace Royale2D
{
    public enum RoamReason
    {
        // While the match is overpopulated (see BotPrioritizer), armed smart bots roam instead of going for chests or the storm
        // center. Any bot they run into on the way gets picked up by CombatBN, which ranks above this, thinning the field out
        Thin,
        // Smart bots with no chest they can get to roam within the next circle rather than standing around, so CollectItemBN and
        // CombatBN, which rank above this, can spot dropped loot and enemies on the way
        Loot
    }

    // Roams between random nav nodes within the next circle, for one of the RoamReasons
    public class RoamBNEligibility
    {
        readonly Bot bot;
        Character character => bot.character;
        World world => bot.world;

        readonly NoAllocList<NavMeshNode> roamNodePath = new();
        public int checkFrames = 15;
        readonly BotCooldown checkCooldown;
        Random? rng;

        public RoamBNEligibility(Bot bot)
        {
            this.bot = bot;
            checkCooldown = new BotCooldown(bot, checkFrames);
        }

        public async ValueTask<RoamBN?> GetEligibleBehaviorAsync()
        {
            if (GetRoamReason() is not RoamReason reason)
            {
                return null;
            }

            if (!checkCooldown.IsReady())
            {
                if (bot.behaviorNode is RoamBN current && current.reason == reason)
                {
                    return current;
                }

                return null;
            }

            // Only failed checks go on cooldown. After a roam finishes the bot should pick its next destination
            // right away, rather than falling through to ChestBN for the cooldown and then getting preempted again
            RoamBN? roamBN = await CreateRoamBNAsync(reason);
            if (roamBN == null)
            {
                checkCooldown.MarkChecked();
            }

            return roamBN;
        }

        RoamReason? GetRoamReason()
        {
            if (!bot.isSmart)
            {
                return null;
            }

            // Any attacking weapon counts, even a sword1. If weakly armed roamers turn out to just feed better armed
            // bots, limit roaming to only some of the smart bots, most dangerously armed first
            if (bot.inventoryManager.HasAttackingWeapon() && world.botPrioritizer.isOverpopulated)
            {
                return RoamReason.Thin;
            }

            // Moon pearl mode has no storm center to sit in, those bots go for the moon pearls instead
            if (world.IsMoonPearlMode() || bot.chestBNEligibility.lastCheckFoundChest)
            {
                return null;
            }

            return RoamReason.Loot;
        }

        public static bool IsStillEligible(Bot bot, RoamReason reason)
        {
            return reason switch
            {
                RoamReason.Thin => bot.world.botPrioritizer.isOverpopulated && bot.inventoryManager.HasAttackingWeapon(),
                // A thin roam takes over when it applies
                RoamReason.Loot => !(bot.world.botPrioritizer.isOverpopulated && bot.inventoryManager.HasAttackingWeapon()),
                _ => false
            };
        }

        async ValueTask<RoamBN?> CreateRoamBNAsync(RoamReason reason)
        {
            if (PickDestinationNode() is not NavMeshNode destinationNode)
            {
                return null;
            }

            using var roamNodePathContext = roamNodePath.Use();
            List<NavMeshNode> roamNodePathResults = roamNodePathContext.list;
            NavMeshNode? startNode = await bot.FindClosestNodeToCharacterAsync();
            if (startNode == null)
            {
                return null;
            }

            await new NodePathfinder(world.pathfinderNoAllocObjectPool.BorrowNodePathfinderNoAllocCache()).FindBestPathAsync(bot, "RoamBN", roamNodePathResults, startNode, destinationNode, bot.GetPathfindingCostToNode, isLinkPathable: bot.IsNavMeshLinkWalkable);
            if (roamNodePathResults.Count == 0)
            {
                return null;
            }

            // A safe destination can still be cut off by the storm, i.e. across a wall or river from the bot
            if (StormCenterPathing.CanCling(bot) && !StormCenterPathing.IsRouteSurvivable(bot, "RoamBN", roamNodePathResults, destinationNode.coords, destinationNode.mapSection))
            {
                return null;
            }

            bot.BotLog($"RoamBN ({reason}) roaming to {destinationNode.mapSectionName} {destinationNode.coords}");
            MoveBN moveBN = new MoveBN(bot, roamNodePathResults, destinationNode.coords, destinationNode.mapSection, debugReason: "roam");
            return new RoamBN(bot, moveBN, reason);
        }

        // Uniform over every safe node in one pass, since late circles leave too few of them for random picks to find
        NavMeshNode? PickDestinationNode()
        {
            List<NavMeshNode> nodes = world.navMesh.nodes;
            NavMeshNode? destinationNode = null;
            int safeCount = 0;
            for (int i = 0; i < nodes.Count; i++)
            {
                NavMeshNode node = nodes[i];
                if (node.type is not NavMeshNodeType.Entrance and not NavMeshNodeType.Whirlpool && node.mapSection != null && IsSafeDestination(bot, node.mapSection, node.coords))
                {
                    safeCount++;
                    if (GetRng().Next(safeCount) == 0)
                    {
                        destinationNode = node;
                    }
                }
            }

            return destinationNode;
        }

        // Stays within the next circle, not just out of the storm, since the risk zone is off during storm waits and late phases
        // and a destination the storm is about to cover would lead the bot into it
        public static bool IsSafeDestination(Bot bot, WorldSection section, GridCoords coords)
        {
            return !bot.IsPointInStormOrRiskZone(section, coords)
                && !bot.world.storm.IsPosOutsideNextSafeZone(coords.ToNavMeshNodeFdPoint(), section, MoveToStormCenterBN.GetNextSafeZoneMargin(bot.world.storm));
        }

        // Not character.rng (match.netcodeSafeRng), see EvadeStormBNEligibility.GetRng for why
        Random GetRng()
        {
            rng ??= new Random();
            return rng;
        }
    }

    public class RoamBN : BehaviorNode
    {
        readonly MoveBN moveBN;
        public readonly RoamReason reason;

        public RoamBN(Bot bot, MoveBN moveBN, RoamReason reason) : base(bot)
        {
            this.moveBN = moveBN;
            this.reason = reason;
        }

        public override BehaviorInputs Update()
        {
            inputs.Clear();

            if (!RoamBNEligibility.IsStillEligible(bot, reason) || !RoamBNEligibility.IsSafeDestination(bot, moveBN.destinationSection, moveBN.destinationGridCoords))
            {
                status = BehaviorStatus.Aborted;
                return inputs;
            }

            BehaviorInputs moveInputs = moveBN.Update();
            status = moveBN.status;
            // A claimed chest can free up or a new item can open the way to one, so ChestBN gets another look before the next leg
            if (reason == RoamReason.Loot && status == BehaviorStatus.Done)
            {
                bot.chestBNEligibility.lastCheckFoundChest = true;
            }
            return moveInputs;
        }

        public override GridCoordsPathData? GetCurrentPathData()
        {
            return moveBN.GetCurrentPathData();
        }
    }
}
