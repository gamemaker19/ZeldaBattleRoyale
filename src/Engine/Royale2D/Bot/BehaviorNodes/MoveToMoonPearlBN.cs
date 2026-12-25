using Pathfinding;
using Shared;

namespace Royale2D
{
    // A moon pearl on the ground, or a spot one is about to drop on
    public readonly struct MoonPearlTarget
    {
        public readonly FieldItem? pearl;
        public readonly WorldSectionLayer layer;
        public readonly GridCoords coords;
        // For a pending drop, the spawner's drop it belongs to and how long until it lands
        public readonly int dropIndex;
        public readonly int framesUntilDrop;

        MoonPearlTarget(FieldItem? pearl, WorldSectionLayer layer, GridCoords coords, int dropIndex, int framesUntilDrop)
        {
            this.pearl = pearl;
            this.layer = layer;
            this.coords = coords;
            this.dropIndex = dropIndex;
            this.framesUntilDrop = framesUntilDrop;
        }

        // Not the render pos, which is way up in the air while a dropped pearl falls
        public static MoonPearlTarget ForPearl(FieldItem pearl)
        {
            FdPoint pos = pearl.pos;
            return new MoonPearlTarget(pearl, pearl.baseLayer, new GridCoords(pos.y.intVal / 8, pos.x.intVal / 8), 0, 0);
        }

        public static MoonPearlTarget ForDrop(WorldSection section, GridCoords coords, int dropIndex, int framesUntilDrop)
        {
            return new MoonPearlTarget(null, section.baseLayer, coords, dropIndex, framesUntilDrop);
        }

        public WorldSection section => layer.section;

        public bool IsSameAs(MoonPearlTarget other)
        {
            if (pearl != null || other.pearl != null) return pearl == other.pearl;
            return dropIndex == other.dropIndex && layer == other.layer && coords.Equals(other.coords);
        }
    }

    // Moon pearl mode's stand-in for MoveToStormCenterBN, since there's no safe zone: heads for a moon pearl and picks it up.
    // Smart bots weigh every pearl on the ground and every pending drop by how much pearl would be left when they get there,
    // and keep re-weighing on the way. Dumb bots just head for the closest pearl on the ground
    public class MoveToMoonPearlBNEligibility
    {
        const int RetargetFrames = 120;
        // How much more pearl a new target must be worth on arrival, so bots don't flip flop between similar ones
        const int RetargetMarginFrames = 10 * 60;

        readonly Bot bot;
        readonly NoAllocList<NavMeshNode> nodePath = new();
        readonly NoAllocList<MoonPearlTarget> candidates = new();
        public int checkFrames = 15;
        readonly BotCooldown checkCooldown;
        readonly BotCooldown retargetCooldown;

        Character character => bot.character;
        World world => bot.world;

        public MoveToMoonPearlBNEligibility(Bot bot)
        {
            this.bot = bot;
            checkCooldown = new BotCooldown(bot, checkFrames);
            retargetCooldown = new BotCooldown(bot, RetargetFrames);
        }

        public async ValueTask<MoveToMoonPearlBN?> GetEligibleBehaviorAsync()
        {
            if (!world.IsMoonPearlMode() || !character.battleBusData.dropped)
            {
                return null;
            }

            MoveToMoonPearlBN? current = bot.behaviorNode as MoveToMoonPearlBN;
            if (current != null)
            {
                if (!bot.isSmart || !retargetCooldown.IsReady())
                {
                    return current;
                }
            }
            else if (!checkCooldown.IsReady())
            {
                return null;
            }

            if (!CanCollectPearl()) bot.BotLog($"MoveToMoonPearlBN: no room for a moon pearl");
            MoveToMoonPearlBN? best = CanCollectPearl() ? (bot.isSmart ? await FindBestTargetAsync(current) : await CreateClosestPearlBNAsync()) : null;
            retargetCooldown.MarkChecked();
            if (best == null)
            {
                checkCooldown.MarkChecked();
            }
            return best;
        }

