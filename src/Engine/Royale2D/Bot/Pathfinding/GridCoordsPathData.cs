using Pathfinding;
using Shared;

namespace Royale2D
{
    // Represents a path of grid coords that the AI will attempt to traverse.
    public class GridCoordsPathData
    {
        // Beyond this, walking straight back onto the cached nav link tile path is likely to hit a wall, so A* instead
        const int TilePathDirectRejoinMaxTileDistance = 4;
        const int DangerLookAheadTiles = 8;
        // How far past the first danger tile to look for a safe one to rejoin the path at
        const int DangerDetourMaxRejoinTiles = 24;
        // Detours run on the main thread, so they're kept short
        const int DangerDetourMaxVisitedTiles = 256;
        // Danger that a detour couldn't get around is only retried after this, rather than searching every frame
        const int DangerDetourCooldownFrames = 8;

        public readonly Bot bot;
        public NavMeshNode? destNode;
        public GridCoords? destinationGridCoords;
        public string sectionName; // section that this path is currently in
        // Previous node in the node path, used to look up the cached nav link tile path to destNode
        public readonly NavMeshNode? fromNode;

        public List<GridCoords> path = new();
        public int pathIndex;
        // While set, a worker thread may be writing path, so nothing else can read it
        Task? updatePathTask;
        bool recomputePathRequested;
        bool useLiveAStar;
        bool followingTilePath;
        readonly List<GridCoords> dangerDetourPath = new();
        // The cached tile path, kept when only the storm ruled it out, for when live A* comes up empty
        readonly List<GridCoords> stormFallbackPath = new();
        int lastDangerDetourFrame = int.MinValue / 2;

        // A path into an entrance can end without the bot going through it, i.e. one right by deep water. Ending then would have MoveBN
        // plan the next section's path on this section's map, so it pushes into the entrance until the section changes, or gives up
        const int EntrancePushFrames = 60;
        int entrancePushFrames;

        // Long enough to wait out the re-entry cooldown of a whirlpool just come out of
        const int WhirlpoolJumpMaxFrames = 5 * 60;
        const int WhirlpoolExitReachedDistance = 24;
        int whirlpoolJumpFrames;

        public GridCoordsPathData(Bot bot, NavMeshNode? destNode, GridCoords? destinationGridCoords, string sectionName, NavMeshNode? fromNode = null)
        {
            this.bot = bot;
            this.destNode = destNode;
            this.destinationGridCoords = destinationGridCoords;
            this.sectionName = sectionName;
            this.fromNode = fromNode;
        }

        // The only paths that may start a swim, see Bot.IsTilePathableForPathfinding
        bool isSwimLink => Bot.IsNavNodeInWater(destNode) || Bot.IsNavNodeInWater(fromNode);
        TilePathfinder pathfinder => isSwimLink ? bot.swimLinkPathfinder : bot.pathfinder;
        TilePathfinder hazardIgnoringPathfinder => isSwimLink ? bot.swimLinkHazardIgnoringPathfinder : bot.hazardIgnoringPathfinder;

        // Standing still on purpose this update, waiting for danger on the path ahead to pass (i.e. a bush fire), for BotStuckTracker
        public bool isHoldingForDanger { get; private set; }

