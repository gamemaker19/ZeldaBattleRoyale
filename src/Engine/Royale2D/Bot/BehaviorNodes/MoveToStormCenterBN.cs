using Pathfinding;
using Shared;

namespace Royale2D
{
    public class MoveToStormCenterBNEligibility
    {
        Bot bot;
        Character character => bot.character;
        World world => bot.world;

        readonly NoAllocList<NavMeshNode> stormCenterNodePath = new();
        public int checkFrames = 15;
        readonly BotCooldown checkCooldown;
        readonly Func<GridCoords, bool> isOutsideStormFunc;
        readonly Func<GridCoords, bool> isInNextSafeZoneFunc;
        readonly Func<NavMeshNode, bool> isSafeNodeFunc;
        readonly StormClingSearch clingSearch;

        public MoveToStormCenterBNEligibility(Bot bot)
        {
            this.bot = bot;
            checkCooldown = new BotCooldown(bot, checkFrames);
            isOutsideStormFunc = coords => !world.storm.IsGridCoordsInStorm(coords, character.section);
            isInNextSafeZoneFunc = coords => !world.storm.IsPosOutsideNextSafeZone(coords.ToNavMeshNodeFdPoint(), character.section, MoveToStormCenterBN.GetNextSafeZoneMargin(world.storm));
            isSafeNodeFunc = IsSafeNode;
            clingSearch = new StormClingSearch(bot);
        }

        public async ValueTask<MoveToStormCenterBN?> GetEligibleBehaviorAsync()
        {
            // No safe zone, see MoveToMoonPearlBN
            if (world.IsMoonPearlMode() || MoveToStormCenterBN.IsInNextSafeZone(bot))
            {
                return null;
            }

            if (bot.behaviorNode is MoveToStormCenterBN { isOnFluteTrip: true } fluteTripBN)
            {
                return fluteTripBN;
            }

            if (!checkCooldown.IsReady())
            {
                if (bot.behaviorNode is MoveToStormCenterBN current)
                {
                    return current;
                }

                return null;
            }

            MoveBN? moveBN = world.storm.hasPathingTargetStormCenter ? await CreateStormCenterMoveBNAsync() : null;
            checkCooldown.MarkChecked();
            if (moveBN == null)
            {
                return null;
            }

            return new MoveToStormCenterBN(bot, moveBN);
        }

        async ValueTask<MoveBN?> CreateStormCenterMoveBNAsync()
        {
            bool canCling = StormCenterPathing.CanCling(bot);
            // There's no next circle during the battle bus phase, only Debug.mockStormCenterPos, so straight to the center then
            if (!world.storm.isBattleBusPhase)
            {
                if (await StormCenterPathing.FindNextSafeZoneTileWithoutStormAsync(bot, "MoveToStormCenterBN", isInNextSafeZoneFunc, isOutsideStormFunc) is GridCoords safeCoords)
                {
                    bot.BotLog($"MoveToStormCenterBN found a way into the next safe zone without crossing the storm: destination={character.section.name} {safeCoords}");
                    return new MoveBN(bot, safeCoords, character.section, debugReason: "next safe zone");
                }

                // Otherwise the safe zone is too big to search, or can't be reached without crossing the storm, so go by nav mesh
                if (await CreateSafeNodeMoveBNAsync(canCling) is MoveBN safeNodeMoveBN)
                {
                    return safeNodeMoveBN;
                }
            }

            // No node well inside the next circle, i.e. a tiny late one
            FdPoint stormCenter = GetStormCenterMainSectionPos();
            WorldSection targetSection = StormCenterPathing.GetTargetSection(world, stormCenter);
            GridCoords coords = StormCenterPathing.GetTargetCoordsInSection(stormCenter, targetSection);
            if (await StormCenterPathing.FindTargetNodeAsync(bot, "MoveToStormCenterBN", targetSection, coords) is not NavMeshNode targetNode)
            {
                LogStormCenterPathNotFound(targetSection, coords, "no non-entrance nav mesh node near storm center");
                return canCling ? await clingSearch.CreateMoveBNAsync("MoveToStormCenterBN") : null;
            }

            if (await CreateStormCenterNodeMoveBNAsync(targetSection, coords, targetNode, canCling) is not MoveBN moveBN)
            {
                LogStormCenterPathNotFound(targetSection, coords, "no survivable path to storm center nav mesh node, or none at all");
                return canCling ? await clingSearch.CreateMoveBNAsync("MoveToStormCenterBN") : null;
            }

            LogStormCenterPathFound(targetSection, coords);
            return moveBN;
        }

