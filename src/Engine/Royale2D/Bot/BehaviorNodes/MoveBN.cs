using Shared;

namespace Royale2D
{
    // Represents a behavior where AI will move from one part of the map to another. Consists of a list of GridCoordsPathData which it traverses one by one
    public class MoveBN : BehaviorNode
    {
        // Node skipped forward to must be reachable within this many path tiles.
        const int NodeSkipMaxPathLengthToSkippedNode = 64;
        const int ShortcutMaxDistancePixels = NodeSkipMaxPathLengthToSkippedNode * 8;
        const int CheckShortcutsCheckFrames = 15;

        readonly List<GridCoordsPathData> pathDatas = new();
        readonly NoAllocList<GridCoords> nodeSkipPath = new();
        public readonly GridCoords destinationGridCoords;
        public readonly WorldSection destinationSection;
        public readonly string debugReason;
        readonly BotCooldown checkShortcutsCooldown;

        int pathDataIndex;
        public GridCoordsPathData? currentPathData => pathDataIndex < pathDatas.Count ? pathDatas[pathDataIndex] : null;

        string? lastSection;
        FdPoint? lastObservedPos;
        int walkFramesWithoutDistanceCovered;
        bool attemptedWalkLastFrame;
        bool heldDiagonalLastFrame;

        // A bot walking but staying within a few pixels, i.e. jittering against something, which the zero movement repath misses. Every so
        // often it repaths, and logs so a stuck bot's story says what it was doing instead of going quiet
        const int BarelyMovingRadius = 8;
        const int BarelyMovingRepathFrames = 60;
        FdPoint barelyMovingAnchor;
        int barelyMovingFrames;
        bool barelyMovingRepathPending;

        // Holding a diagonal into a slope head-on, a seam between tiles or an actor can leave the bot not moving at all, while either
        // direction alone might slide it free. So once stuck on a diagonal, it holds one direction alone, then the other. Runs well before
        // the no progress repath
        const int DiagonalStuckFrames = 6;
        const int AxisProbeFrames = 12;
        const int AxisProbeUnstuckPixels = 8;
        int diagonalStuckFrames;
        string? probeDir;
        string? firstProbeDir;
        int probeFrames;
        FdPoint probeStartPos;
        Task? checkShortcutsTask;

        // Constructor for moving along a node path, with optional destination grid coords and section if they aren't the same as the last node
        public MoveBN(Bot bot, List<NavMeshNode> nodes, GridCoords? destinationGridCoords = null, WorldSection? destinationSection = null, string debugReason = "") : base(bot)
        {
            checkShortcutsCooldown = new BotCooldown(bot, CheckShortcutsCheckFrames);
            if (nodes == null || nodes.Count == 0) throw new Exception("Can't have null/empty nodes here, use other MoveBN constructor");

            for (int i = 0; i < nodes.Count; i++)
            {
                NavMeshNode currentNode = nodes[i];
                NavMeshNode? prevNode = i > 0 ? nodes[i - 1] : null;

                if (i == 0 && (ShouldSkipFirstEntranceNode(currentNode, nodes) || ShouldSkipFirstWhirlpoolNode(currentNode, nodes)))
                {
                    continue;
                }

                // If this is current node is an entrance node being popped out of, then skip this node,
                // because moving to this node is pointless and error prone - it's right next to the entrance and could cause the bot to go back into it, or at least janky movement
                if (prevNode?.entranceName?.IsSet() == true && currentNode.entranceName.IsSet() && prevNode.entranceName == currentNode.entranceName)
                {
                    continue;
                }

                // prevNode is used even if it was skipped above, since it still defines the nav link whose cached tile path leads here
                pathDatas.Add(new GridCoordsPathData(bot, currentNode, null, currentNode.mapSectionName, prevNode));
            }
            if (destinationGridCoords != null && destinationSection != null)
            {
                pathDatas.Add(new GridCoordsPathData(bot, null, destinationGridCoords.Value, destinationSection.name));
            }
            this.destinationGridCoords = destinationGridCoords ?? pathDatas[^1].destNode!.coords;
            this.destinationSection = destinationSection ?? nodes.LastOrDefault(node => node.mapSection != null)?.mapSection ?? character.section;
            this.debugReason = debugReason;
            if (pathDatas.Count == 0)
            {
                status = BehaviorStatus.Aborted;
            }
        }

