using Pathfinding;
using Shared;

namespace Royale2D
{
    // Low on health smart bots head for the nearest fairy fountain that still has its fairies and is safe from the storm through its
    // next shrink, as long as it isn't too far away. CollectItemBN, which ranks above this, picks up small fairies once they're in
    // view. A big fairy heals on touch, so the bot walks into it
    public class SeekFairyBNEligibility
    {
        // About 17 seconds' walk, under half of a 4096px wide map. Further than that and the bot is likely to run into trouble on the way
        const int MaxPathPixels = 1536;

        readonly Bot bot;
        Character character => bot.character;
        World world => bot.world;

        readonly NoAllocList<NavMeshNode> nodePath = new();
        public int checkFrames = 15;
        readonly BotCooldown checkCooldown;
        // Taken on the main thread before pathfinding, so the pathfinding predicate never reads live actors
        readonly HashSet<NavMeshNode> usableFountainNodes = [];
        readonly Func<NavMeshNode, bool> isUsableFountainNodeFunc;
        // Fountains the bot got to but couldn't reach a fairy at
        readonly HashSet<NavMeshNode> failedFountainNodes = [];

        public SeekFairyBNEligibility(Bot bot)
        {
            this.bot = bot;
            checkCooldown = new BotCooldown(bot, checkFrames);
            isUsableFountainNodeFunc = usableFountainNodes.Contains;
        }

        public async ValueTask<SeekFairyBN?> GetEligibleBehaviorAsync()
        {
            if (!bot.isSmart || !BotItemInfos.IsLowOnHealth(character))
            {
                return null;
            }

            if (!checkCooldown.IsReady())
            {
                return bot.behaviorNode as SeekFairyBN;
            }

            // The path can't be shorter than a straight line, so fountains further than that never get pathed to
            usableFountainNodes.Clear();
            FdPoint pos = character.section.GetMainSectionPos(character.pos);
            foreach (NavMeshNode node in world.navMesh.fairyNodes)
            {
                if (!failedFountainNodes.Contains(node) && IsFountainUsable(bot, node)
                    && pos.DistanceTo(node.mapSection!.GetMainSectionPos(node.coords.ToNavMeshNodeFdPoint())).intVal <= MaxPathPixels)
                {
                    usableFountainNodes.Add(node);
                }
            }

            SeekFairyBN? seekFairyBN = usableFountainNodes.Count > 0 ? await CreateSeekFairyBNAsync() : null;
            checkCooldown.MarkChecked();
            return seekFairyBN;
        }

        async ValueTask<SeekFairyBN?> CreateSeekFairyBNAsync()
        {
            using var nodePathContext = nodePath.Use();
            List<NavMeshNode> nodePathResults = nodePathContext.list;
            NavMeshNode? startNode = await bot.FindClosestNodeToCharacterAsync();
            if (startNode == null)
            {
                return null;
            }

            await new NodePathfinder(world.pathfinderNoAllocObjectPool.BorrowNodePathfinderNoAllocCache()).FindPathToNearestNodeAsync(bot, "SeekFairyBN", nodePathResults, startNode, isUsableFountainNodeFunc, bot.GetPathfindingCostToNode, isLinkPathable: bot.IsNavMeshLinkWalkable);
            if (nodePathResults.Count == 0 || NavMesh.GetPathPixels(nodePathResults) > MaxPathPixels)
            {
                return null;
            }

            NavMeshNode fountainNode = nodePathResults[^1];
            bot.BotLog($"SeekFairyBN heading for the {fountainNode.type} fountain at {fountainNode.mapSectionName} {fountainNode.coords}");
            return new SeekFairyBN(bot, new MoveBN(bot, nodePathResults, debugReason: "fairy fountain"), fountainNode);
        }

        public void MarkFailed(NavMeshNode fountainNode)
        {
            failedFountainNodes.Add(fountainNode);
        }

        public static bool IsFountainUsable(Bot bot, NavMeshNode fountainNode)
        {
            return GetUsableFairy(bot, fountainNode) != null;
        }

        // The closest of the fountain's fairies that can still heal and won't be in the storm after its next shrink
        public static Actor? GetUsableFairy(Bot bot, NavMeshNode fountainNode)
        {
            Actor? closest = null;
            Fd closestDistance = default;
            foreach (Actor fairy in fountainNode.fairyActors)
            {
                if (fairy.isDestroyed || (fairy is BigFairy bigFairy && bigFairy.fade) || IsInStormDanger(bot.world.storm, fairy)) continue;

                Fd distance = fairy.section == bot.character.section ? fairy.pos.DistanceTo(bot.character.pos) : default;
                if (closest == null || distance < closestDistance)
                {
                    closest = fairy;
                    closestDistance = distance;
                }
            }
            return closest;
        }

        // There's no next circle during the battle bus phase
        static bool IsInStormDanger(Storm storm, Actor fairy)
        {
            return storm.IsPosInStorm(fairy.pos, fairy.section)
                || (!storm.isBattleBusPhase && storm.IsPosOutsideNextSafeZone(fairy.pos, fairy.section));
        }
    }

    public class SeekFairyBN : BehaviorNode
    {
        const int MaxApproachFrames = 180;
        const int MoveToFairyThreshold = 2;

        readonly MoveBN moveBN;
        readonly NavMeshNode fountainNode;
        int approachFrames;

        public SeekFairyBN(Bot bot, MoveBN moveBN, NavMeshNode fountainNode) : base(bot)
        {
            this.moveBN = moveBN;
            this.fountainNode = fountainNode;
        }

        public override BehaviorInputs Update()
        {
            inputs.Clear();

            if (!BotItemInfos.IsLowOnHealth(character))
            {
                status = BehaviorStatus.Done;
                return inputs;
            }

            if (SeekFairyBNEligibility.GetUsableFairy(bot, fountainNode) is not Actor fairy)
            {
                status = BehaviorStatus.Aborted;
                return inputs;
            }

            if (moveBN.status != BehaviorStatus.Done)
            {
                BehaviorInputs moveInputs = moveBN.Update();
                // Otherwise the next check would pick the same fountain and fail the same way, over and over
                if (moveBN.status == BehaviorStatus.Aborted)
                {
                    bot.seekFairyBNEligibility.MarkFailed(fountainNode);
                    status = BehaviorStatus.Aborted;
                }
                return moveInputs;
            }

            AddApproachInputs(fairy);
            return inputs;
        }

        // Fountain nodes sit on the closest walkable tile to the fountain, so the fairy is right there
        void AddApproachInputs(Actor fairy)
        {
            approachFrames++;
            if (approachFrames > MaxApproachFrames || fairy.section != character.section)
            {
                bot.seekFairyBNEligibility.MarkFailed(fountainNode);
                status = BehaviorStatus.Aborted;
                return;
            }

            FdPoint delta = bot.GetCurrentOrPredictedCenterPos().DirTo(fairy.pos);
            if (delta.x < -MoveToFairyThreshold) inputs.held.Add(Control.Left);
            else if (delta.x > MoveToFairyThreshold) inputs.held.Add(Control.Right);
            if (delta.y < -MoveToFairyThreshold) inputs.held.Add(Control.Up);
            else if (delta.y > MoveToFairyThreshold) inputs.held.Add(Control.Down);
        }

        public override GridCoordsPathData? GetCurrentPathData()
        {
            return moveBN.GetCurrentPathData();
        }
    }
}