        // The cheapest node to reach that's well inside the next circle, rather than crossing it to the exact center
        async ValueTask<MoveBN?> CreateSafeNodeMoveBNAsync(bool requireSurvivable)
        {
            using var nodePathContext = stormCenterNodePath.Use();
            List<NavMeshNode> nodePath = nodePathContext.list;
            NavMeshNode? startNode = await bot.FindClosestNodeToCharacterAsync();
            if (startNode == null)
            {
                return null;
            }

            await new NodePathfinder(world.pathfinderNoAllocObjectPool.BorrowNodePathfinderNoAllocCache()).FindPathToNearestNodeAsync(bot, "MoveToStormCenterBN", nodePath, startNode, isSafeNodeFunc, bot.GetPathfindingCostToNode, isLinkPathable: bot.IsNavMeshLinkWalkable);
            if (nodePath.Count == 0)
            {
                return null;
            }

            if (requireSurvivable && !StormCenterPathing.IsRouteSurvivable(bot, "MoveToStormCenterBN", nodePath))
            {
                return null;
            }

            NavMeshNode safeNode = nodePath[^1];
            bot.BotLog($"MoveToStormCenterBN found a safe node: destination={safeNode.mapSectionName} {safeNode.coords}");
            return new MoveBN(bot, nodePath, debugReason: "safe node");
        }

        // Half the radius in, so the bot has room to spare when the circle after that shrinks, without walking all the way to the center
        bool IsSafeNode(NavMeshNode node)
        {
            if (node.mapSection == null || node.type is NavMeshNodeType.Entrance or NavMeshNodeType.Whirlpool)
            {
                return false;
            }

            Storm storm = world.storm;
            Fd margin = storm.nextStormCircle.radius / 2;
            return !storm.IsPosOutsideNextSafeZone(node.coords.ToNavMeshNodeFdPoint(), node.mapSection, margin);
        }

        async ValueTask<MoveBN?> CreateStormCenterNodeMoveBNAsync(WorldSection targetSection, GridCoords coords, NavMeshNode targetNode, bool requireSurvivable)
        {
            using var stormCenterNodePathContext = stormCenterNodePath.Use();
            List<NavMeshNode> stormCenterNodePathResults = stormCenterNodePathContext.list;

            if (!await TryFindStormCenterNodePathAsync(targetNode, stormCenterNodePathResults))
            {
                return null;
            }

            if (requireSurvivable && !StormCenterPathing.IsRouteSurvivable(bot, "MoveToStormCenterBN", stormCenterNodePathResults, coords, targetSection))
            {
                return null;
            }

            MoveBN moveBN = new MoveBN(bot, stormCenterNodePathResults, destinationGridCoords: coords, destinationSection: targetSection, debugReason: "storm center");
            return moveBN;
        }

        void LogStormCenterPathFound(WorldSection targetSection, GridCoords coords)
        {
            bot.BotLog($"MoveToStormCenterBN found path to storm center: destination={targetSection.name} {coords}");
        }

        void LogStormCenterPathNotFound(WorldSection targetSection, GridCoords coords, string reason)
        {
            bot.BotLog($"MoveToStormCenterBN could not find path to storm center: destination={targetSection.name} {coords}; reason={reason}");
        }

        async ValueTask<bool> TryFindStormCenterNodePathAsync(NavMeshNode targetNode, List<NavMeshNode> nodePath)
        {
            nodePath.Clear();
            NavMeshNode? startNode = await bot.FindClosestNodeToCharacterAsync();
            if (startNode == null)
            {
                return false;
            }

            return await TryFindNodePathAsync(startNode, targetNode, nodePath);
        }

        async ValueTask<bool> TryFindNodePathAsync(NavMeshNode startNode, NavMeshNode endNode, List<NavMeshNode> nodePath)
        {
            await new NodePathfinder(bot.world.pathfinderNoAllocObjectPool.BorrowNodePathfinderNoAllocCache()).FindBestPathAsync(bot, "MoveToStormCenterBN", nodePath, startNode, endNode, bot.GetPathfindingCostToNode, isLinkPathable: bot.IsNavMeshLinkWalkable);
            return nodePath.Count > 0;
        }

        FdPoint GetStormCenterMainSectionPos()
        {
            return world.storm.GetPathingTargetStormCenter();
        }

    }

    public class MoveToStormCenterBN : BehaviorNode
    {
        // How far inside the next circle's edge counts as safe, so a bot doesn't stop right on it
        const int NextSafeZoneMargin = 16;

