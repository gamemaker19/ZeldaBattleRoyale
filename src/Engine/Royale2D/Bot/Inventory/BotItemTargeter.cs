using Pathfinding;
using Shared;

namespace Royale2D
{
    // Responsible for locating applicable nearby items on the map and planning routes to them.
    public class BotItemTargeter
    {
        const int PickupScanValueMultiplier = 100;
        const int PickupRefreshDistanceThreshold = 16;

        // Matches the forward probe distance IdleState.GetPotentialAction() uses (character.directionComponent.ForwardFdVec(2))
        // to detect the field item's collision, so this reflects whether the pickup can actually trigger, not just whether the
        // adjacent tile is walkable.
        const int PickupProbeDistance = 2;

        readonly Bot bot;
        readonly NoAllocList<Collider> colliders = new();
        readonly NoAllocList<GridCoords> pickupPath = new();
        FdPoint savedTargetPos;
        WorldSection? savedTargetSection;
        GridCoords plannedEndCoords;

        public Actor target = null!;
        public MoveBN moveBN = null!;

        // Set only when the target had to be resolved around a wall/chest tile it's embedded in (see
        // TryResolveFieldItemEndCoords). CollectItemBN uses this to hold exactly the direction the pickup's
        // collision probe needs, instead of guessing from position deltas alone.
        public Direction? pickupApproachDirection;

        // The last replan found no path, but the item still has a spot to pick it up from. That can come down to where the bot
        // is rather than the item, so the item shouldn't be written off for it
        public bool replanFoundNoPath;

        Character character => bot.character;

        public BotItemTargeter(Bot bot)
        {
            this.bot = bot;
        }

        // A contester rules out pickups it's as close to as the bot is, so the bot never races or runs past them for one
        public async ValueTask<bool> InitTargetAsync(int minBaseScore = 1, Character? contester = null)
        {
            (Actor? pickup, MoveBN? pickupMoveBN, GridCoords endCoords, Direction? approachDirection) = await FindBestPickupAsync(minBaseScore, contester);
            if (pickup == null || pickupMoveBN == null)
            {
                return false;
            }

            target = pickup;
            moveBN = pickupMoveBN;
            plannedEndCoords = endCoords;
            pickupApproachDirection = approachDirection;
            SaveTargetState();
            return true;
        }

        // Targets this pickup rather than the best one in view, i.e. a placed field item the bot came for (see PlacedFieldItemBN)
        public async ValueTask<bool> InitGivenTargetAsync(Actor pickup)
        {
            if (!IsValidPickup(pickup)) return false;

            (MoveBN? pickupMoveBN, GridCoords endCoords, _, _, Direction? approachDirection) = await CreateMoveBNToPickupAsync(pickup, GetPickupDebugReason(pickup));
            if (pickupMoveBN == null) return false;

            target = pickup;
            moveBN = pickupMoveBN;
            plannedEndCoords = endCoords;
            pickupApproachDirection = approachDirection;
            SaveTargetState();
            return true;
        }

        public async ValueTask<bool> UpdateAndCheckIfValidAsync()
        {
            replanFoundNoPath = false;
            if (ShouldRecomputeMoveBNToTarget() && !await TryRecomputeMoveBNToTargetAsync())
            {
                return false;
            }

            return IsValid();
        }

        bool ShouldRecomputeMoveBNToTarget()
        {
            if (target.section != savedTargetSection)
            {
                return true;
            }

            // Field items sit still except when nudged, i.e. pushed apart from another item, and even a small nudge can put one out of
            // reach of the spot and approach direction planned for it
            if (target is FieldItem) return target.pos != savedTargetPos;
            return savedTargetPos.DistanceTo(target.pos) > PickupRefreshDistanceThreshold;
        }

