using Shared;

namespace Royale2D
{
    public static class StormCenterPathing
    {
        static readonly Func<NavMeshNode, bool> isStormCenterNodeFunc = IsStormCenterNode;
        // Kept back from a moon pearl's protection, since route lengths are estimates
        const int MoonPearlMarginSeconds = 2;

        // Past the battle bus phase, a bot never takes a route it can't survive and clings instead (see StormClingSearch), even from inside the storm
        public static bool CanCling(Bot bot)
        {
            return !bot.world.storm.isBattleBusPhase;
        }

        // Roughly how long the character lasts standing in the storm, counting its moon pearl
        public static int GetFramesUntilStormDeath(Character character)
        {
            Damager storm = Damagers.damagers[DamagerType.storm];
            int hits = Math.Max(1, character.health.value / Math.Max(1, storm.damage));
            return character.inventory.GetMoonPearlSeconds() * 60 + hits * storm.damageCooldown;
        }

        // Whether the bot would get through the route's storm stretches with its moon pearl's protection and at least half its hp left
        public static bool IsRouteSurvivable(Bot bot, string debugIdentifier, List<NavMeshNode> nodePath, GridCoords? destination = null, WorldSection? destinationSection = null)
        {
            int stormFrames = GetStormFramesOnRoute(bot, nodePath, destination, destinationSection);
            int survivableFrames = GetSurvivableStormFrames(bot.character);
            if (stormFrames <= survivableFrames) return true;

            bot.BotLog($"{debugIdentifier} route spends about {stormFrames} frames in the storm, more than the {survivableFrames} it can survive");
            return false;
        }

        static int GetSurvivableStormFrames(Character character)
        {
            int pearlFrames = Math.Max(0, character.inventory.GetMoonPearlSeconds() - MoonPearlMarginSeconds) * 60;
            Damager storm = Damagers.damagers[DamagerType.storm];
            // The first hit lands on entering, then one every damageCooldown frames
            int hits = character.health.value / 2 / Math.Max(1, storm.damage);
            return pearlFrames + Math.Max(0, hits * storm.damageCooldown - 1);
        }

        // At walking speed, counting each leg with either end in the storm. Legs between sections share no coordinates, so they don't count
        static int GetStormFramesOnRoute(Bot bot, List<NavMeshNode> nodePath, GridCoords? destination, WorldSection? destinationSection)
        {
            Character character = bot.character;
            Storm storm = bot.world.storm;
            WorldSection prevSection = character.section;
            FdPoint prevPos = character.GetCenterPos();
            bool prevInStorm = storm.IsPosInStorm(prevPos, prevSection);
            Fd stormDistance = Fd.New(0);

            void AddLeg(WorldSection? section, GridCoords coords)
            {
                if (section == null) return;
                FdPoint pos = coords.ToNavMeshNodeFdPoint();
                bool inStorm = storm.IsGridCoordsInStorm(coords, section);
                if (section == prevSection && (inStorm || prevInStorm)) stormDistance += prevPos.DistanceTo(pos);
                prevSection = section;
                prevPos = pos;
                prevInStorm = inStorm;
            }

            foreach (NavMeshNode node in nodePath)
            {
                AddLeg(node.mapSection, node.coords);
            }
            if (destination != null) AddLeg(destinationSection, destination.Value);

            return (stormDistance / character.speed).intVal;
        }

        // The nearest node to the storm center, so bots can path there and walk the rest of the way. The center itself needn't have one
        public static ValueTask<NavMeshNode?> FindTargetNodeAsync(Bot bot, string debugIdentifier, WorldSection targetSection, GridCoords targetCoords)
        {
            return targetSection.baseLayer.FindClosestNodeAsync(bot, bot.pathfinder, debugIdentifier, targetCoords, Bot.FindClosestNodeToStormCenterMaxVisitedTiles, isStormCenterNodeFunc);
        }