        // Capped at half the radius, since a margin past a tiny late circle's radius leaves nowhere that counts as safe
        public static Fd GetNextSafeZoneMargin(Storm storm)
        {
            return Fd.Min(NextSafeZoneMargin, storm.nextStormCircle.radius / 2);
        }

        // Roughly how far the bot walks in the time the song and the bird's trip take
        const int MinFluteDistance = 1600;
        // Long enough for the bird to fly in and reach the bot after the song
        const int BirdWaitFrames = 90;

        readonly MoveBN moveBN;
        bool playedFlute;
        bool rodeBird;
        int birdWaitEndFrame;

        public bool isOnFluteTrip => playedFlute && (character.charState is FluteState or FluteBirdState || bot.updateFrame < birdWaitEndFrame);

        public MoveToStormCenterBN(Bot bot, MoveBN moveBN) : base(bot)
        {
            this.moveBN = moveBN;
        }

        // Already safe through the next shrink, so there's no need to go to the exact center, which can lead through the storm
        public static bool IsInNextSafeZone(Bot bot)
        {
            // There's no next circle yet during the battle bus phase, only Debug.mockStormCenterPos or a later start circle to get back into
            Storm storm = bot.world.storm;
            if (storm.isBattleBusPhase)
            {
                return Debug.main?.mockStormCenterPos == null && !storm.IsPosInStorm(bot.character.GetCenterPos(), bot.character.section);
            }
            return !storm.IsPosOutsideNextSafeZone(bot.character.GetCenterPos(), bot.character.section, GetNextSafeZoneMargin(storm));
        }

        public override BehaviorInputs Update()
        {
            inputs.Clear();

            // Stands still through the song and until the bird picks it up. The path was planned from the pickup spot, so it replans after landing
            if (playedFlute)
            {
                if (character.charState is FluteState)
                {
                    birdWaitEndFrame = bot.updateFrame + BirdWaitFrames;
                    return inputs;
                }
                if (character.charState is FluteBirdState)
                {
                    rodeBird = true;
                    return inputs;
                }
                if (rodeBird)
                {
                    status = BehaviorStatus.Aborted;
                    return inputs;
                }
                if (bot.updateFrame < birdWaitEndFrame) return inputs;
                playedFlute = false;
            }

            if (IsInNextSafeZone(bot) || world.storm.IsGridCoordsInStorm(moveBN.destinationGridCoords, moveBN.destinationSection))
            {
                status = BehaviorStatus.Aborted;
                return inputs;
            }

            if (TryUseMagicMirror() || TryUseFlute())
            {
                return inputs;
            }

            BehaviorInputs moveInputs = moveBN.Update();
            status = moveBN.status;
            return moveInputs;
        }

        // Warping straight to the center beats walking there. The mirror only goes there once the bot's drop spot is in the storm,
        // otherwise it would take the bot back to its drop spot, which may be nowhere near
        bool TryUseMagicMirror()
        {
            if (character.charState is not IdleState || !character.CanUseItem(ItemType.magicMirror) || !MagicMirrorState.WarpsToStormCenter(character)) return false;
            int slot = character.inventory.GetFirstSelectableItemSlot(ItemType.magicMirror);
            if (slot < 0) return false;

            bot.BotLog($"Using the magic mirror to warp to the storm center");
            inputs.pressed.Add(Control.GetSelectItemControl(slot));
            inputs.pressed.Add(Control.Item);
            return true;
        }

        // Bots are flown near the storm center once the bird picks them up (see FluteScreen)
        bool TryUseFlute()
        {
            if (playedFlute || character.charState is not IdleState || character.bunnyComponent.isBunny || !character.section.allowsFlute
                || world.fluteScreen is not FluteScreen fluteScreen) return false;
            int slot = character.inventory.GetFirstSelectableItemSlot(ItemType.flute);
            if (slot < 0) return false;
            if (character.GetOverworldPos().DistanceTo(world.storm.GetPathingTargetStormCenter()) < MinFluteDistance) return false;
            // A moon pearl can run out during the song
            if (world.storm.IsPosInStorm(character.GetCenterPos(), character.section) || !fluteScreen.TryGetStormCenterLandingTile(out _, out _)) return false;

            bot.BotLog($"Playing the flute to fly to the storm center");
            playedFlute = true;
            rodeBird = false;
            // The song only starts next frame
            birdWaitEndFrame = bot.updateFrame + BirdWaitFrames;
            inputs.pressed.Add(Control.GetSelectItemControl(slot));
            inputs.pressed.Add(Control.Item);
            return true;
        }

        public override GridCoordsPathData? GetCurrentPathData()
        {
            return moveBN.GetCurrentPathData();
        }
    }
}