        async ValueTask<bool> TryRecomputeMoveBNToTargetAsync()
        {
            if (!IsValid())
            {
                return false;
            }

            (GridCoords? endCoords, _, _, Direction? approachDirection, bool hasPickupSpot) = await FindTilePathToPickupAsync(target);
            if (endCoords == null)
            {
                replanFoundNoPath = hasPickupSpot;
                bot.BotLog($"{DescribePickup(target)} moved, and replanning found {(hasPickupSpot ? "no path to a pickup spot" : "no spot to pick it up from")}");
                return false;
            }

            // Most nudges are a pixel or two and come out to the same plan, so the walk underway carries on instead of restarting
            // and waiting on a new path
            if (!endCoords.Value.Equals(plannedEndCoords) || approachDirection != pickupApproachDirection)
            {
                bot.BotLog($"{DescribePickup(target)} moved, new plan: {DescribePlan(endCoords.Value, approachDirection)} (was {DescribePlan(plannedEndCoords, pickupApproachDirection)})");
                moveBN = new MoveBN(bot, destinationGridCoords: endCoords.Value, destinationSection: target.section, debugReason: GetPickupDebugReason(target));
            }
            else
            {
                bot.BotLog($"{DescribePickup(target)} moved, same plan");
            }

            plannedEndCoords = endCoords.Value;
            pickupApproachDirection = approachDirection;
            SaveTargetState();
            return true;
        }

        // For bot story logs
        public static string DescribePickup(Actor pickup)
        {
            string name = pickup is FieldItem fieldItem ? fieldItem.inventoryItem.itemType.ToString() : pickup.GetType().Name;
            return $"{name} at {pickup.pos.y.intVal / 8},{pickup.pos.x.intVal / 8}";
        }

        public string DescribePlan()
        {
            return DescribePlan(plannedEndCoords, pickupApproachDirection);
        }

        static string DescribePlan(GridCoords endCoords, Direction? approachDirection)
        {
            return $"stand at {endCoords}" + (approachDirection is Direction dir ? $" facing {dir}" : "");
        }

        void SaveTargetState()
        {
            savedTargetPos = target.pos;
            savedTargetSection = target.section;
        }

        async ValueTask<(Actor? pickup, MoveBN? moveBN, GridCoords endCoords, Direction? approachDirection)> FindBestPickupAsync(int minBaseScore, Character? contester)
        {
            Actor? pickup = null;
            MoveBN? pickupMoveBN = null;
            GridCoords pickupEndCoords = default;
            Direction? pickupApproachDir = null;

            IntRect scanRect = IntRect.CreateWHCentered(character.GetCenterPos().x.intVal, character.GetCenterPos().y.intVal, Game.ClassicScreenW, Game.ScreenH);
            int? bestScore = null;
            int bestPathDistance = 0;

            for (int actorIndex = 0; actorIndex < character.section.actors.Count; actorIndex++)
            {
                Actor candidate = character.section.actors[actorIndex];
                if (!IsValidPickup(candidate) || !IsInScanRect(candidate, scanRect))
                {
                    continue;
                }

                int baseScore = GetPickupBaseScore(candidate);
                if (baseScore < minBaseScore)
                {
                    continue;
                }

                // The path is never shorter than the straight line, so this skips the pathfind for ones the contester is already closer to
                int? contesterDistance = GetContesterDistance(contester, candidate);
                if (contesterDistance is int straightLineLimit && character.GetCenterPos().DistanceTo(candidate.pos).intVal > straightLineLimit)
                {
                    continue;
                }

                // NOTE: this call resolves endCoords/approachDirection for EVERY candidate evaluated here, not just
                // whichever one ends up winning -- keep those values scoped to this iteration (returned, not written
                // to a shared field) so a losing candidate's resolution can't leak into the actually chosen pickup.
                (MoveBN? candidateMoveBN, GridCoords candidateEndCoords, int pathDistance, int pathPixels, Direction? candidateApproachDir) = await CreateMoveBNToPickupAsync(candidate, GetPickupDebugReason(candidate));
                if (candidateMoveBN == null || (contesterDistance is int pathLimit && pathPixels > pathLimit))
                {
                    continue;
                }

                int score = (baseScore * PickupScanValueMultiplier) - pathDistance;
                if (bestScore == null || score > bestScore.Value)
                {
                    pickup = candidate;
                    pickupMoveBN = candidateMoveBN;
                    pickupEndCoords = candidateEndCoords;
                    pickupApproachDir = candidateApproachDir;
                    bestScore = score;
                    bestPathDistance = pathDistance;
                }
                else if (score == bestScore.Value && pathDistance < bestPathDistance)
                {
                    pickup = candidate;
                    pickupMoveBN = candidateMoveBN;
                    pickupEndCoords = candidateEndCoords;
                    pickupApproachDir = candidateApproachDir;
                    bestPathDistance = pathDistance;
                }
            }

            return (pickup, pickupMoveBN, pickupEndCoords, pickupApproachDir);
        }