        // The current one is kept unless another target beats it by RetargetMarginFrames
        async ValueTask<MoveToMoonPearlBN?> FindBestTargetAsync(MoveToMoonPearlBN? current)
        {
            using var candidatesContext = candidates.Use();
            List<MoonPearlTarget> candidateList = candidatesContext.list;
            // Returning null rather than the current one would let ChestBN and the like preempt it
            AddCandidates(candidateList);
            if (candidateList.Count == 0)
            {
                bot.BotLog($"MoveToMoonPearlBN: no candidates, {world.moonPearlTracker.fieldItems.Count} pearls on the ground ({bot.unpickupableFieldItems.Count} items marked unpickupable), next drops shown={world.moonPearlSpawner?.AreNextDropsShown()}");
                return current;
            }

            NavMeshNode? startNode = await bot.FindClosestNodeToCharacterAsync();
            if (startNode == null)
            {
                bot.BotLog($"MoveToMoonPearlBN: no nav mesh node near the bot at {character.section.name} {bot.GetPathfindingGridCoords(character)}");
                return current;
            }

            int heldFrames = GetHeldPearlFrames();
            MoveBN? bestMoveBN = null;
            MoonPearlTarget bestTarget = default;
            int bestScore = 0;
            bool bestSurvivable = false;
            int? currentScore = null;
            bool currentSurvivable = false;
            foreach (MoonPearlTarget candidate in candidateList)
            {
                (MoveBN? moveBN, int pathPixels) = await CreateMoveBNAsync(startNode, candidate);
                if (moveBN == null)
                {
                    if (candidate.pearl != null) bot.SkipMoonPearl(candidate.pearl);
                    continue;
                }

                int score = GetScore(candidate, pathPixels, heldFrames);
                bool survivable = IsSurvivable(candidate, pathPixels, heldFrames);
                if (current != null && current.target.IsSameAs(candidate))
                {
                    currentScore = score;
                    currentSurvivable = survivable;
                }
                if (score > 0 && (bestMoveBN == null || (survivable != bestSurvivable ? survivable : score > bestScore)))
                {
                    bestMoveBN = moveBN;
                    bestTarget = candidate;
                    bestScore = score;
                    bestSurvivable = survivable;
                }
            }

            bool currentIsAsSafe = currentSurvivable || !bestSurvivable;
            if (current != null && (bestMoveBN == null || bestTarget.IsSameAs(current.target) || (currentSurvivable && !bestSurvivable)
                || (currentScore != null && currentIsAsSafe && bestScore < currentScore.Value + RetargetMarginFrames)))
            {
                return current;
            }
            if (bestMoveBN == null)
            {
                bot.BotLog($"MoveToMoonPearlBN: none of {candidateList.Count} candidates reachable with a score above 0, held pearl frames={heldFrames}");
                return null;
            }

            bot.BotLog($"MoveToMoonPearlBN targeting {(bestTarget.pearl != null ? "pearl" : "drop")} at {bestTarget.section.name} {bestTarget.coords}, score={bestScore}, " +
                $"{(bestSurvivable ? "picked up before its own pearl runs out" : "no target can be picked up before its own pearl runs out")}");
            return new MoveToMoonPearlBN(bot, bestTarget, bestMoveBN);
        }

        void AddCandidates(List<MoonPearlTarget> candidateList)
        {
            foreach (FieldItem fieldItem in world.moonPearlTracker.fieldItems)
            {
                if (!fieldItem.isDestroyed && !bot.unpickupableFieldItems.Contains(fieldItem) && !bot.IsMoonPearlSkipped(fieldItem))
                {
                    candidateList.Add(MoonPearlTarget.ForPearl(fieldItem));
                }
            }

            // Only once they show on the minimap, same as a player would know
            MoonPearlSpawner? spawner = world.moonPearlSpawner;
            if (spawner != null && spawner.AreNextDropsShown())
            {
                foreach (GridCoords mainCoords in spawner.nextDropCoords)
                {
                    (WorldSection section, GridCoords sectionCoords) = spawner.GetSectionAndCoords(mainCoords);
                    candidateList.Add(MoonPearlTarget.ForDrop(section, sectionCoords, spawner.dropIndex, spawner.framesUntilDrop));
                }
            }
        }

        // Frames of protection the target would add. Pearls on the ground drain the whole time, pending drops only once they land.
        // The bot waits by a pearl until it fits with its own under max (see IsOptimalPickupTime), both draining meanwhile, so half
        // of any overflow is lost. Getting there after the bot's own pearl runs out costs it storm damage, so that counts double.
        // Waiting on a drop costs the wait too, which the bot could spend getting a pearl already down and still make the drop after.
        // Otherwise the next drop, with room freed up by draining during the wait, beats a pearl at the bot's feet
        int GetScore(MoonPearlTarget target, int pathPixels, int heldFrames)
        {
            int travelFrames = GetTravelFrames(pathPixels);
            int pickupFrame = GetPickupFrame(target, travelFrames);
            int pearlFrames = target.pearl != null
                ? (target.pearl.inventoryItem.quantity * Inventory.MoonPearlFramesPerQuantity) - travelFrames
                : (MoonPearlSpawner.DroppedPearlSeconds * Inventory.MoonPearlFramesPerQuantity) - (pickupFrame - target.framesUntilDrop);
            int heldAtPickupFrames = Math.Max(0, heldFrames - pickupFrame);
            int maxFrames = character.inventory.GetMaxQuantity(ItemType.moonPearl) * Inventory.MoonPearlFramesPerQuantity;
            int overflowFrames = Math.Max(0, heldAtPickupFrames + pearlFrames - maxFrames);
            int waitFrames = pickupFrame - travelFrames;
            return pearlFrames - (overflowFrames / 2) - waitFrames - Math.Max(0, travelFrames - heldFrames);
        }

