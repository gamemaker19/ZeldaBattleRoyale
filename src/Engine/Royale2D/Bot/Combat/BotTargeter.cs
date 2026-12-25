using Pathfinding;
using Shared;

namespace Royale2D
{
    // Responsible for finding nearby applicable enemy targets and routes to them. Combat paths stay on land, so a swimmer is only fought
    // with a weapon that reaches from the shore, from the land nearest it
    public class BotTargeter
    {
        const int TargetRefreshDistanceThreshold = 16;
        // Swimmers that combat goes after are near enough to shoot, so the shore is close
        const int ShoreSearchMaxVisitedTiles = 512;
        // From the shore spot to the swimmer, about a sword swing's reach
        const int SwimmerMeleeReachPixels = 24;
        static readonly Direction[] BedApproachDirs = [Direction.Left, Direction.Right, Direction.Down, Direction.Up];

        readonly Bot bot;
        readonly NoAllocList<GridCoords> targetPath = new();
        readonly NoAllocList<NavMeshNode> nodePath = new();
        readonly NoAllocList<BotWeaponSlot> weaponSlots = new(6);
        readonly Func<GridCoords, bool> isShoreTileFunc;
        FdPoint savedTargetPos;
        WorldSection? savedTargetSection;

        public Character target = null!;
        public MoveBN moveBN = null!;

        Character character => bot.character;
        World world => bot.world;

        public BotTargeter(Bot bot)
        {
            this.bot = bot;
            isShoreTileFunc = coords => bot.pathfinder.IsWalkable(bot.character.baseLayer.tileGrid, coords);
        }

        public async ValueTask<bool> InitTargetAsync()
        {
            Character? foundTarget = await FindEnemyTargetWhenNoTargetAsync();
            if (foundTarget == null) return false;

            target = foundTarget;
            return await TryRecomputeMoveBNToTargetAsync();
        }

        async ValueTask<Character?> FindEnemyTargetWhenNoTargetAsync()
        {
            FdPoint centerPos = character.GetCenterPos();
            IntRect targetScanRect = IntRect.CreateWHCentered(centerPos.x.intVal, centerPos.y.intVal, Game.ClassicScreenW, Game.ScreenH);
            Character? closestTarget = null;
            int? closestDistance = null;
            bool closestIsLegendary = false;

            // Given up on only while it stays out of walking reach
            if (bot.givenUpUnwalkableTarget != null && !IsUnwalkable(bot.givenUpUnwalkableTarget)) bot.givenUpUnwalkableTarget = null;

            foreach (Character candidate in world.characters)
            {
                if (candidate.section != character.section || !CouldOverlapScanRect(candidate, targetScanRect))
                {
                    continue;
                }

                // Legendary item holders override closer targets, so once one is found, only other holders are worth pathing to
                // Checked per candidate, since pathfinding to earlier ones can take frames and holders change
                bool isLegendary = IsLegendaryTarget(world, candidate);
                if (closestIsLegendary && !isLegendary)
                {
                    continue;
                }

                if (!IsValidEnemyTarget(bot, candidate, allowNoticedBushHopper: true) || !CanFightIfUnwalkable(candidate))
                {
                    continue;
                }

                if (!bot.IsPointOfInterestSafe(candidate.section, candidate.GetGridCoords()))
                {
                    continue;
                }

                if (!targetScanRect.Overlaps(candidate.colliderComponent.GetColliderBoundingRect()))
                {
                    continue;
                }

                int? pathLength = await FindTilePathLengthToTargetAsync(candidate);
                // A target only reachable by a long detour would be dropped as too far partway along it, and picked again once the bot
                // wandered back, over and over. A straight line is never longer than the path, so one within reach stays within it
                if (pathLength is int distance && distance <= MaxTargetDistance)
                {
                    if (closestDistance == null || (isLegendary && !closestIsLegendary) || distance < closestDistance.Value)
                    {
                        closestTarget = candidate;
                        closestDistance = distance;
                        closestIsLegendary = isLegendary;
                    }
                }
            }

            return closestTarget;
        }

        // Bots gang up on holders shown on the minimap, so not randomized master swords, and on whoever is pulling the master sword or
        // breaking open a crystal. Spawn item triforces are left out since several players can start with one
        public static bool IsLegendaryTarget(World world, Character candidate)
        {
            return candidate == world.masterSwordTracker.GetMinimapShownHolder() || world.triforceTracker.IsFoundOnMapHolder(candidate)
                || candidate == world.masterSwordPedestal?.puller || candidate.charState is CrystalBreakState;
        }

        // Farther than any character's colliders reach from its pos, past the sprite offset and the biggest hitboxes
        const int MaxColliderReachFromPos = 96;

