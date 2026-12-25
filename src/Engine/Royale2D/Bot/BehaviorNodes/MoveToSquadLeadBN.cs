using Pathfinding;
using Shared;

namespace Royale2D
{
    public class MoveToSquadLeadBNEligibility
    {
        public const int FollowDistance = 160;
        public const int StopDistance = FollowDistance / 2;

        readonly Bot bot;
        readonly NoAllocList<NavMeshNode> nodePathToSquadLead = new();
        public int checkFrames = 15;
        readonly BotCooldown checkCooldown;

        Character character => bot.character;
        World world => bot.world;

        public MoveToSquadLeadBNEligibility(Bot bot)
        {
            this.bot = bot;
            checkCooldown = new BotCooldown(bot, checkFrames);
        }

        public async ValueTask<MoveToSquadLeadBN?> GetEligibleBehaviorAsync()
        {
            if (bot.behaviorNode is MoveToSquadLeadBN current && current.ShouldKeepFollowingSquadLead())
            {
                return current;
            }

            // Only the expensive "find a new squad lead to follow" path is throttled - staying with an already
            // valid squad lead (checked above) is cheap and should react immediately, not on a 15-frame delay.
            if (!checkCooldown.IsReady())
            {
                return null;
            }

            Character? squadLead = world.GetSquadLead(character);
            MoveBN? moveBN = ShouldFollowSquadLead(squadLead, FollowDistance) ? await CreateMoveBNToSquadLeadAsync(squadLead) : null;
            checkCooldown.MarkChecked();
            if (moveBN == null)
            {
                return null;
            }

            return new MoveToSquadLeadBN(bot, squadLead!, moveBN);
        }

        bool ShouldFollowSquadLead(Character? squadLead, int distanceThreshold)
        {
            return world.match.settings.isTeams
                && character.IsBotOrTakeover()
                && !character.isSquadLead
                && character.battleBusData.dropped
                && IsValidSquadLead(squadLead)
                && GetDistanceToSquadLead(squadLead!) > distanceThreshold;
        }

        bool IsValidSquadLead(Character? squadLead)
        {
            return squadLead != null
                && squadLead != character
                && squadLead.alliance == character.alliance
                && squadLead.battleBusData.dropped
                && !squadLead.player.disconnected
                && !squadLead.isDestroyed
                && squadLead.IsAlive()
                // A lead lingering in the storm would drag followers back into it after they escape
                && !world.storm.IsPosInStorm(squadLead.GetCenterPos(), squadLead.section);
        }

        Fd GetDistanceToSquadLead(Character squadLead)
        {
            return character.section.GetMainSectionPos(character.GetCenterPos()).DistanceTo(squadLead.section.GetMainSectionPos(squadLead.GetCenterPos()));
        }

        async ValueTask<MoveBN?> CreateMoveBNToSquadLeadAsync(Character? squadLead)
        {
            using var nodePathToSquadLeadContext = nodePathToSquadLead.Use();
            List<NavMeshNode> nodePathToSquadLeadResults = nodePathToSquadLeadContext.list;
            if (!IsValidSquadLead(squadLead))
            {
                return null;
            }

            GridCoords squadLeadCoords = bot.GetPathfindingGridCoords(squadLead!);
            if (squadLead!.section == character.section)
            {
                return new MoveBN(bot, squadLeadCoords, squadLead.section, debugReason: "squad lead");
            }

            if (!await TryFindNodePathToSquadLeadAsync(squadLead, nodePathToSquadLeadResults))
            {
                bot.BotLog($"MoveToSquadLeadBN could not find path to squad lead {squadLead.playerId}.");
                return null;
            }

            return new MoveBN(
                bot,
                nodePathToSquadLeadResults,
                destinationGridCoords: squadLeadCoords,
                destinationSection: squadLead.section,
                debugReason: "squad lead");
        }

        async ValueTask<bool> TryFindNodePathToSquadLeadAsync(Character squadLead, List<NavMeshNode> path)
        {
            path.Clear();
            NavMeshNode? startNode = await bot.FindClosestNodeToCharacterAsync();
            NavMeshNode? endNode = await squadLead.baseLayer.FindClosestNodeAsync(
                bot,
                bot.pathfinder,
                "FindClosestNodeToSquadLead",
                bot.GetPathfindingGridCoords(squadLead),
                Bot.FindClosestNodeToSquadLeadMaxVisitedTiles);

            if (startNode == null || endNode == null)
            {
                return false;
            }

            await new NodePathfinder(bot.world.pathfinderNoAllocObjectPool.BorrowNodePathfinderNoAllocCache()).FindBestPathAsync(bot, "MoveToSquadLeadBN", path, startNode, endNode, bot.GetPathfindingCostToNode, isLinkPathable: bot.IsNavMeshLinkWalkable);
            return path.Count > 0;
        }
    }

    public class MoveToSquadLeadBN : BehaviorNode
    {
        readonly Character squadLead;
        readonly MoveBN moveBN;

        public MoveToSquadLeadBN(Bot bot, Character squadLead, MoveBN moveBN) : base(bot)
        {
            this.squadLead = squadLead;
            this.moveBN = moveBN;
        }

        public override BehaviorInputs Update()
        {
            inputs.Clear();

            if (!ShouldKeepFollowingSquadLead())
            {
                status = BehaviorStatus.Done;
                return inputs;
            }

            BehaviorInputs moveInputs = moveBN.Update();
            if (moveBN.status == BehaviorStatus.Aborted)
            {
                status = BehaviorStatus.Aborted;
            }
            else if (moveBN.status == BehaviorStatus.Done)
            {
                status = ShouldKeepFollowingSquadLead() ? BehaviorStatus.Aborted : BehaviorStatus.Done;
            }

            return moveInputs;
        }

        public bool ShouldKeepFollowingSquadLead()
        {
            return world.match.settings.isTeams
                && character.IsBotOrTakeover()
                && !character.isSquadLead
                && character.battleBusData.dropped
                && IsValidSquadLead()
                && character.section.GetMainSectionPos(character.GetCenterPos()).DistanceTo(squadLead.section.GetMainSectionPos(squadLead.GetCenterPos())) > MoveToSquadLeadBNEligibility.StopDistance;
        }

        bool IsValidSquadLead()
        {
            return squadLead != character
                && squadLead.alliance == character.alliance
                && squadLead.battleBusData.dropped
                && !squadLead.player.disconnected
                && !squadLead.isDestroyed
                && squadLead.IsAlive()
                && !world.storm.IsPosInStorm(squadLead.GetCenterPos(), squadLead.section);
        }

        public override GridCoordsPathData? GetCurrentPathData()
        {
            return moveBN.GetCurrentPathData();
        }
    }
}
