using Pathfinding;
using Shared;

namespace Royale2D
{
    // A bed bots can walk to, found on load rather than baked into the nav mesh, so no export is needed. The bot stands on approachCoords,
    // beside the bed, and faces it to sleep
    public class BotBed
    {
        const int FindNodeMaxVisitedTiles = 2048;
        static readonly Direction[] ApproachSides = [Direction.Down, Direction.Left, Direction.Right, Direction.Up];

        public readonly WorldSection section;
        public readonly TileClumpInstance bed;
        public readonly GridCoords approachCoords;
        public readonly Direction facing;
        public readonly NavMeshNode node;

        BotBed(WorldSection section, TileClumpInstance bed, GridCoords approachCoords, Direction facing, NavMeshNode node)
        {
            this.section = section;
            this.bed = bed;
            this.approachCoords = approachCoords;
            this.facing = facing;
            this.node = node;
        }

        public FdPoint GetCenterPos()
        {
            return FdPoint.FromXY((bed.j1 * 8) + (bed.GetPixelWidth() / 2), (bed.i1 * 8) + (bed.GetPixelHeight() / 2));
        }

        public bool IsStillThere()
        {
            return section.baseLayer.IsTileClumpStillThere(bed);
        }

        public static List<BotBed> FindAll(World world)
        {
            List<BotBed> botBeds = [];
            TilePathfinder pathfinder = new(World.IsDefaultTilePathable, null, null);
            foreach (WorldSection section in world.sections)
            {
                WorldSectionLayer layer = section.baseLayer;
                for (int i = 0; i < layer.tileGrid.GetLength(0); i++)
                {
                    for (int j = 0; j < layer.tileGrid.GetLength(1); j++)
                    {
                        if (layer.GetTileClumpInstance(new GridCoords(i, j)) is not TileClumpInstance bed || bed.i1 != i || bed.j1 != j) continue;
                        if (!bed.tileClump.HasTag(TileClumpTags.Bed)) continue;
                        if (TryCreate(layer, pathfinder, bed) is BotBed botBed) botBeds.Add(botBed);
                    }
                }
            }
            return botBeds;
        }

        static BotBed? TryCreate(WorldSectionLayer layer, TilePathfinder pathfinder, TileClumpInstance bed)
        {
            foreach (Direction side in ApproachSides)
            {
                GridCoords approachCoords = BushHideState.GetExitTopLeft(bed, side);
                if (!BushHideState.IsExitOpen(layer, approachCoords)) continue;
                if (layer.FindClosestNode(pathfinder, approachCoords, FindNodeMaxVisitedTiles) is not NavMeshNode node) continue;
                return new BotBed(layer.section, bed, approachCoords, GetOpposite(side), node);
            }
            return null;
        }

        static Direction GetOpposite(Direction dir)
        {
            return dir switch
            {
                Direction.Left => Direction.Right,
                Direction.Right => Direction.Left,
                Direction.Up => Direction.Down,
                _ => Direction.Up,
            };
        }
    }

    // Low on health smart bots with no fairy fountain to go to sleep off the damage in the nearest free bed that's safe from the storm
    // through its next shrink. They stay asleep until healed, unless an enemy comes close or something more pressing comes up, see
    // Bot.WakeIfNoLongerResting
    public class SeekBedBNEligibility
    {
        // About 11 seconds' walk. A bed heals slowly, so it's only worth a short trip
        const int MaxPathPixels = 1024;

        readonly Bot bot;
        Character character => bot.character;
        World world => bot.world;

        readonly NoAllocList<NavMeshNode> nodePath = new();
        public int checkFrames = 15;
        readonly BotCooldown checkCooldown;
        // Taken on the main thread before pathfinding, so the pathfinding predicate never reads live tiles or characters
        readonly Dictionary<NavMeshNode, BotBed> usableBedsByNode = [];
        readonly Func<NavMeshNode, bool> isUsableBedNodeFunc;
        // Beds the bot got to but couldn't get into
        readonly HashSet<BotBed> failedBeds = [];