        public BehaviorStatus Update(List<string> inputs, bool forceRecomputePath = false)
        {
            inputs.Clear();
            isHoldingForDanger = false;
            if (destNode?.type == NavMeshNodeType.Whirlpool)
            {
                if (fromNode != null && NavMeshNodeTypes.IsWhirlpoolJump(fromNode.type, destNode.type)) return UpdateWhirlpoolJump(inputs, fromNode, destNode);
                // It pulls the bot into its center itself, which the bot may never read as reaching the node
                if (bot.character.charState is WhirlpoolState) return BehaviorStatus.Done;
            }
            // Keep one-frame recompute requests (e.g. layer changes) while a query is pending,
            // then replace its result with a fresh query before following the path.
            recomputePathRequested |= forceRecomputePath;
            // A forced recompute means the bot got stuck, so the cached tile path (or walking straight back to it) didn't work out
            useLiveAStar |= forceRecomputePath;

            if (updatePathTask != null)
            {
                if (!TryFinishPathUpdate()) return BehaviorStatus.Running;
                if (!recomputePathRequested && path.Count == 0) return BehaviorStatus.Aborted;
            }

            if (path.Count == 0 || recomputePathRequested)
            {
                recomputePathRequested = false;
                updatePathTask = UpdatePathAsync().AsTask();
                if (!TryFinishPathUpdate()) return BehaviorStatus.Running;
                if (path.Count == 0)
                {
                    return BehaviorStatus.Aborted;
                }
            }

            isHoldingForDanger = pathIndex < path.Count && ShouldHoldForDangerAhead();
            if (isHoldingForDanger)
            {
                bot.OnHeldForDanger();
                return BehaviorStatus.Running;
            }

            if (pathIndex < path.Count)
            {
                GridCoords coords = path[pathIndex];
                FdPoint characterPos = bot.GetCurrentOrPredictedCenterPos();
                bool reachedCoords = characterPos.DistanceTo(coords.ToNavMeshNodeFdPoint()) < 3;
                if (reachedCoords)
                {
                    pathIndex++;
                    if (pathIndex >= path.Count)
                    {
                        if (GetEntranceToPushInto() is not Entrance entrance) return BehaviorStatus.Done;
                        bot.BotLog($"Reached entrance {entrance.entranceId} in {sectionName} but didn't go through it, pushing into it");
                        return UpdateEntrancePush(inputs, entrance);
                    }
                    else
                    {
                        // On incrementing path index, do another iteration of update to ensure we avoid frames with no inputs and janky run animations
                        return Update(inputs);
                    }
                }
                else
                {
                    AddInputsToGridCoords(inputs, coords, characterPos);
                }
            }
            else if (path.Count > 0 && GetEntranceToPushInto() is Entrance entrance)
            {
                return UpdateEntrancePush(inputs, entrance);
            }

            return BehaviorStatus.Running;
        }

        // No tile path to follow: swims into the entry whirlpool, waits out the spin, and is done once it comes out of the exit one
        BehaviorStatus UpdateWhirlpoolJump(List<string> inputs, NavMeshNode entryNode, NavMeshNode exitNode)
        {
            if (bot.character.charState is WhirlpoolState)
            {
                whirlpoolJumpFrames = 0;
                return BehaviorStatus.Running;
            }

            FdPoint characterPos = bot.GetCurrentOrPredictedCenterPos();
            if (characterPos.DistanceTo(exitNode.coords.ToNavMeshNodeFdPoint()) <= WhirlpoolExitReachedDistance) return BehaviorStatus.Done;

            if (++whirlpoolJumpFrames > WhirlpoolJumpMaxFrames)
            {
                bot.BotLog($"Couldn't get into the whirlpool at {entryNode.coords} in {sectionName} within {WhirlpoolJumpMaxFrames} frames. Aborting...");
                bot.MarkNavLinkFailed(entryNode, exitNode);
                return BehaviorStatus.Aborted;
            }

            AddInputsToGridCoords(inputs, entryNode.coords, characterPos);
            return BehaviorStatus.Running;
        }

        // Replans with live A* on the next update, i.e. when the path runs into a ledge the bot just found it can't jump, which live A* avoids
        public void RequestLiveRecompute()
        {
            recomputePathRequested = true;
            useLiveAStar = true;
        }

        // Path tiles ahead that keep going the same way (step is each axis -1, 0 or 1) over open ground, none of them in danger. Stops
        // counting at maxTiles. A ledge jump or the path's end breaks the run too, so moving straight down it never runs into anything
        public int GetStraightTilesAhead(IntPoint step, int maxTiles)
        {
            if (updatePathTask != null || bot.character.section.name != sectionName) return 0;

            int count = 0;
            for (int i = pathIndex + 1; i < path.Count && count < maxTiles; i++)
            {
                GridCoords prev = path[i - 1];
                if (path[i].i != prev.i + step.y || path[i].j != prev.j + step.x || !IsOpenGround(path[i]) || bot.IsTileInDanger(path[i])) break;
                count++;
            }
            return count;
        }