        // The nearest tile in the next safe zone the bot can reach without ever leaving the current circle. Null if it's in the storm itself
        public static async ValueTask<GridCoords?> FindNextSafeZoneTileWithoutStormAsync(Bot bot, string debugIdentifier, Func<GridCoords, bool> isInNextSafeZone, Func<GridCoords, bool> isOutsideStorm)
        {
            Character character = bot.character;
            World world = bot.world;
            if (world.storm.IsPosInStorm(character.GetCenterPos(), character.section))
            {
                return null;
            }

            return await bot.pathfinder.With(world.pathfinderNoAllocObjectPool.BorrowPathfinderNoAllocCache()).FindNearestTileAsync(
                bot,
                debugIdentifier,
                bot.sectionName,
                character.baseLayer.tileGrid,
                bot.GetPathfindingGridCoords(character),
                isInNextSafeZone,
                Bot.FindNextSafeZoneTileMaxVisitedTiles,
                isOutsideStorm);
        }

        public static WorldSection GetTargetSection(World world, FdPoint stormCenterMainSectionPos)
        {
            GridCoords mainSectionCoords = new(stormCenterMainSectionPos.y.intVal / 8, stormCenterMainSectionPos.x.intVal / 8);
            List<WorldSection> sections = world.sections;
            for (int sectionIndex = 0; sectionIndex < sections.Count; sectionIndex++)
            {
                WorldSection section = sections[sectionIndex];
                if (section.mainSectionChildPos == null)
                {
                    continue;
                }

                GridCoords childTopLeftCoords = section.mainSectionChildPos.Value;
                int sectionI = mainSectionCoords.i - childTopLeftCoords.i;
                int sectionJ = mainSectionCoords.j - childTopLeftCoords.j;
                if (sectionI < 0 || sectionI >= section.gridHeight || sectionJ < 0 || sectionJ >= section.gridWidth)
                {
                    continue;
                }

                if (section.baseTileGrid[sectionI, sectionJ].id != Tile.TransparentTileId)
                {
                    return section;
                }
            }

            return world.mainSection;
        }

        public static GridCoords GetTargetCoordsInSection(FdPoint stormCenterMainSectionPos, WorldSection section)
        {
            FdPoint sectionPos = GetMainSectionPosInSection(stormCenterMainSectionPos, section);
            return new GridCoords(sectionPos.y.intVal / 8, sectionPos.x.intVal / 8);
        }

        static bool IsStormCenterNode(NavMeshNode node)
        {
            return node.type is not NavMeshNodeType.Entrance and not NavMeshNodeType.Whirlpool;
        }

        public static FdPoint GetMainSectionPosInSection(FdPoint mainSectionPos, WorldSection section)
        {
            if (section.mainSectionChildPos != null)
            {
                return mainSectionPos.AddXY(-section.mainSectionChildPos.Value.j * 8, -section.mainSectionChildPos.Value.i * 8);
            }

            if (section.indoorMappingToMain != null)
            {
                IntRect mainRect = section.indoorMappingToMain.Value.GetIntRect();
                Fd xScale = Fd.New(mainRect.w) / section.pixelWidth;
                Fd yScale = Fd.New(mainRect.h) / section.pixelHeight;
                return new FdPoint((mainSectionPos.x - mainRect.x1) / xScale, (mainSectionPos.y - mainRect.y1) / yScale);
            }

            return mainSectionPos;
        }
    }

    // For a bot with no survivable route to the next circle, i.e. cut off from it by a wall or river: the reachable tile out of the storm closest
    // to the next circle's center, the last one the storm covers as it closes in. The bot waits there, hoping it covers those on the other side first.
    // A bot in the storm first steps out to the nearest tile out of it that it can reach alive. With none, it's engulfed and gets no move
    public class StormClingSearch
    {
        readonly Bot bot;
        readonly Func<GridCoords, bool> recordFunc;
        readonly Func<GridCoords, bool> isOutsideStormFunc;
        readonly Func<GridCoords, bool> isInStepOutReachFunc;
        GridCoords stepOutStart;
        int maxStepOutTiles;
        readonly NoAllocList<GridCoords> stepOutPath = new();
        // Written by the search on the pathfinding thread, read once it's awaited
        FdPoint nextCenter;
        GridCoords? best;
        LongFd bestDistSq;

        public StormClingSearch(Bot bot)
        {
            this.bot = bot;
            recordFunc = Record;
            isOutsideStormFunc = coords => !bot.world.storm.IsGridCoordsInStorm(coords, bot.character.section);
            isInStepOutReachFunc = coords => Math.Abs(coords.i - stepOutStart.i) <= maxStepOutTiles && Math.Abs(coords.j - stepOutStart.j) <= maxStepOutTiles;
        }