        public SeekBedBNEligibility(Bot bot)
        {
            this.bot = bot;
            checkCooldown = new BotCooldown(bot, checkFrames);
            isUsableBedNodeFunc = usableBedsByNode.ContainsKey;
        }

        public async ValueTask<SeekBedBN?> GetEligibleBehaviorAsync()
        {
            if (!bot.isSmart || !BotItemInfos.IsLowOnHealth(character) || character.bunnyComponent.isBunny || SeekBedBN.IsThreatNear(bot))
            {
                return null;
            }

            if (!checkCooldown.IsReady())
            {
                return bot.behaviorNode as SeekBedBN;
            }

            // The path can't be shorter than a straight line, so beds further than that never get pathed to
            usableBedsByNode.Clear();
            FdPoint pos = character.section.GetMainSectionPos(character.pos);
            foreach (BotBed botBed in world.botBeds)
            {
                if (!failedBeds.Contains(botBed) && IsBedUsable(bot, botBed) && !usableBedsByNode.ContainsKey(botBed.node)
                    && pos.DistanceTo(botBed.section.GetMainSectionPos(botBed.GetCenterPos())).intVal <= MaxPathPixels)
                {
                    usableBedsByNode.Add(botBed.node, botBed);
                }
            }

            SeekBedBN? seekBedBN = usableBedsByNode.Count > 0 ? await CreateSeekBedBNAsync() : null;
            checkCooldown.MarkChecked();
            return seekBedBN;
        }

        async ValueTask<SeekBedBN?> CreateSeekBedBNAsync()
        {
            using var nodePathContext = nodePath.Use();
            List<NavMeshNode> nodePathResults = nodePathContext.list;
            NavMeshNode? startNode = await bot.FindClosestNodeToCharacterAsync();
            if (startNode == null)
            {
                return null;
            }

            await new NodePathfinder(world.pathfinderNoAllocObjectPool.BorrowNodePathfinderNoAllocCache()).FindPathToNearestNodeAsync(bot, "SeekBedBN", nodePathResults, startNode, isUsableBedNodeFunc, bot.GetPathfindingCostToNode, isLinkPathable: bot.IsNavMeshLinkWalkable);
            if (nodePathResults.Count == 0 || NavMesh.GetPathPixels(nodePathResults) > MaxPathPixels
                || !usableBedsByNode.TryGetValue(nodePathResults[^1], out BotBed? botBed))
            {
                return null;
            }

            bot.BotLog($"SeekBedBN heading for the bed at {botBed.section.name} {botBed.bed.i1},{botBed.bed.j1}");
            return new SeekBedBN(bot, new MoveBN(bot, nodePathResults, botBed.approachCoords, botBed.section, debugReason: "bed"), botBed);
        }

        public void MarkFailed(BotBed botBed)
        {
            failedBeds.Add(botBed);
        }

        public static bool IsBedUsable(Bot bot, BotBed botBed)
        {
            Storm storm = bot.world.storm;
            FdPoint pos = botBed.GetCenterPos();
            return botBed.IsStillThere()
                && !SleepState.IsBedOccupied(bot.character, botBed.bed)
                && !storm.IsPosInStorm(pos, botBed.section)
                && (storm.isBattleBusPhase || !storm.IsPosOutsideNextSafeZone(pos, botBed.section));
        }
    }

    public class SeekBedBN : BehaviorNode
    {
        const int MaxApproachFrames = 180;
        const int AlignThreshold = 4;
        // About a house's width. Armed or not, since a sleeper is a sitting duck
        const int ThreatWakeRadius = 128;

        readonly MoveBN moveBN;
        public readonly BotBed botBed;
        int approachFrames;
        bool gotInBed;

        public SeekBedBN(Bot bot, MoveBN moveBN, BotBed botBed) : base(bot)
        {
            this.moveBN = moveBN;
            this.botBed = botBed;
        }