        // A cheap pre-check for the exact collider bounds test below, which rebuilds the candidate's whole collider list. Every bot scans every
        // character, so with many bots this skips most of that work. Colliders can be shifted up by the candidate's height, i.e. mid ledge jump
        static bool CouldOverlapScanRect(Character candidate, IntRect scanRect)
        {
            int x = candidate.pos.x.intVal;
            int groundY = candidate.pos.y.intVal;
            int raisedY = groundY - candidate.zComponent.z.intVal;
            return x + MaxColliderReachFromPos >= scanRect.x1 && x - MaxColliderReachFromPos <= scanRect.x2
                && Math.Max(groundY, raisedY) + MaxColliderReachFromPos >= scanRect.y1 && Math.Min(groundY, raisedY) - MaxColliderReachFromPos <= scanRect.y2;
        }

        public static bool IsValidEnemyTarget(Bot bot, Character candidate, bool allowNoticedBushHopper = false)
        {
            Character character = bot.character;
            return candidate != character && candidate.IsAlive() && !candidate.IsRespawning() && !character.IsAlliedWith(candidate) && candidate.bryanaRing == null && !candidate.magicCapeOn
                && (!candidate.IsHiddenInBush() || allowNoticedBushHopper && IsNoticedBushHopper(candidate)) && CanAttackIfFrozen(bot, candidate);
        }

        // Longer than the combat scan cooldown, so a bot that's free to scan always gets a look at the hop
        const int BushHopNoticeFrames = 30;

        // Hopping between bushes rustles them, giving away who's inside. Hiding in place stays unnoticed
        static bool IsNoticedBushHopper(Character candidate)
        {
            return candidate.charState is BushHideState { hoppedIn: true } hiding && hiding.time < BushHopNoticeFrames;
        }

        static bool CanAttackIfFrozen(Bot bot, Character candidate)
        {
            return candidate.charState is not FrozenState || bot.inventoryManager.CanAttackFrozen(candidate);
        }

        async ValueTask<int?> FindTilePathLengthToTargetAsync(Character target)
        {
            using var targetPathContext = targetPath.Use();
            List<GridCoords> targetPathResults = targetPathContext.list;
            if (target.section != character.section)
            {
                return null;
            }

            GridCoords startCoords = bot.GetPathfindingGridCoords(character);
            if (await GetApproachCoordsAsync(target) is not GridCoords endCoords) return null;
            await bot.pathfinder.With(bot.world.pathfinderNoAllocObjectPool.BorrowPathfinderNoAllocCache()).FindBestPathAsync(bot, "TryFindTilePathToTarget", bot.sectionName, targetPathResults, character.baseLayer.tileGrid, startCoords, endCoords, Bot.TryFindTilePathToTargetMaxVisitedTiles);
            return targetPathResults.Count > 0 && targetPathResults[^1].Equals(endCoords) ? GetPathPixelLength(startCoords, targetPathResults) : null;
        }

        // 8 pixels per straight step and about 8√2 per diagonal one
        static int GetPathPixelLength(GridCoords startCoords, List<GridCoords> path)
        {
            int tenthsOfPixels = 0;
            GridCoords previous = startCoords;
            foreach (GridCoords coords in path)
            {
                bool diagonal = coords.i != previous.i && coords.j != previous.j;
                tenthsOfPixels += diagonal ? 113 : 80;
                previous = coords;
            }
            return tenthsOfPixels / 10;
        }

        // The target itself, for a target in a bed the closest open spot beside it, or for a swimmer the nearest land the bot can stand on, which is in the target's section. Null if the swimmer
        // is out of reach: no shore nearby, or only melee weapons and the swimmer too far out for them
        async ValueTask<GridCoords?> GetApproachCoordsAsync(Character target)
        {
            if (target.GetBed() is TileClumpInstance bed) return GetBedApproachCoords(target, bed);
            GridCoords targetCoords = bot.GetPathfindingGridCoords(target);
            if (!IsSwimming(target)) return targetCoords;
            if (target.section != character.section) return null;

            GridCoords? shoreCoords = await bot.shoreSearchPathfinder.With(world.pathfinderNoAllocObjectPool.BorrowPathfinderNoAllocCache()).FindNearestTileAsync(
                bot, "FindShoreNearSwimmer", bot.sectionName, character.baseLayer.tileGrid, targetCoords, isShoreTileFunc, ShoreSearchMaxVisitedTiles);
            if (shoreCoords is not GridCoords shore) return null;
            if (!HasShoreReachWeapon() && shore.ToNavMeshNodeFdPoint().DistanceTo(targetCoords.ToNavMeshNodeFdPoint()) > SwimmerMeleeReachPixels) return null;
            return shore;
        }

        // The bed's edges wall its middle in, so there's no walking to the target. Beside the bed is still in sword reach of them
        GridCoords? GetBedApproachCoords(Character target, TileClumpInstance bed)
        {
            GridCoords botCoords = character.GetGridCoords();
            GridCoords? closest = null;
            int closestDistance = int.MaxValue;
            foreach (Direction dir in BedApproachDirs)
            {
                GridCoords coords = BushHideState.GetExitTopLeft(bed, dir);
                int distance = Math.Abs(coords.i - botCoords.i) + Math.Abs(coords.j - botCoords.j);
                if (distance < closestDistance && BushHideState.IsExitOpen(target.baseLayer, coords))
                {
                    closest = coords;
                    closestDistance = distance;
                }
            }
            return closest;
        }