        // In pixels. Straight line, so the contester's real path is at least this long
        static int? GetContesterDistance(Character? contester, Actor pickup)
        {
            if (contester == null || contester.section != pickup.section) return null;
            return contester.GetCenterPos().DistanceTo(pickup.pos).intVal;
        }

        async ValueTask<(MoveBN? moveBN, GridCoords endCoords, int pathDistance, int pathPixels, Direction? approachDirection)> CreateMoveBNToPickupAsync(Actor pickup, string debugReason)
        {
            (GridCoords? endCoords, int pathDistance, int pathPixels, Direction? approachDirection, _) = await FindTilePathToPickupAsync(pickup);
            if (endCoords == null)
            {
                return (null, default, 0, 0, null);
            }

            MoveBN pickupMoveBN = new MoveBN(bot, destinationGridCoords: endCoords.Value, destinationSection: pickup.section, debugReason: debugReason);
            return (pickupMoveBN, endCoords.Value, pathDistance, pathPixels, approachDirection);
        }

        string GetPickupDebugReason(Actor pickup)
        {
            if (pickup is FieldItem)
            {
                return "field item pickup";
            }

            if (pickup.GetComponent<CollectableComponent>() != null)
            {
                return "collectable pickup";
            }

            return "pickup";
        }

        // hasPickupSpot is false when the pickup is in a wall with nowhere to pick it up from, so no path could ever reach it
        async ValueTask<(GridCoords? endCoords, int pathDistance, int pathPixels, Direction? approachDirection, bool hasPickupSpot)> FindTilePathToPickupAsync(Actor pickup)
        {
            using var pickupPathContext = pickupPath.Use();
            List<GridCoords> pickupPathResults = pickupPathContext.list;
            if (pickup.section != character.section)
            {
                return (null, 0, 0, null, true);
            }

            GridCoords startCoords = bot.GetPathfindingGridCoords(character);
            GridCoords endCoords = GetPickupGridCoords(pickup);
            Direction? approachDirection = TryResolveFieldItemEndCoords(pickup, ref endCoords);
            bool hasPickupSpot = !IsCollisionTile(endCoords);
            if (approachDirection == null && hasPickupSpot) endCoords = GetWalkableFootprintOver(bot.pathfinder, character.baseLayer.tileGrid, endCoords) ?? endCoords;
            if (startCoords.Equals(endCoords))
            {
                return (endCoords, 0, 0, approachDirection, hasPickupSpot);
            }

            await bot.pathfinder.With(bot.world.pathfinderNoAllocObjectPool.BorrowPathfinderNoAllocCache()).FindBestPathAsync(bot, "TryFindTilePathToPickup", bot.sectionName, pickupPathResults, character.baseLayer.tileGrid, startCoords, endCoords, Bot.TryFindTilePathToPickupMaxVisitedTiles);
            return pickupPathResults.Count > 0 && pickupPathResults[^1].Equals(endCoords)
                ? (endCoords, pickupPathResults.Count, GetPathPixels(startCoords, pickupPathResults), approachDirection, hasPickupSpot)
                : (null, 0, 0, null, hasPickupSpot);
        }