        public async ValueTask<MoveBN?> CreateMoveBNAsync(string debugIdentifier)
        {
            Character character = bot.character;
            World world = bot.world;
            WorldSection section = character.section;
            nextCenter = StormCenterPathing.GetMainSectionPosInSection(world.storm.nextStormCircle.center, section);
            best = null;
            GridCoords start = bot.GetPathfindingGridCoords(character);
            if (!isOutsideStormFunc(start)) return await CreateStepOutMoveBNAsync(debugIdentifier, start);
            Record(start);

            await bot.pathfinder.With(world.pathfinderNoAllocObjectPool.BorrowPathfinderNoAllocCache()).FindNearestTileAsync(
                bot, debugIdentifier, bot.sectionName, character.baseLayer.tileGrid, start, recordFunc, Bot.FindNextSafeZoneTileMaxVisitedTiles, isOutsideStormFunc);
            if (best is not GridCoords coords) return null;

            bot.lastClingWorldFrame = world.frameNum;
            bot.BotLog($"{debugIdentifier} has no survivable route to safety, so it clings to {section.name} {coords}, the closest it can get to the next circle's center out of the storm");
            return new MoveBN(bot, coords, section, debugReason: "cling");
        }

        async ValueTask<MoveBN?> CreateStepOutMoveBNAsync(string debugIdentifier, GridCoords start)
        {
            Character character = bot.character;
            World world = bot.world;
            stepOutStart = start;
            maxStepOutTiles = (StormCenterPathing.GetFramesUntilStormDeath(character) * character.speed / 8).intVal;
            GridCoords? coords = await bot.pathfinder.With(world.pathfinderNoAllocObjectPool.BorrowPathfinderNoAllocCache()).FindNearestTileAsync(
                bot, debugIdentifier, bot.sectionName, character.baseLayer.tileGrid, start, isOutsideStormFunc, Bot.FindNextSafeZoneTileMaxVisitedTiles, isInStepOutReachFunc);
            if (coords == null)
            {
                bot.BotLog($"{debugIdentifier} has no survivable route to safety and no ground out of the storm within {maxStepOutTiles} tiles, so it's engulfed");
                return null;
            }

            // The search only stays within reach in a straight line, so the walk there can still be a long way around, i.e. across a great divide
            using var stepOutPathContext = stepOutPath.Use();
            List<GridCoords> path = stepOutPathContext.list;
            await bot.pathfinder.With(world.pathfinderNoAllocObjectPool.BorrowPathfinderNoAllocCache()).FindBestPathAsync(
                bot, debugIdentifier, bot.sectionName, path, character.baseLayer.tileGrid, start, coords.Value, Bot.FindNextSafeZoneTileMaxVisitedTiles);
            int walkTiles = GetPathTiles(start, path);
            if (path.Count == 0 || walkTiles > maxStepOutTiles)
            {
                bot.BotLog($"{debugIdentifier} has no survivable route to safety, and the nearest ground out of the storm at {character.section.name} {coords} is {walkTiles} tiles' walk, more than the {maxStepOutTiles} it can survive, so it's engulfed");
                return null;
            }

            bot.lastClingWorldFrame = world.frameNum;
            bot.BotLog($"{debugIdentifier} has no survivable route to safety, so it steps out of the storm to {character.section.name} {coords} to cling");
            return new MoveBN(bot, coords.Value, character.section, debugReason: "step out to cling");
        }

        // Diagonal steps count as 1.5 tiles
        static int GetPathTiles(GridCoords start, List<GridCoords> path)
        {
            int halfTiles = 0;
            GridCoords prev = start;
            foreach (GridCoords coords in path)
            {
                halfTiles += coords.i != prev.i && coords.j != prev.j ? 3 : 2;
                prev = coords;
            }
            return halfTiles / 2;
        }

        // Never a match, so the search covers everything it can reach
        bool Record(GridCoords coords)
        {
            LongFd distSq = coords.ToNavMeshNodeFdPoint().SqeuDistanceTo(nextCenter);
            if (best == null || distSq < bestDistSq)
            {
                best = coords;
                bestDistSq = distSq;
            }
            return false;
        }
    }
}