        bool ShouldSkipFirstEntranceNode(NavMeshNode node, List<NavMeshNode> nodes)
        {
            if (!node.entranceName.IsSet())
            {
                return false;
            }

            if (nodes.Count < 2)
            {
                return true;
            }

            Entrance entrance = bot.world.entranceSystem.GetEntranceBySectionAndId(node.mapSectionName, node.entranceName);
            return entrance.linkedEntrance == null || nodes[1].mapSectionName != entrance.linkedEntrance.sectionName;
        }

        // A path can start from the whirlpool the bot is closest to without jumping, and swimming to it would warp the bot
        static bool ShouldSkipFirstWhirlpoolNode(NavMeshNode node, List<NavMeshNode> nodes)
        {
            return node.type == NavMeshNodeType.Whirlpool && (nodes.Count < 2 || !NavMeshNodeTypes.IsWhirlpoolJump(node.type, nodes[1].type));
        }

        // Constructor for moving directly to a gridcoords/section without using nodes
        public MoveBN(Bot bot, GridCoords destinationGridCoords, WorldSection destinationSection, NavMeshNode? chestToOpen = null, string debugReason = "") : base(bot)
        {
            checkShortcutsCooldown = new BotCooldown(bot, CheckShortcutsCheckFrames);
            pathDatas.Add(new GridCoordsPathData(bot, null, destinationGridCoords, destinationSection.name));

            this.destinationGridCoords = destinationGridCoords;
            this.destinationSection = destinationSection;
            this.debugReason = debugReason;
        }

        public string GetDebugDescription()
        {
            string reason = debugReason.IsSet() ? debugReason : "unknown";
            return $"{reason}; destination={destinationSection.name} {destinationGridCoords}";
        }

        public override GridCoordsPathData? GetCurrentPathData()
        {
            return currentPathData;
        }

        bool inited;

        public override BehaviorInputs Update()
        {
            if (!inited)
            {
                inited = true;
                //Helpers.DebugLog("INIT");
            }

            inputs.Clear();

            if (status == BehaviorStatus.Running)
            {
                UpdateNodePathAndReturnInputs(inputs.held);
                if (ShouldLiftObstacleInWay() || ShouldPickUpItemInWay() || ShouldSwimStroke())
                {
                    inputs.pressed.Add(Control.Action);
                }
            }

            return inputs;
        }

        // Somaria blocks aren't in the tile grid paths are planned on, so a path can run right through one
        bool ShouldLiftObstacleInWay()
        {
            return character.charState is IdleState idleState
                && idleState.GetPotentialAction() is PotentialAction action
                && (action.IsLiftTileClump() || action.IsLiftCaneBlock());
        }

        // Pickups outrank lifts, so an item lying against a bush or rock in the way blocks the lift, and the bot would push into it forever.
        // Picking the item up clears the way, like a human would. Only once blocked by something liftable right ahead, so bots don't grab
        // items they walk past or wait next to (i.e. one they just tossed)
        bool ShouldPickUpItemInWay()
        {
            return barelyMovingFrames >= PickUpItemInWayBlockedFrames
                && character.charState is IdleState idleState
                && idleState.GetPotentialAction() is PotentialAction action
                && action.GetCollectingFieldItem() != null
                && IsLiftableAhead(character);
        }

        static bool IsLiftableAhead(Character character)
        {
            return character.baseLayer.GetTileClumpAt(character.GetCenterPos() + character.directionComponent.ForwardFdVec(LiftableAheadDistance), TileClumpTags.Liftable) != null;
        }

        const int PickUpItemInWayBlockedFrames = 20;
        // From the character's center, a few pixels past its edge
        const int LiftableAheadDistance = 12;

        // Strokes go twice as fast as paddling and start whenever the last one's cooldown ends, so the bot keeps pressing. Not near the
        // shore it's swimming at: presses land next frame, where one just after climbing out would be an idle Action press instead
        bool ShouldSwimStroke()
        {
            if (character.charState is not SwimState) return false;
            FdPoint ahead = character.GetCenterPos() + character.directionComponent.ForwardFdVec(SwimStrokeShoreDistance);
            return bot.IsWaterTile(new GridCoords(ahead.y.intVal / 8, ahead.x.intVal / 8));
        }

        const int SwimStrokeShoreDistance = 12;