        // Pathfinding coords are a 2x2 footprint's top left, so the footprint from the pickup's tile can run into a wall beside it, i.e. a
        // sword stuck in the ground next to a rock, even with the pickup's own tile open. Any of the four footprints over that tile still
        // puts the bot on the pickup. Null if none is walkable
        public static GridCoords? GetWalkableFootprintOver(TilePathfinder pathfinder, TileData[,] tileGrid, GridCoords tile)
        {
            for (int di = 0; di >= -1; di--)
            {
                for (int dj = 0; dj >= -1; dj--)
                {
                    GridCoords coords = new(tile.i + di, tile.j + dj);
                    if (pathfinder.IsWalkable(tileGrid, coords)) return coords;
                }
            }
            return null;
        }

        // Steps can be diagonal or ledge jumps that cover several tiles, so the step count alone undercounts the walk
        static int GetPathPixels(GridCoords startCoords, List<GridCoords> path)
        {
            double tiles = 0;
            GridCoords prev = startCoords;
            foreach (GridCoords coords in path)
            {
                int di = coords.i - prev.i;
                int dj = coords.j - prev.j;
                tiles += Math.Sqrt(di * di + dj * dj);
                prev = coords;
            }
            return (int)Math.Ceiling(tiles * 8);
        }

        Direction? TryResolveFieldItemEndCoords(Actor pickup, ref GridCoords endCoords)
        {
            if (pickup is not FieldItem fieldItem || !IsCollisionTile(endCoords))
            {
                return null;
            }

            IntRect pickupRect = fieldItem.colliderComponent.GetColliderBoundingRect();
            int rightX = pickupRect.x2 - 1;
            int midX = (pickupRect.x1 + rightX) / 2;
            int bottomY = pickupRect.y2 - 1;
            int midY = (pickupRect.y1 + bottomY) / 2;

            FdPoint playerPos = character.GetCenterPos();

            // Candidate coords are where the character's wall collider's top left corner would be (see Character.GetDropLandingPos), so the
            // collider extends down and right from them. Standing above or left of the item, back off by the collider's size, or the
            // collider would always overlap the wall the item is in
            IntRect wallRect = character.colliderComponent.GetWallColliderBoundingRect();
            int wallW = wallRect.x2 - wallRect.x1;
            int wallH = wallRect.y2 - wallRect.y1;

            for (int i = 0; i < 8; i++)
            {
                bool foundCandidate = false;
                long bestSqeuDistance = 0;
                GridCoords bestCoords = endCoords;
                Direction bestDir = Direction.Down;

                // Direction is which way the character would have to face, standing on that side of the item, to reach it.
                TryConsiderFieldItemEndCoordsCandidate(midX, pickupRect.y1 - wallH - i, Direction.Down, pickupRect, fieldItem.pos, playerPos, ref foundCandidate, ref bestSqeuDistance, ref bestCoords, ref bestDir);
                TryConsiderFieldItemEndCoordsCandidate(pickupRect.x1 - wallW - i, midY, Direction.Right, pickupRect, fieldItem.pos, playerPos, ref foundCandidate, ref bestSqeuDistance, ref bestCoords, ref bestDir);
                TryConsiderFieldItemEndCoordsCandidate(rightX + i, midY, Direction.Left, pickupRect, fieldItem.pos, playerPos, ref foundCandidate, ref bestSqeuDistance, ref bestCoords, ref bestDir);
                TryConsiderFieldItemEndCoordsCandidate(midX, bottomY + i, Direction.Up, pickupRect, fieldItem.pos, playerPos, ref foundCandidate, ref bestSqeuDistance, ref bestCoords, ref bestDir);

                if (foundCandidate)
                {
                    endCoords = bestCoords;
                    return bestDir;
                }
            }

            // No reachable candidate found anywhere around the item (it's embedded too deep in the wall to ever
            // actually trigger the pickup collision) -- leave endCoords pointing at the original collision tile so
            // pathfinding to it fails and this item gets excluded as a pickup target instead of the bot walking up
            // to it and getting stuck.
            return null;
        }