        // The tiles under the body at a path node. Paths also go through solid things the bot means to clear on the way (i.e. a bush to
        // lift or a cracked wall to bomb), as well as slopes and water
        bool IsOpenGround(GridCoords coords)
        {
            TileData[,] tileGrid = bot.character.baseLayer.tileGrid;
            for (int i = coords.i; i <= coords.i + 1; i++)
            {
                for (int j = coords.j; j <= coords.j + 1; j++)
                {
                    if (i < 0 || j < 0 || i >= tileGrid.GetLength(0) || j >= tileGrid.GetLength(1)) return false;
                    TileData tile = tileGrid[i, j];
                    if (tile.hitboxMode != TileHitboxMode.None || tile.hasWaterTag) return false;
                }
            }
            return true;
        }

        // The next node is ahead along step, and the bot is within about maxOffset pixels of the line through it,
        // so moving straight along step keeps passing through the path's nodes
        public bool IsLinedUpAlong(IntPoint step, int maxOffset)
        {
            if (updatePathTask != null || pathIndex >= path.Count || bot.character.section.name != sectionName) return false;

            FdPoint rel = path[pathIndex].ToNavMeshNodeFdPoint() - bot.GetCurrentOrPredictedCenterPos();
            Fd along = (rel.x * step.x) + (rel.y * step.y);
            // Scaled by step's length, which is longer diagonally, so the allowed offset is too
            Fd offset = ((rel.x * step.y) - (rel.y * step.x)).abs;
            int allowed = step.x != 0 && step.y != 0 ? maxOffset * 3 / 2 : maxOffset;
            return along >= 0 && offset <= allowed;
        }

        // Only while still in this path's section, since going through changes it. Land entrances can't be gone through
        Entrance? GetEntranceToPushInto()
        {
            if (destNode is not NavMeshNode node || !node.entranceName.IsSet() || bot.character.section.name != sectionName) return null;
            Entrance entrance = bot.world.entranceSystem.GetEntranceBySectionAndId(sectionName, node.entranceName);
            return entrance.land || entrance.linkedEntrance == null ? null : entrance;
        }

        BehaviorStatus UpdateEntrancePush(List<string> inputs, Entrance entrance)
        {
            // Falling into a pit entrance changes the section once the fall ends
            if (bot.character.charState is FallState or PitFallState) return BehaviorStatus.Running;

            if (++entrancePushFrames > EntrancePushFrames)
            {
                bot.BotLog($"Pushed into entrance {entrance.entranceId} in {sectionName} for {EntrancePushFrames} frames without going through it. Aborting...");
                return BehaviorStatus.Aborted;
            }

            AddInputsToPos(inputs, entrance.pos, bot.GetCurrentOrPredictedCenterPos());
            return BehaviorStatus.Running;
        }

        // Detours around danger and obstacles (see Bot.IsTileObstructed) on the path just ahead. A bot that's safe never steps into danger,
        // and waits for it to pass instead if there's no way around. One already in danger always keeps moving, the detour being the quickest
        // way out. Some danger is only detoured around, never waited for, see BotDangerZones.IsInDanger. An obstacle with no way around is
        // walked into as before, see IsObstructedJustAhead
        bool ShouldHoldForDangerAhead()
        {
            int detourIndex = FindDetourIndex(pathIndex, pathIndex + DangerLookAheadTiles);
            if (detourIndex < 0) return false;

            if (bot.updateFrame - lastDangerDetourFrame >= DangerDetourCooldownFrames)
            {
                lastDangerDetourFrame = bot.updateFrame;
                TrySpliceDangerDetour(detourIndex);
            }

            return FindDangerIndex(pathIndex, pathIndex + DangerLookAheadTiles, forDetour: false) == pathIndex && !bot.IsInDanger();
        }

        // The next path node or the one after is obstructed with no detour found, i.e. a somaria block sealing a corridor, so a bot that
        // can't lift it right now should let go of what's stopping it before walking into it
        public bool IsObstructedJustAhead()
        {
            if (updatePathTask != null || bot.character.section.name != sectionName) return false;
            int endIndex = Math.Min(pathIndex + 2, path.Count);
            for (int i = pathIndex; i < endIndex; i++)
            {
                if (bot.IsPathNodeObstructed(path[i])) return true;
            }
            return false;
        }