        async ValueTask<bool> TryFindNodePathToTargetAsync(Character target, GridCoords approachCoords, List<NavMeshNode> path)
        {
            path.Clear();
            NavMeshNode? startNode = await bot.FindClosestNodeToCharacterAsync();
            NavMeshNode? endNode = await target.baseLayer.FindClosestNodeAsync(
                bot,
                bot.pathfinder,
                "TryFindNodePathToTarget",
                approachCoords,
                Bot.TryFindNodePathToTargetMaxVisitedTiles
            );
            if (startNode == null || endNode == null)
            {
                return false;
            }

            await new NodePathfinder(bot.world.pathfinderNoAllocObjectPool.BorrowNodePathfinderNoAllocCache()).FindBestPathAsync(bot, "TryFindNodePathToTarget", path, startNode, endNode, bot.GetPathfindingCostToNode, isLinkPathable: bot.IsNavMeshLinkWalkable);
            return path.Count > 0;
        }

        // Why the last UpdateAndCheckIfValidAsync failed, for the bot story. Only it writes this, so other validity checks can't overwrite it
        public string? invalidReason;

        public async ValueTask<bool> UpdateAndCheckIfValidAsync()
        {
            if (ShouldRecomputeMoveBNToTarget() && !await TryRecomputeMoveBNToTargetAsync())
            {
                invalidReason = "no path to them after they moved";
                return false;
            }

            invalidReason = GetInvalidReason();
            return invalidReason == null;
        }

        bool ShouldRecomputeMoveBNToTarget()
        {
            // An aborted move gives no more inputs, so the bot would stand still until the target happened to move far enough
            if (target.section != savedTargetSection || moveBN?.status == BehaviorStatus.Aborted)
            {
                return true;
            }

            return savedTargetPos.DistanceTo(target.GetCenterPos()) > TargetRefreshDistanceThreshold;
        }

        async ValueTask<bool> TryRecomputeMoveBNToTargetAsync()
        {
            using var pathContext = nodePath.Use();
            List<NavMeshNode> path = pathContext.list;
            if (await GetApproachCoordsAsync(target) is GridCoords approachCoords && await TryFindNodePathToTargetAsync(target, approachCoords, path))
            {
                moveBN = new MoveBN(
                    bot,
                    path,
                    destinationGridCoords: approachCoords,
                    destinationSection: target.section,
                    debugReason: "combat target");
                SaveTargetState();
                return true;
            }

            return false;
        }

        void SaveTargetState()
        {
            savedTargetPos = target.GetCenterPos();
            savedTargetSection = target.section;
        }

        public bool IsValid()
        {
            return GetInvalidReason() == null;
        }

        public const string DeadReason = "dead";

        // Unlike new targets, a target that hides in a bush is kept, and CombatBN digs them out
        public string? GetInvalidReason()
        {
            if (!target.IsAlive() || target.IsRespawning()) return DeadReason;
            if (target.bryanaRing != null) return "protected by the Cane of Byrna";
            if (target.magicCapeOn) return "cloaked by the Magic Cape";
            if (!CanFightIfUnwalkable(target)) return "out of reach (swimming or in bed)";
            if (!CanAttackIfFrozen(bot, target)) return "frozen, and no weapon that can hit them";
            if (IsTargetTooFar(target)) return "too far";
            if (!bot.IsPointOfInterestSafe(target.section, target.GetGridCoords())) return "in danger (i.e. the storm)";
            return null;
        }

        // Including frozen, stunned or spinning on the water, which is just as far from the shore
        public static bool IsSwimming(Character candidate)
        {
            return candidate.charState is SwimState or WhirlpoolState or FrozenState { inWater: true } or StunState { inWater: true };
        }

        // Can't be walked up to, only attacked from the nearest spot the bot can stand on
        public static bool IsUnwalkable(Character candidate)
        {
            return IsSwimming(candidate) || candidate.GetBed() != null;
        }

        // Whether there's reach is up to GetApproachCoordsAsync, which needs somewhere to stand
        bool CanFightIfUnwalkable(Character candidate)
        {
            return !IsUnwalkable(candidate) || candidate != bot.givenUpUnwalkableTarget;
        }

        // Anything ranged, a stun or a medallion. Melee ones only reach a swimmer close to the shore. Aiming tries melee first either way,
        // so a swimmer in sword reach still gets swung at
        bool HasShoreReachWeapon()
        {
            using var slotsContext = weaponSlots.Use();
            List<BotWeaponSlot> slots = slotsContext.list;
            bot.inventoryManager.FillUsableWeapons(slots);
            foreach (BotWeaponSlot slot in slots)
            {
                if (slot.weapon.role is BotWeaponRole.Ranged or BotWeaponRole.Stun) return true;
            }
            return false;
        }

        const int MaxTargetDistance = Game.ClassicScreenW * 5 / 4;

        bool IsTargetTooFar(Character currentTarget)
        {
            return currentTarget.section == character.section && currentTarget.GetCenterPos().DistanceTo(character.GetCenterPos()) > MaxTargetDistance;
        }
    }
}