        int GetTravelFrames(int pathPixels) => (Fd.New(pathPixels) / character.speed).intVal;

        static int GetPickupFrame(MoonPearlTarget target, int travelFrames)
        {
            return target.pearl != null ? travelFrames : Math.Max(travelFrames, target.framesUntilDrop);
        }

        // Picked up before the bot's own pearl runs out. Once it's out the storm kills within a few seconds, and GetScore only charges for the
        // travel past that, not the wait at a drop, so a far off drop could outscore a pearl the bot could actually reach in time
        bool IsSurvivable(MoonPearlTarget target, int pathPixels, int heldFrames)
        {
            return GetPickupFrame(target, GetTravelFrames(pathPixels)) <= heldFrames;
        }

        int GetHeldPearlFrames()
        {
            int slot = character.inventory.GetFirstItemSlot(ItemType.moonPearl);
            return slot == -1 ? 0 : character.inventory.items[slot]!.quantity * Inventory.MoonPearlFramesPerQuantity;
        }

        async ValueTask<MoveToMoonPearlBN?> CreateClosestPearlBNAsync()
        {
            if (GetClosestPearl() is not FieldItem pearl)
            {
                bot.BotLog($"MoveToMoonPearlBN: no pearl on the ground to go for, {world.moonPearlTracker.fieldItems.Count} pearls on the ground ({bot.unpickupableFieldItems.Count} items marked unpickupable)");
                return null;
            }

            NavMeshNode? startNode = await bot.FindClosestNodeToCharacterAsync();
            MoonPearlTarget target = MoonPearlTarget.ForPearl(pearl);
            (MoveBN? moveBN, _) = startNode != null ? await CreateMoveBNAsync(startNode, target) : (null, 0);
            if (moveBN == null)
            {
                bot.SkipMoonPearl(pearl);
                return null;
            }

            return new MoveToMoonPearlBN(bot, target, moveBN);
        }

        // Straight line distance in main section pixels, not path distance
        FieldItem? GetClosestPearl()
        {
            FdPoint pos = character.section.GetMainSectionPos(character.GetCenterPos());
            FieldItem? closest = null;
            LongFd closestDistanceSq = default;
            foreach (FieldItem fieldItem in world.moonPearlTracker.fieldItems)
            {
                if (fieldItem.isDestroyed || bot.unpickupableFieldItems.Contains(fieldItem) || bot.IsMoonPearlSkipped(fieldItem)) continue;

                LongFd distanceSq = pos.SqeuDistanceTo(fieldItem.section.GetMainSectionPos(fieldItem.pos));
                if (closest == null || distanceSq < closestDistanceSq)
                {
                    closest = fieldItem;
                    closestDistanceSq = distanceSq;
                }
            }
            return closest;
        }

        bool CanCollectPearl()
        {
            return character.inventory.HasRoomFor(ItemType.moonPearl);
        }

        // Also returns the path's length in pixels, not counting the hops between sections
        async ValueTask<(MoveBN? moveBN, int pathPixels)> CreateMoveBNAsync(NavMeshNode startNode, MoonPearlTarget target)
        {
            using var nodePathContext = nodePath.Use();
            List<NavMeshNode> nodePathResults = nodePathContext.list;

            // The pearl can still be picked up from a nearby tile when it's on one the bot can't walk on
            GridCoords destCoords = bot.GetPathfindingGridCoords(target.layer, target.coords);
            NavMeshNode? endNode = await target.layer.FindClosestNodeAsync(bot, bot.pathfinder, "FindClosestNodeToMoonPearl", destCoords, Bot.FindClosestNodeToSquadLeadMaxVisitedTiles);
            if (endNode == null)
            {
                bot.BotLog($"MoveToMoonPearlBN could not find a nav mesh node near the target at {target.section.name} {target.coords}.");
                return (null, 0);
            }

            await new NodePathfinder(world.pathfinderNoAllocObjectPool.BorrowNodePathfinderNoAllocCache()).FindBestPathAsync(bot, "MoveToMoonPearlBN", nodePathResults, startNode, endNode, bot.GetPathfindingCostToNode, isLinkPathable: bot.IsNavMeshLinkWalkable);
            if (nodePathResults.Count == 0)
            {
                bot.BotLog($"MoveToMoonPearlBN could not find a path to the target at {target.section.name} {target.coords}.");
                return (null, 0);
            }

            int pathPixels = NavMesh.GetPathPixels(nodePathResults) + endNode.coords.ToNavMeshNodeFdPoint().DistanceTo(destCoords.ToNavMeshNodeFdPoint()).intVal;

            return (new MoveBN(bot, nodePathResults, destinationGridCoords: destCoords, destinationSection: target.section, debugReason: "moon pearl"), pathPixels);
        }
    }