        void UpdateNodePathAndReturnInputs(List<string> inputs)
        {
            if (pathDataIndex >= pathDatas.Count) return;

            // If character's section changes, and it matches next node's section, they went thru entrance, so increment path index
            bool sectionChanged = lastSection != null && lastSection != character.section.name;
            if (sectionChanged)
            {
                if (pathDataIndex < pathDatas.Count - 1 && character.section.name == pathDatas[pathDataIndex + 1].sectionName)
                {
                    pathDataIndex++;
                }
                else
                {
                    bot.BotLog($"Character changed map section unintentionally during pathfinding. lastSection={lastSection}, currentSection={character.section.name}, pathDataIndex={pathDataIndex}, prevPathData={GetPathDataDebugDescription(pathDataIndex - 1)}, currentPathData={GetPathDataDebugDescription(pathDataIndex)}, nextPathData={GetPathDataDebugDescription(pathDataIndex + 1)}. Aborting...");
                    status = BehaviorStatus.Aborted;
                    return;
                }
            }

            // This stops bots in combat or fielditem pickup BN from jittering when changing MoveBN's due to target moving position, but is slow.
            // Same create-if-null/poll-if-completed idiom as GridCoordsPathData.updatePathTask/CombatBN.checkTargetValidTask. This MoveBN's
            // own state (section, layer, pathDataIndex) keeps moving on while the check is queued/running, since normal movement happens every
            // frame in parallel - TryShortcutToDirectDestinationPathAsync/TrySkipCloseNavMeshNodeAsync each re-validate their own preconditions
            // right before applying a result, rather than trusting what was true back when they started.
            // Smart bots only: each check costs a live pathfind, and taking a shortcut knocks the bot off its cached nav link tile paths.
            if (checkShortcutsTask == null)
            {
                if (bot.isSmart && checkShortcutsCooldown.IsReady())
                {
                    checkShortcutsTask = CheckShortcutsAsync().AsTask();
                }
            }
            else if (checkShortcutsTask.IsCompleted)
            {
                checkShortcutsTask.ObserveResult(bot);
                checkShortcutsTask = null;
                checkShortcutsCooldown.MarkChecked();
            }

            bool forceRecomputePath = false;

            // If character is stuck running against a wall for 60 frames, recompute path, as it may have been knocked astray and can no longer reach the next tile in the path
            if (DidLastFrameWalkCoverNoDistance())
            {
                walkFramesWithoutDistanceCovered++;
                if (walkFramesWithoutDistanceCovered >= 60)
                {
                    forceRecomputePath = true;
                    walkFramesWithoutDistanceCovered = 0;
                }
            }
            else
            {
                walkFramesWithoutDistanceCovered = 0;
            }

            if (barelyMovingRepathPending)
            {
                forceRecomputePath = true;
                barelyMovingRepathPending = false;
            }

            if (!pathDatas.InRange(pathDataIndex))
            {
                Helpers.Assert(false, "pathDataIndex out of range in pathDatas");
                status = BehaviorStatus.Done;
            }
            else
            {
                GridCoordsPathData pathData = pathDatas[pathDataIndex];
                BehaviorStatus pathDataStatus = pathData.Update(inputs, forceRecomputePath);
                if (pathDataStatus == BehaviorStatus.Done)
                {
                    pathDataIndex++;
                    if (pathDataIndex >= pathDatas.Count)
                    {
                        status = BehaviorStatus.Done;
                    }
                }
                else if (pathDataStatus == BehaviorStatus.Aborted)
                {
                    bot.BotLog($"Tile path did not exist between two nodes");
                    // Only when the search ran from a walkable spot inside the link's section. A bot that slipped through an entrance by
                    // accident, or got knocked somewhere unwalkable, says nothing about the link, and skipping it could cut off the way back.
                    // Nor when the bot or either end is in the storm, whose tile costs can run live A* past its cap on a fine link, and skipping
                    // it could cut off the only way out of the storm or to a moon pearl
                    if (pathData.fromNode is NavMeshNode fromNode && pathData.destNode is NavMeshNode destNode
                        && fromNode.mapSectionName == character.section.name && destNode.mapSectionName == character.section.name
                        && bot.pathfinder.IsWalkable(character.baseLayer.tileGrid, character.GetGridCoords())
                        && !world.storm.IsPosInStorm(character.pos, character.section)
                        && !world.storm.IsGridCoordsInStorm(fromNode.coords, character.section)
                        && !world.storm.IsGridCoordsInStorm(destNode.coords, character.section))
                    {
                        bot.MarkNavLinkFailed(fromNode, destNode);
                    }
                    status = BehaviorStatus.Aborted;
                }
            }

            UpdateDiagonalUnstick(inputs);
            UpdateBarelyMoving(inputs);
            RefreshCharacterLastData(inputs);
        }