        int FindDangerIndex(int startIndex, int endIndex, bool forDetour)
        {
            endIndex = Math.Min(endIndex, path.Count);
            for (int i = startIndex; i < endIndex; i++)
            {
                if (bot.IsTileInDanger(path[i], forDetour)) return i;
            }
            return -1;
        }

        int FindDetourIndex(int startIndex, int endIndex)
        {
            endIndex = Math.Min(endIndex, path.Count);
            for (int i = startIndex; i < endIndex; i++)
            {
                if (ShouldDetourAround(path[i])) return i;
            }
            return -1;
        }

        bool ShouldDetourAround(GridCoords coords)
        {
            return bot.IsTileInDanger(coords, forDetour: true) || bot.IsPathNodeObstructed(coords);
        }

        // Replaces the path up to the first clear tile past the danger or obstacle with the cheapest way there, which goes around it if it can
        void TrySpliceDangerDetour(int detourIndex)
        {
            int rejoinIndex = -1;
            int endIndex = Math.Min(path.Count, detourIndex + DangerDetourMaxRejoinTiles);
            for (int i = detourIndex + 1; i < endIndex; i++)
            {
                if (!ShouldDetourAround(path[i]))
                {
                    rejoinIndex = i;
                    break;
                }
            }
            if (rejoinIndex < 0) return;

            Character character = bot.character;
            (isSwimLink ? bot.swimLinkDangerDetourPathfinder : bot.dangerDetourPathfinder).With(bot.world.pathfinderNoAllocObjectPool.BorrowPathfinderNoAllocCache())
                .FindBestPath(dangerDetourPath, character.baseLayer.tileGrid, bot.GetPathfindingGridCoords(character), path[rejoinIndex], DangerDetourMaxVisitedTiles);
            if (dangerDetourPath.Count == 0) return;

            path.RemoveRange(0, rejoinIndex + 1);
            path.InsertRange(0, dangerDetourPath);
            pathIndex = 0;
            bot.BotLog($"Detoured around danger or an obstacle to {dangerDetourPath[^1]}");
        }

        bool TryFinishPathUpdate()
        {
            if (!updatePathTask!.IsCompleted) return false;

            Task completedTask = updatePathTask;
            updatePathTask = null;
            completedTask.ObserveResult(bot);
            pathIndex = 0;
            // A new path can run back through what the last detour went around, so it gets looked over right away
            lastDangerDetourFrame = int.MinValue / 2;
            return true;
        }