        public override BehaviorInputs Update()
        {
            inputs.Clear();

            if (IsInThisBed())
            {
                gotInBed = true;
                // Ending the BN wakes the bot, see Bot.WakeIfNoLongerResting. The storm can reach the bed, or a new next circle leave it out
                if (IsThreatNear(bot) || !SeekBedBNEligibility.IsBedUsable(bot, botBed))
                {
                    bot.BotLog($"SeekBedBN waking up, an enemy is close or the storm is coming");
                    status = BehaviorStatus.Aborted;
                }
                // Otherwise SleepState hops bots out by itself once they're healed
                return inputs;
            }

            // Healed, or knocked out of the bed, which they hop out of by themselves
            if (gotInBed || !BotItemInfos.IsLowOnHealth(character))
            {
                status = BehaviorStatus.Done;
                return inputs;
            }

            if (!SeekBedBNEligibility.IsBedUsable(bot, botBed))
            {
                status = BehaviorStatus.Aborted;
                return inputs;
            }

            if (moveBN.status != BehaviorStatus.Done)
            {
                BehaviorInputs moveInputs = moveBN.Update();
                // Otherwise the next check would pick the same bed and fail the same way, over and over
                if (moveBN.status == BehaviorStatus.Aborted)
                {
                    bot.seekBedBNEligibility.MarkFailed(botBed);
                    status = BehaviorStatus.Aborted;
                }
                return moveInputs;
            }

            AddApproachInputs();
            return inputs;
        }

        public bool IsInThisBed()
        {
            return character.charState switch
            {
                SleepState sleeping => IsThisBed(sleeping.bed),
                BedHopState { hopIn: true } hopping => IsThisBed(hopping.bed),
                _ => false,
            };
        }

        // Unseen enemies (cloaked or hiding in a bush) don't count, like for combat targeting
        public static bool IsThreatNear(Bot bot)
        {
            Character character = bot.character;
            List<Character> characters = bot.world.characters;
            for (int i = 0; i < characters.Count; i++)
            {
                Character other = characters[i];
                if (other == character || other.isDestroyed || !other.IsAlive() || other.IsDying() || other.IsAlliedWith(character) || other.section != character.section
                    || other.magicCapeOn || other.IsHiddenInBush()) continue;
                if (other.pos.DistanceTo(character.pos).intVal <= ThreatWakeRadius) return true;
            }
            return false;
        }

        bool IsThisBed(TileClumpInstance bed)
        {
            return bed.i1 == botBed.bed.i1 && bed.j1 == botBed.bed.j1 && character.section == botBed.section;
        }

        // Lines up with the bed's middle, then walks into it and presses action once sleeping is what action would do. Pressing any
        // earlier would start a dash with the pegasus boots, or lift a pot beside the bed
        void AddApproachInputs()
        {
            approachFrames++;
            if (approachFrames > MaxApproachFrames || character.section != botBed.section)
            {
                bot.seekBedBNEligibility.MarkFailed(botBed);
                status = BehaviorStatus.Aborted;
                return;
            }

            FdPoint delta = bot.GetCurrentOrPredictedCenterPos().DirTo(botBed.GetCenterPos());
            bool isVertical = botBed.facing == Direction.Up || botBed.facing == Direction.Down;
            Fd offAxis = isVertical ? delta.x : delta.y;
            if (character.charState is IdleState idle && idle.GetPotentialAction() is PotentialAction action && action.IsSleep())
            {
                inputs.pressed.Add(Control.Action);
                return;
            }
            if (offAxis < -AlignThreshold) inputs.held.Add(isVertical ? Control.Left : Control.Up);
            else if (offAxis > AlignThreshold) inputs.held.Add(isVertical ? Control.Right : Control.Down);
            inputs.held.Add(Control.FromDirection(botBed.facing));
        }

        public override GridCoordsPathData? GetCurrentPathData()
        {
            return moveBN.GetCurrentPathData();
        }
    }
}