        void UpdateBarelyMoving(List<string> inputs)
        {
            bool walking = (character.charState is IdleState or SwimState) && (GetHeldHorizontal(inputs) != null || GetHeldVertical(inputs) != null);
            if (!walking) return;

            if (barelyMovingFrames == 0 || character.pos.DistanceTo(barelyMovingAnchor) > BarelyMovingRadius)
            {
                barelyMovingAnchor = character.pos;
                barelyMovingFrames = 1;
                return;
            }

            if (++barelyMovingFrames % BarelyMovingRepathFrames != 0) return;
            barelyMovingRepathPending = true;
            bot.BotLog($"Barely moving: within {BarelyMovingRadius}px of {character.GetGridCoords()} in {character.section.name} for {barelyMovingFrames} frames while walking ({debugReason}). Holding {DescribeControls(inputs)}, next path tile {DescribeNextPathTile()}, state {character.charState.GetType().Name}, repathing");
        }

        string DescribeNextPathTile()
        {
            return currentPathData is GridCoordsPathData pathData && pathData.pathIndex < pathData.path.Count ? pathData.path[pathData.pathIndex].ToString() : "none (end of path)";
        }

        public static string DescribeControls(List<string> controls)
        {
            return controls.Count == 0 ? "nothing" : string.Join("+", controls.Select(ShortControlName));
        }

        public static string ShortControlName(string? control)
        {
            if (control == null) return "none";
            string name = control.StartsWith("control_") ? control.Substring("control_".Length) : control;
            return name.Length > 0 ? char.ToUpperInvariant(name[0]) + name.Substring(1) : name;
        }

        void RefreshCharacterLastData(List<string> inputs)
        {
            lastSection = character.section.name;
            lastObservedPos = character.pos;
            attemptedWalkLastFrame = character.charState is IdleState or SwimState
                && (inputs.Contains(Control.Left) || inputs.Contains(Control.Right)
                    || inputs.Contains(Control.Up) || inputs.Contains(Control.Down));
            heldDiagonalLastFrame = GetHeldHorizontal(inputs) != null && GetHeldVertical(inputs) != null;
        }

        void UpdateDiagonalUnstick(List<string> inputs)
        {
            if (probeDir != null)
            {
                UpdateAxisProbe(inputs);
                return;
            }

            string? horizontal = GetHeldHorizontal(inputs);
            bool stuckOnDiagonal = heldDiagonalLastFrame && horizontal != null && GetHeldVertical(inputs) != null && DidLastFrameWalkCoverNoDistance();
            diagonalStuckFrames = stuckOnDiagonal ? diagonalStuckFrames + 1 : 0;
            if (diagonalStuckFrames < DiagonalStuckFrames) return;

            diagonalStuckFrames = 0;
            firstProbeDir = horizontal;
            bot.BotLog($"Stuck on a diagonal ({ShortControlName(horizontal)}+{ShortControlName(GetHeldVertical(inputs))}) for {DiagonalStuckFrames} frames at {character.GetGridCoords()} in {character.section.name}, trying {ShortControlName(horizontal)} alone");
            StartAxisProbe(horizontal!, inputs);
        }

        void StartAxisProbe(string dir, List<string> inputs)
        {
            probeDir = dir;
            probeFrames = 0;
            probeStartPos = character.pos;
            HoldOnlyProbeDir(inputs);
        }