        void TryConsiderFieldItemEndCoordsCandidate(
            int x,
            int y,
            Direction approachDir,
            IntRect pickupRect,
            FdPoint itemPos,
            FdPoint playerPos,
            ref bool foundCandidate,
            ref long bestSqeuDistance,
            ref GridCoords bestCoords,
            ref Direction bestDir)
        {
            GridCoords candidateCoords = WorldPointToGridCoords(x, y);
            if (!bot.pathfinder.IsWalkable(character.baseLayer.tileGrid, candidateCoords))
            {
                return;
            }

            FdPoint standPos = character.GetDropLandingPos(candidateCoords.i, candidateCoords.j);
            if (!CanCollectFieldItemFrom(standPos, approachDir, pickupRect, itemPos))
            {
                return;
            }

            long sqeuDistance = GetSqeuDistanceToPlayer(x, y, playerPos);
            if (!foundCandidate || sqeuDistance < bestSqeuDistance)
            {
                foundCandidate = true;
                bestSqeuDistance = sqeuDistance;
                bestCoords = candidateCoords;
                bestDir = approachDir;
            }
        }

        // Simulates whether standing at standPos and facing approachDir would actually let CollectFieldItemPA
        // trigger, mirroring both gates IdleState.GetPotentialAction()/CollectFieldItemPA.GetPriority apply: the
        // character's wall collider probe must physically reach the item's collider, AND the character must be
        // facing/aligned closely enough per Character.IsFacingAndCloseToPos. Missing either one (e.g. the collider
        // is large enough to reach the item, but the facing/alignment gate isn't satisfiable) means the pickup can
        // never actually trigger, so this position doesn't count as reachable.
        bool CanCollectFieldItemFrom(FdPoint standPos, Direction approachDir, IntRect itemColliderRect, FdPoint itemPos)
        {
            IntRect wallRectAtCurrentPos = character.colliderComponent.GetWallColliderBoundingRect();
            // Shifted by whole pixel positions, since the current rect is already truncated from character.pos. Truncating the fractional
            // offset instead would put it a pixel short whenever the bot isn't on a whole pixel
            IntRect wallRectAtStandPos = wallRectAtCurrentPos.Clone(standPos.x.intVal - character.pos.x.intVal, standPos.y.intVal - character.pos.y.intVal);

            FdPoint probeVec = Helpers.DirToFdVec(approachDir) * PickupProbeDistance;
            IntRect probedRect = wallRectAtStandPos.Clone(probeVec.x.intVal, probeVec.y.intVal);

            if (!probedRect.Overlaps(itemColliderRect))
            {
                return false;
            }

            return IsFacingAndCloseToPos(standPos, approachDir, itemPos, CollectFieldItemPA.PickupFacingTolerance, CollectFieldItemPA.PickupFacingTolerance, CollectFieldItemPA.PickupBehindLeeway);
        }

        // Mirrors Character.IsFacingAndCloseToPos, but for a hypothetical (not-yet-reached) position/facing.
        static bool IsFacingAndCloseToPos(FdPoint standPos, Direction approachDir, FdPoint itemPos, int pixelWidth, int pixelHeight, int behindLeeway)
        {
            if (approachDir == Direction.Up || approachDir == Direction.Down)
            {
                int distFromCenter = Math.Abs((itemPos.x - standPos.x).intVal);
                if (distFromCenter > pixelWidth / 2) return false;
                return approachDir == Direction.Up ? itemPos.y <= standPos.y + behindLeeway : itemPos.y >= standPos.y - behindLeeway;
            }
            else
            {
                int distFromCenter = Math.Abs((itemPos.y - standPos.y).intVal);
                if (distFromCenter > pixelHeight / 2) return false;
                return approachDir == Direction.Left ? itemPos.x <= standPos.x + behindLeeway : itemPos.x >= standPos.x - behindLeeway;
            }
        }

        long GetSqeuDistanceToPlayer(int x, int y, FdPoint playerPos)
        {
            long deltaX = playerPos.x.intVal - x;
            long deltaY = playerPos.y.intVal - y;
            return (deltaX * deltaX) + (deltaY * deltaY);
        }

        bool IsCollisionTile(GridCoords coords)
        {
            TileInstance? tileInstance = character.baseLayer.GetTileInstance(coords.i, coords.j);
            return tileInstance?.collider != null;
        }

