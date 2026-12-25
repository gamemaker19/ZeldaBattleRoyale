using Pathfinding;
using Shared;

namespace Royale2D
{
    // Fork of MoveToStormCenterBNEligibility/MoveToStormCenterBN for dumb bots: same "path toward
    // the storm center" search, but EvadeStormBN.Update() completes the moment the bot's own
    // position is no longer in the storm or outside the next circle, rather than only once it reaches the
    // destination node. This keeps dumb bots from all beelining to the exact same center point
    // whenever the storm catches up to them - they just step out of danger and stop.
    public class EvadeStormBNEligibility
    {
        // Caps how far past the next circle's edge a bot's randomized stopping distance can reach, as a
        // percent of the next storm circle's radius. Kept below 100 so bots spread across the safe zone
        // rather than all re-converging on the exact center point.
        const int MaxSafetyMarginPercent = 75;

        Bot bot;
        Character character => bot.character;
        World world => bot.world;

        readonly NoAllocList<NavMeshNode> stormCenterNodePath = new();
        public int checkFrames = 15;
        readonly BotCooldown checkCooldown;
        Random? rng;
        readonly Func<GridCoords, bool> isOutsideStormFunc;
        readonly Func<GridCoords, bool> isInNextSafeZoneFunc;
        // How deep into the next circle the current search aims, read by isInNextSafeZoneFunc on the pathfinding thread
        Fd searchSafetyMargin;
        readonly StormClingSearch clingSearch;

        public EvadeStormBNEligibility(Bot bot)
        {
            this.bot = bot;
            checkCooldown = new BotCooldown(bot, checkFrames);
            clingSearch = new StormClingSearch(bot);
            isOutsideStormFunc = coords => !world.storm.IsGridCoordsInStorm(coords, character.section);
            isInNextSafeZoneFunc = coords => !world.storm.IsPosOutsideNextSafeZone(coords.ToNavMeshNodeFdPoint(), character.section, Fd.Max(MoveToStormCenterBN.GetNextSafeZoneMargin(world.storm), searchSafetyMargin));
        }

        public async ValueTask<EvadeStormBN?> GetEligibleBehaviorAsync()
        {
            // Not eligible for smart bots or once the bot has already stepped out of danger; a
            // currently-running EvadeStormBN detects the latter itself in its own Update() and
            // completes there, so returning null here doesn't interrupt it early.
            if (bot.isSmart || !bot.IsInDumbBotDangerZone())
            {
                return null;
            }

            // Kept until it finishes, since replanning runs a tile search
            if (bot.behaviorNode is EvadeStormBN current)
            {
                return current;
            }

            if (!checkCooldown.IsReady())
            {
                return null;
            }

            Fd extraSafetyMargin = world.storm.nextStormCircle.radius * GetRandomSafetyMarginFraction();
            MoveBN? moveBN = world.storm.hasPathingTargetStormCenter ? await CreateStormCenterMoveBNAsync(extraSafetyMargin) : null;
            checkCooldown.MarkChecked();
            if (moveBN == null)
            {
                return null;
            }

            return new EvadeStormBN(bot, moveBN, extraSafetyMargin);
        }

        // Randomizes how deep into the safe zone this evasion run needs to reach before it's considered
        // done, instead of always stopping right on the next circle's boundary. Without this, every dumb bot
        // beelining away from the storm stops at the exact same circumference, bunching them up there; a
        // randomized stopping distance spreads bots between the edge and the center instead.
        Fd GetRandomSafetyMarginFraction()
        {
            return Fd.FromInternalVal(GetRng().Next(0, MaxSafetyMarginPercent + 1));
        }

        // Deliberately not seeded from world.match.settings.rngSeed/character.rng: bot AI decisions run
        // host-side only and are replicated to peers as ordinary inputs rather than re-simulated, so
        // there's nothing to keep in sync here. character.rng is match.netcodeSafeRng, the one shared
        // generator every synced random draw (bomb scatter, chest rarity, death angle) advances in
        // lockstep across clients; pulling from it in host-only code would advance it only on the host
        // and desync every draw after it.
        Random GetRng()
        {
            rng ??= new Random();
            return rng;
        }