        void UpdateAxisProbe(List<string> inputs)
        {
            string dir = probeDir!;
            // Steering no longer wants this direction, i.e. it moved on to another path tile, so the probe is moot
            if (!inputs.Contains(dir))
            {
                bot.BotLog($"Stopped trying {ShortControlName(dir)} alone to unstick a diagonal, since the path no longer heads {ShortControlName(dir)}");
                probeDir = null;
                return;
            }

            probeFrames++;
            FdPoint moved = character.pos - probeStartPos;
            int movedPixels = (moved.x.abs + moved.y.abs).intVal;
            if (movedPixels >= AxisProbeUnstuckPixels || (probeFrames >= AxisProbeFrames && movedPixels > 0))
            {
                bot.BotLog($"Unstuck a diagonal by holding {ShortControlName(dir)} alone at {character.GetGridCoords()} in {character.section.name}");
                probeDir = null;
                return;
            }

            if (probeFrames < AxisProbeFrames)
            {
                HoldOnlyProbeDir(inputs);
                return;
            }

            string? otherDir = GetHeldVertical(inputs);
            if (dir == firstProbeDir && otherDir != null)
            {
                bot.BotLog($"Holding {ShortControlName(dir)} alone was blocked too, trying {ShortControlName(otherDir)} alone");
                StartAxisProbe(otherDir, inputs);
                return;
            }

            bot.BotLog($"Tried to unstick a diagonal by holding {ShortControlName(firstProbeDir)} then {ShortControlName(dir)} alone, but both were blocked at {character.GetGridCoords()} in {character.section.name}");
            probeDir = null;
        }

        // Drops the other axis' direction, keeping any non-direction inputs
        void HoldOnlyProbeDir(List<string> inputs)
        {
            bool isHorizontal = probeDir == Control.Left || probeDir == Control.Right;
            if (isHorizontal)
            {
                inputs.Remove(Control.Up);
                inputs.Remove(Control.Down);
            }
            else
            {
                inputs.Remove(Control.Left);
                inputs.Remove(Control.Right);
            }
        }

        static string? GetHeldHorizontal(List<string> inputs)
        {
            if (inputs.Contains(Control.Left)) return Control.Left;
            if (inputs.Contains(Control.Right)) return Control.Right;
            return null;
        }

        static string? GetHeldVertical(List<string> inputs)
        {
            if (inputs.Contains(Control.Up)) return Control.Up;
            if (inputs.Contains(Control.Down)) return Control.Down;
            return null;
        }

        string GetPathDataDebugDescription(int index)
        {
            if (index < 0 || index >= pathDatas.Count)
            {
                return "none";
            }

            GridCoordsPathData pathData = pathDatas[index];
            if (pathData.destNode == null)
            {
                return $"direct destination, type=default, coords={pathData.destinationGridCoords}, section={pathData.sectionName}";
            }

            NavMeshNode node = pathData.destNode;
            return $"node id={node.id}, type={GetNodeDebugType(node)}, coords={node.coords}, section={node.mapSectionName}";
        }

        string GetNodeDebugType(NavMeshNode node)
        {
            if (node.entranceName.IsSet())
            {
                return $"entrance:{node.entranceName}";
            }

            if (node.chestCoords != null)
            {
                return $"chest:{node.chestCoords.Value}";
            }

            return "default";
        }

        async ValueTask CheckShortcutsAsync()
        {
            // Don't follow nodes at all if can just quickly tile-pathfind directly to destination, stops bot from doing roundabout node touching in close range of destination
            await TryShortcutToDirectDestinationPathAsync();

            // Don't go to next node if next next (and so forth) node is quickly accessible via pathfinding, stops bot from doing roundabout node touching if further nodes are nearby
            await SkipCloseNavMeshNodesAsync();
        }

        bool DidLastFrameWalkCoverNoDistance()
        {
            return attemptedWalkLastFrame
                && lastObservedPos != null
                && character.pos == lastObservedPos.Value;
        }

        async ValueTask SkipCloseNavMeshNodesAsync()
        {
            while (await TrySkipCloseNavMeshNodeAsync())
            {
            }
        }