    public class MoveToMoonPearlBN : BehaviorNode
    {
        const int MaxPickupFrames = 100;
        const int MoveToItemCenterThreshold = 2;

        public readonly MoonPearlTarget target;
        readonly MoveBN moveBN;
        int pickupFrames;

        public MoveToMoonPearlBN(Bot bot, MoonPearlTarget target, MoveBN moveBN) : base(bot)
        {
            this.target = target;
            this.moveBN = moveBN;
        }

        // The eligibility only hands back a new one when it should replace the current one
        public override int TiebreakPriorityNew() => -1;

        public override BehaviorInputs Update()
        {
            inputs.Clear();

            // A landed drop shows up as a pearl on the ground, which the next check picks up as its own target
            if (target.pearl?.isDestroyed ?? world.moonPearlSpawner?.dropIndex != target.dropIndex)
            {
                status = BehaviorStatus.Done;
                return inputs;
            }

            if (moveBN.status != BehaviorStatus.Done)
            {
                BehaviorInputs moveInputs = moveBN.Update();
                if (moveBN.status == BehaviorStatus.Aborted)
                {
                    // The nearest node search goes out from the pearl, so it can find a node the bot can't walk back from, i.e. below a one way
                    // ledge. Without this the eligibility picked the same pearl again right away, aborting every few frames until the pearl ran out.
                    // Only skipped for a while, since a move can also abort for a passing reason, i.e. live A* hitting its cap in the storm
                    if (target.pearl != null)
                    {
                        bot.BotLog($"MoveToMoonPearlBN: couldn't reach the pearl at {target.section.name} {target.coords}, skipping it for now");
                        bot.SkipMoonPearl(target.pearl);
                    }
                    status = BehaviorStatus.Aborted;
                }
                return moveInputs;
            }

            // Waits on the drop spot for the pearl to land
            if (target.pearl is FieldItem pearl && IsOptimalPickupTime(pearl))
            {
                AddPickupInputs(pearl);
            }
            return inputs;
        }

        // Collecting tops the held pearl up to max and discards the rest, and both drain at the same rate, so the bot waits by the pearl
        // until the two together fit under max and none is wasted
        bool IsOptimalPickupTime(FieldItem pearl)
        {
            Inventory inventory = character.inventory;
            int slot = inventory.GetFirstItemSlot(ItemType.moonPearl);
            if (slot == -1) return true;

            return inventory.items[slot]!.quantity + pearl.inventoryItem.quantity <= inventory.GetMaxQuantity(ItemType.moonPearl);
        }

        void AddPickupInputs(FieldItem pearl)
        {
            // Still falling from a drop, which isn't the bot failing to pick it up
            if (character.charState is not IdleState idleState || !pearl.zComponent.HasLanded())
            {
                return;
            }

            pickupFrames++;
            if (pickupFrames > MaxPickupFrames)
            {
                bot.MarkFieldItemUnpickupable(pearl);
                status = BehaviorStatus.Aborted;
                return;
            }

            if (idleState.GetPotentialAction() is PotentialAction action && action.IsCollectingFieldItem(pearl))
            {
                inputs.pressed.Add(Control.Action);
                return;
            }

            FdPoint delta = bot.GetCurrentOrPredictedCenterPos().DirTo(pearl.pos);
            if (delta.x < -MoveToItemCenterThreshold) inputs.held.Add(Control.Left);
            else if (delta.x > MoveToItemCenterThreshold) inputs.held.Add(Control.Right);
            if (delta.y < -MoveToItemCenterThreshold) inputs.held.Add(Control.Up);
            else if (delta.y > MoveToItemCenterThreshold) inputs.held.Add(Control.Down);
        }

        public override GridCoordsPathData? GetCurrentPathData()
        {
            return moveBN.GetCurrentPathData();
        }
    }
}