        async ValueTask<MoveBN?> CreateStormCenterMoveBNAsync(Fd extraSafetyMargin)
        {
            // The nav mesh path starts at the closest node, which can be behind the bot in the storm, so first try a way in that stays out of it.
            // It aims as deep as this evasion has to reach, so bots don't all stop on the same ring just inside the edge
            searchSafetyMargin = extraSafetyMargin;
            if (!world.storm.isBattleBusPhase && await StormCenterPathing.FindNextSafeZoneTileWithoutStormAsync(bot, "EvadeStormBN", isInNextSafeZoneFunc, isOutsideStormFunc) is GridCoords safeCoords)
            {
                bot.BotLog($"EvadeStormBN found a way into the next safe zone without crossing the storm: destination={character.section.name} {safeCoords}");
                return new MoveBN(bot, safeCoords, character.section, debugReason: "evade storm");
            }

            bool canCling = StormCenterPathing.CanCling(bot);
            FdPoint stormCenter = world.storm.GetPathingTargetStormCenter();
            WorldSection targetSection = StormCenterPathing.GetTargetSection(world, stormCenter);
            GridCoords coords = StormCenterPathing.GetTargetCoordsInSection(stormCenter, targetSection);
            if (await StormCenterPathing.FindTargetNodeAsync(bot, "EvadeStormBN", targetSection, coords) is not NavMeshNode targetNode)
            {
                bot.BotLog($"EvadeStormBN could not find path to storm center: destination={targetSection.name} {coords}; reason=no non-entrance nav mesh node near storm center");
                return canCling ? await clingSearch.CreateMoveBNAsync("EvadeStormBN") : null;
            }

            using var stormCenterNodePathContext = stormCenterNodePath.Use();
            List<NavMeshNode> stormCenterNodePathResults = stormCenterNodePathContext.list;
            if (!await TryFindStormCenterNodePathAsync(targetNode, stormCenterNodePathResults))
            {
                bot.BotLog($"EvadeStormBN could not find path to storm center: destination={targetSection.name} {coords}; reason=no path to storm center nav mesh node");
                return canCling ? await clingSearch.CreateMoveBNAsync("EvadeStormBN") : null;
            }

            if (canCling && !StormCenterPathing.IsRouteSurvivable(bot, "EvadeStormBN", stormCenterNodePathResults, coords, targetSection))
            {
                return await clingSearch.CreateMoveBNAsync("EvadeStormBN");
            }

            bot.BotLog($"EvadeStormBN found path to storm center: destination={targetSection.name} {coords}");
            return new MoveBN(bot, stormCenterNodePathResults, destinationGridCoords: coords, destinationSection: targetSection, debugReason: "evade storm");
        }

        async ValueTask<bool> TryFindStormCenterNodePathAsync(NavMeshNode targetNode, List<NavMeshNode> nodePath)
        {
            nodePath.Clear();
            NavMeshNode? startNode = await bot.FindClosestNodeToCharacterAsync();
            if (startNode == null)
            {
                return false;
            }

            await new NodePathfinder(bot.world.pathfinderNoAllocObjectPool.BorrowNodePathfinderNoAllocCache()).FindBestPathAsync(bot, "EvadeStormBN", nodePath, startNode, targetNode, bot.GetPathfindingCostToNode, isLinkPathable: bot.IsNavMeshLinkWalkable);
            return nodePath.Count > 0;
        }
    }

    public class EvadeStormBN : BehaviorNode
    {
        readonly MoveBN moveBN;
        readonly Fd extraSafetyMargin;

        public EvadeStormBN(Bot bot, MoveBN moveBN, Fd extraSafetyMargin = default) : base(bot)
        {
            this.moveBN = moveBN;
            this.extraSafetyMargin = extraSafetyMargin;
        }

        public override BehaviorInputs Update()
        {
            inputs.Clear();

            if (bot.isSmart || !bot.IsInDumbBotDangerZone(extraSafetyMargin))
            {
                status = BehaviorStatus.Done;
                return inputs;
            }

            BehaviorInputs moveInputs = moveBN.Update();
            status = moveBN.status;
            return moveInputs;
        }

        public override GridCoordsPathData? GetCurrentPathData()
        {
            return moveBN.GetCurrentPathData();
        }
    }
}