        async ValueTask<bool> TrySkipCloseNavMeshNodeAsync()
        {
            if (IsFollowingDirectDestinationPath() || pathDataIndex >= pathDatas.Count - 1)
            {
                return false;
            }

            int checkedPathDataIndex = pathDataIndex;
            GridCoordsPathData nextPathData = pathDatas[checkedPathDataIndex];
            GridCoordsPathData nextNextPathData = pathDatas[checkedPathDataIndex + 1];
            if (nextPathData.destNode == null || nextNextPathData.destNode == null)
            {
                return false;
            }

            NavMeshNode nextNode = nextPathData.destNode;
            NavMeshNode nextNextNode = nextNextPathData.destNode;
            if (nextNode.entranceName.IsSet()
                || nextNode.type == NavMeshNodeType.Whirlpool
                || nextPathData.sectionName != character.section.name
                || nextNextPathData.sectionName != character.section.name)
            {
                return false;
            }

            FdPoint characterCenter = character.GetCenterPos();
            if (characterCenter.DistanceTo(nextNode.coords.ToNavMeshNodeFdPoint()) > ShortcutMaxDistancePixels)
            {
                return false;
            }

            if (characterCenter.DistanceTo(nextNextNode.coords.ToNavMeshNodeFdPoint()) > ShortcutMaxDistancePixels)
            {
                return false;
            }

            int pathLengthToSkippedNode = await MeasureNodeSkipPathLengthAsync(nextNextNode);
            if (pathLengthToSkippedNode <= 0 || pathLengthToSkippedNode > NodeSkipMaxPathLengthToSkippedNode)
            {
                return false;
            }

            // pathDataIndex may have already advanced on its own (normal segment completion) while this was
            // queued/running - don't apply a stale skip decision on top of movement that's already happened.
            if (pathDataIndex != checkedPathDataIndex)
            {
                return false;
            }

            pathDataIndex++;
            return true;
        }

        async ValueTask<int> MeasureNodeSkipPathLengthAsync(NavMeshNode node)
        {
            using var nodeSkipPathContext = nodeSkipPath.Use();
            List<GridCoords> nodeSkipPathResults = nodeSkipPathContext.list;
            await bot.pathfinder
                .With(bot.world.pathfinderNoAllocObjectPool.BorrowPathfinderNoAllocCache(), isDestPitEntrance: IsPitEntranceNode(node))
                .FindBestPathAsync(
                    bot,
                    "MeasureNodeSkipPathLength",
                    bot.sectionName,
                    nodeSkipPathResults,
                    character.baseLayer.tileGrid,
                    bot.GetPathfindingGridCoords(character),
                    node.coords,
                    Bot.MeasureNodeSkipPathLengthMaxVisitedTiles);
            return nodeSkipPathResults.Count;
        }

        bool IsPitEntranceNode(NavMeshNode node)
        {
            if (!node.entranceName.IsSet())
            {
                return false;
            }

            return bot.world.entranceSystem.GetEntranceBySectionAndId(node.mapSectionName, node.entranceName).fall;
        }

        async ValueTask TryShortcutToDirectDestinationPathAsync()
        {
            if (IsFollowingDirectDestinationPath() || character.section != destinationSection)
            {
                return;
            }

            if (character.GetCenterPos().DistanceTo(destinationGridCoords.ToNavMeshNodeFdPoint()) > ShortcutMaxDistancePixels)
            {
                return;
            }

            int maxVisitedTiles = character.section.hasNonEntranceOrChestNavMeshNodes ? Bot.TryShortcutToDirectDestinationPathMaxVisitedTiles : Bot.TryShortcutToDirectDestinationPathMaxVisitedTiles * 2;
            GridCoords? reachableDestination = await bot.pathfinder.With(bot.world.pathfinderNoAllocObjectPool.BorrowPathfinderNoAllocCache()).FindNearestTileAsync(
                bot,
                "TryShortcutToDirectDestinationPath",
                bot.sectionName,
                character.baseLayer.tileGrid,
                bot.GetPathfindingGridCoords(character),
                DoesTileCoverDestination,
                maxVisitedTiles);

            if (reachableDestination == null)
            {
                if (maxVisitedTiles == int.MaxValue)
                {
                    bot.BotLog($"Could not shortcut to final destination after exhaustive pathfinding search in {destinationSection.name} {destinationGridCoords}.");
                }

                return;
            }

            // Character may have changed section (or already ended up following a direct path some other way)
            // while this was queued/running - don't apply a shortcut computed against a section we've since left.
            if (character.section != destinationSection || IsFollowingDirectDestinationPath())
            {
                return;
            }

            bot.BotLog($"Found shortcut to final destination");

            pathDatas.Clear();
            pathDatas.Add(new GridCoordsPathData(bot, null, destinationGridCoords, destinationSection.name));
            pathDataIndex = 0;
        }

        bool IsFollowingDirectDestinationPath()
        {
            return pathDatas.Count == 1 && pathDatas[0].destNode == null;
        }

        bool DoesTileCoverDestination(GridCoords coords)
        {
            return destinationGridCoords.i >= coords.i
                && destinationGridCoords.i <= coords.i + 1
                && destinationGridCoords.j >= coords.j
                && destinationGridCoords.j <= coords.j + 1;
        }
    }
}