        bool IsNonCollisionTile(GridCoords coords)
        {
            TileInstance? tileInstance = character.baseLayer.GetTileInstance(coords.i, coords.j);
            return tileInstance != null && tileInstance.Value.collider == null;
        }

        public bool IsValid()
        {
            return IsValidPickup(target);
        }

        bool IsValidPickup(Actor pickup)
        {
            if (pickup.isDestroyed || pickup == character || pickup.section != character.section)
            {
                return false;
            }

            if (!bot.IsPointOfInterestSafe(pickup.section, GetPickupGridCoords(pickup)))
            {
                return false;
            }

            if (pickup.GetComponent<CollectableComponent>() is CollectableComponent collectableComponent)
            {
                return collectableComponent.CanCollect() && character.CanCollect(collectableComponent) && !bot.unreachableCollectables.Contains(pickup)
                    && !(pickup is Collectable collectable && collectable.IsRecentTossBotsLeave(character));
            }

            if (pickup is FieldItem fieldItem)
            {
                if (bot.unpickupableFieldItems.Contains(fieldItem))
                {
                    return false;
                }

                if (fieldItem.IsRecentTossBotsLeave(character))
                {
                    return false;
                }

                return fieldItem.zComponent.HasLanded() && CanCollectInventoryItem(fieldItem.inventoryItem);
            }

            return false;
        }

        bool IsInScanRect(Actor pickup, IntRect scanRect)
        {
            using var collidersContext = colliders.Use();
            List<Collider> collidersResults = collidersContext.list;
            if (pickup.GetComponent<ColliderComponent>() is ColliderComponent colliderComponent)
            {
                colliderComponent.GetAllColliders(collidersResults);
                if (collidersResults.Count > 0)
                {
                    return scanRect.Overlaps(colliderComponent.GetColliderBoundingRect());
                }
            }

            FdPoint pos = pickup.GetRenderPos();
            return scanRect.ContainsPoint(new IntPoint(pos.x.intVal, pos.y.intVal));
        }

        int GetPickupBaseScore(Actor pickup)
        {
            if (pickup.GetComponent<CollectableComponent>() is CollectableComponent collectableComponent)
            {
                return GetCollectableScore(collectableComponent);
            }

            if (pickup is FieldItem fieldItem)
            {
                return GetFieldItemScore(fieldItem);
            }

            return 0;
        }

        int GetCollectableScore(CollectableComponent collectableComponent)
        {
            int score = 0;

            if (collectableComponent.healthGain != 0 && !character.health.IsMax())
            {
                score += collectableComponent.healthGain < 0
                    ? 120
                    : 50 + collectableComponent.healthGain + (character.health.maxValue - character.health.value);
            }

            if (collectableComponent.magicGain != 0 && !character.magic.IsMax())
            {
                score += collectableComponent.magicGain < 0
                    ? 90
                    : 30 + collectableComponent.magicGain + (character.magic.maxValue - character.magic.value);
            }

            if (collectableComponent.arrowGain > 0 && !character.arrows.IsMax())
            {
                score += 20 + collectableComponent.arrowGain;
                if (character.inventory.HasBow())
                {
                    score += 20;
                }
            }

            if (collectableComponent.rupeeGain > 0 && !character.rupees.IsMax())
            {
                score += 10 + Math.Min(collectableComponent.rupeeGain, 50);
            }

            return score;
        }

        int GetFieldItemScore(FieldItem fieldItem)
        {
            if (!CanCollectInventoryItem(fieldItem.inventoryItem))
            {
                return 0;
            }

            return bot.inventoryManager.GetPickupScore(fieldItem.inventoryItem);
        }

        bool CanCollectInventoryItem(InventoryItem inventoryItem)
        {
            return bot.inventoryManager.CanCollect(inventoryItem);
        }

        public GridCoords GetPickupGridCoords(Actor pickup)
        {
            FdPoint pos = pickup.GetRenderPos();
            return WorldPointToGridCoords(pos.x.intVal, pos.y.intVal);
        }

        GridCoords WorldPointToGridCoords(int x, int y)
        {
            return new GridCoords(y / 8, x / 8);
        }
    }
}