        public async ValueTask UpdatePathAsync()
        {
            path.Clear();
            stormFallbackPath.Clear();
            followingTilePath = false;
            GridCoords startGridCoords = bot.GetPathfindingGridCoords(bot.character);
            GridCoords? endGridCoords = null;
            if (destNode != null)
            {
                endGridCoords = destNode.coords;
                followingTilePath = TryUseCachedTilePath(destNode, startGridCoords);
                if (!followingTilePath)
                {
                    bool reachedMaxVisited = await pathfinder
                        .With(bot.world.pathfinderNoAllocObjectPool.BorrowPathfinderNoAllocCache(), isDestPitEntrance: IsDestPitEntrance(destNode))
                        .FindBestPathAsync(bot, "UpdatePath", bot.sectionName, path, bot.character.baseLayer.tileGrid, startGridCoords, endGridCoords.Value, Bot.UpdatePathToNodeMaxVisitedTiles);
                    if (reachedMaxVisited)
                    {
                        await hazardIgnoringPathfinder
                            .With(bot.world.pathfinderNoAllocObjectPool.BorrowPathfinderNoAllocCache(), isDestPitEntrance: IsDestPitEntrance(destNode))
                            .FindBestPathAsync(bot, "UpdatePathIgnoringHazards", bot.sectionName, path, bot.character.baseLayer.tileGrid, startGridCoords, endGridCoords.Value, Bot.UpdatePathToNodeMaxVisitedTiles);
                    }
                }
                // A bot in the storm crosses storm tiles on any way out, and each one's cost gives live A* more to search, which can run it past
                // its visited tile cap. Aborting then left bots standing still in the storm until they died, so walk the cached path through it
                if (path.Count == 0 && stormFallbackPath.Count > 0)
                {
                    path.AddRange(stormFallbackPath);
                    followingTilePath = true;
                    bot.BotLog($"Live A* found no path to {destNode.coords}, following the cached tile path through the storm instead");
                }
                if (path.Count > 0 && destNode.entranceName.IsSet())
                {
                    AppendEntranceFollowThrough(path, destNode);
                }
            }
            else
            {
                if (destinationGridCoords == null) return;

                endGridCoords = destinationGridCoords.Value;
                bool reachedMaxVisited = await bot.pathfinder.With(bot.world.pathfinderNoAllocObjectPool.BorrowPathfinderNoAllocCache()).FindBestPathAsync(bot, "UpdatePath", bot.sectionName, path, bot.character.baseLayer.tileGrid, startGridCoords, endGridCoords.Value, Bot.UpdatePathToGridCoordsMaxVisitedTiles);
                if (reachedMaxVisited)
                {
                    await bot.hazardIgnoringPathfinder.With(bot.world.pathfinderNoAllocObjectPool.BorrowPathfinderNoAllocCache()).FindBestPathAsync(bot, "UpdatePathIgnoringHazards", bot.sectionName, path, bot.character.baseLayer.tileGrid, startGridCoords, endGridCoords.Value, Bot.UpdatePathToGridCoordsMaxVisitedTiles);
                }
            }

            if (path.Count == 0)
            {
                bot.BotLog($"PathData couldn't construct a path from {startGridCoords} to {endGridCoords} in {sectionName}.");
            }
        }

        // Fills path from the nav link tile path pre-computed at export. If the bot is off it, the path starts with the
        // nearest tile path coords so the bot walks straight back onto it.
        bool TryUseCachedTilePath(NavMeshNode destNode, GridCoords startGridCoords)
        {
            if (!Bot.UseNavMeshTilePaths || useLiveAStar || fromNode == null) return false;
            if (fromNode.mapSection != destNode.mapSection || bot.character.section != destNode.mapSection) return false;
            if (!bot.world.navMesh.TryGetTilePath(fromNode, destNode, out List<GridCoords>? tilePath)) return false;

            (int joinIndex, int joinDistance) = FindTilePathJoinIndex(tilePath!, fromNode.coords, startGridCoords);
            if (joinDistance > TilePathDirectRejoinMaxTileDistance)
            {
                useLiveAStar = true;
                return false;
            }

            // Already on the join coords, so start from the one after it (but always keep the last one, the dest node)
            int firstIndex = joinDistance == 0 ? Math.Min(joinIndex + 1, tilePath!.Count - 1) : joinIndex;
            if (!IsCachedTilePathStillWalkable(tilePath!, Math.Max(firstIndex, 0), destNode, out bool blockedOnlyByStorm))
            {
                if (blockedOnlyByStorm) AddTilePath(stormFallbackPath, tilePath!, firstIndex);
                useLiveAStar = true;
                return false;
            }

            AddTilePath(path, tilePath!, firstIndex);
            return true;
        }

        void AddTilePath(List<GridCoords> output, List<GridCoords> tilePath, int firstIndex)
        {
            if (firstIndex < 0)
            {
                output.Add(fromNode!.coords);
                firstIndex = 0;
            }

            for (int i = firstIndex; i < tilePath.Count; i++)
            {
                output.Add(tilePath[i]);
            }
        }

        // Tile paths are exported against the original map, so tiles changed since (e.g. a lifted rock revealing a GroundEntrance with solid
        // edges) can block them. Every exported tile was walkable at export, so a failure here means the live grid changed or this bot can't
        // use it (e.g. a bush in the storm). Checking up front avoids walking into the wall until stuck detection forces live A*.
        // Exported paths also ignore the storm, so one through it goes live too, where A* weighs the storm's cost. blockedOnlyByStorm is set
        // when every tile is still walkable and the storm is the only reason
        bool IsCachedTilePathStillWalkable(List<GridCoords> tilePath, int firstIndex, NavMeshNode destNode, out bool blockedOnlyByStorm)
        {
            blockedOnlyByStorm = false;
            TilePathfinder pathfinder = this.pathfinder.With(bot.pathfinder.noAllocCache, isDestPitEntrance: IsDestPitEntrance(destNode));
            TileData[,] tileGrid = bot.character.baseLayer.tileGrid;
            int stormIndex = -1;
            for (int i = firstIndex; i < tilePath.Count; i++)
            {
                if (!pathfinder.IsWalkable(tileGrid, tilePath[i]))
                {
                    bot.BotLog($"Cached tile path to {destNode.coords} blocked at {tilePath[i]}, using live A*");
                    return false;
                }
                if (stormIndex < 0 && bot.world.storm.IsGridCoordsInStorm(tilePath[i], bot.character.section)) stormIndex = i;
            }

            if (stormIndex >= 0)
            {
                bot.BotLog($"Cached tile path to {destNode.coords} goes through the storm at {tilePath[stormIndex]}, using live A*");
                blockedOnlyByStorm = true;
                return false;
            }
            return true;
        }

        // The node the bot is walking to along a cached nav link tile path, or null if it isn't on one
        public NavMeshNode? GetTilePathDestNode()
        {
            return followingTilePath && !useLiveAStar && destNode?.mapSection == bot.character.section ? destNode : null;
        }

        // Index -1 is fromCoords, which isn't in the tile path itself. Ties go to the later index to avoid backtracking.
        public static (int index, int distance) FindTilePathJoinIndex(List<GridCoords> tilePath, GridCoords fromCoords, GridCoords coords)
        {
            int bestIndex = -1;
            int bestDistance = GetChebyshevDistance(fromCoords, coords);
            for (int i = 0; i < tilePath.Count; i++)
            {
                int distance = GetChebyshevDistance(tilePath[i], coords);
                if (distance <= bestDistance)
                {
                    bestIndex = i;
                    bestDistance = distance;
                }
            }

            return (bestIndex, bestDistance);
        }

        static int GetChebyshevDistance(GridCoords a, GridCoords b)
        {
            return Math.Max(Math.Abs(a.i - b.i), Math.Abs(a.j - b.j));
        }

        bool IsDestPitEntrance(NavMeshNode destNode)
        {
            if (!destNode.entranceName.IsSet())
            {
                return false;
            }

            return bot.world.entranceSystem.GetEntranceBySectionAndId(sectionName, destNode.entranceName).fall;
        }

        private void AppendEntranceFollowThrough(List<GridCoords> path, NavMeshNode destNode)
        {
            if (!destNode.entranceName.IsSet())
            {
                return;
            }

            Entrance entrance = bot.world.entranceSystem.GetEntranceBySectionAndId(sectionName, destNode.entranceName);
            (int iOffset, int jOffset) = GetGridOffsetForDirection(entrance.enterDir);
            GridCoords coords = destNode.coords;
            for (int step = 0; step < 2; step++)
            {
                coords = new GridCoords(coords.i + iOffset, coords.j + jOffset);
                path.Add(coords);
            }
        }

        private (int iOffset, int jOffset) GetGridOffsetForDirection(Direction direction)
        {
            return direction switch
            {
                Direction.Up => (1, 0),
                Direction.Down => (-1, 0),
                Direction.Left => (0, 1),
                Direction.Right => (0, -1),
                _ => (0, 0),
            };
        }

        void AddInputsToGridCoords(List<string> inputs, GridCoords coords, FdPoint characterPos)
        {
            AddInputsToPos(inputs, coords.ToNavMeshNodeFdPoint(), characterPos);
        }

        static void AddInputsToPos(List<string> inputs, FdPoint targetPos, FdPoint characterPos)
        {
            FdPoint delta = characterPos.DirTo(targetPos);

            if (delta.x < -2) inputs.Add(Control.Left);
            else if (delta.x > 2) inputs.Add(Control.Right);

            if (delta.y < -2) inputs.Add(Control.Up);
            else if (delta.y > 2) inputs.Add(Control.Down);
        }
    }
}
