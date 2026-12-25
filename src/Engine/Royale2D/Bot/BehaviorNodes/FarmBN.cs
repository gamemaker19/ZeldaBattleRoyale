using Shared;

namespace Royale2D
{
    // Smart bots low on health, magic or arrows go break nearby grass, bushes, pots and small rocks, or roll into trees nobody has bonked yet, for
    // drops, or dig with the shovel when there are none. CollectItemBN, which ranks above this, picks the drops up
    public class FarmBNEligibility
    {
        const int SearchRadiusTiles = 12;
        const int LowArrows = 10;
        // Long enough not to keep retrying one that's really out of reach, short enough that one that failed for a passing reason,
        // i.e. a character in the way, comes back
        const int FailedClumpSkipFrames = 30 * 60;
        // An unarmed bot can't fight back, so it stops farming for this long after an enemy hurts it. Going by hits rather than enemies
        // nearby, so it doesn't know about one it hasn't been hurt by
        const int UnarmedHurtQuitFrames = 5 * 60;

        readonly Bot bot;
        Character character => bot.character;
        World world => bot.world;

        readonly BotCooldown checkCooldown;
        // Clumps the bot couldn't get to or break, to the frame they're skipped until
        readonly Dictionary<GridCoords, int> failedClumps = [];
        WorldSection? failedClumpsSection;

        public FarmBNEligibility(Bot bot)
        {
            this.bot = bot;
            checkCooldown = new BotCooldown(bot, 30);
        }

        public ValueTask<FarmBN?> GetEligibleBehaviorAsync()
        {
            return new ValueTask<FarmBN?>(GetEligibleBehavior());
        }

        FarmBN? GetEligibleBehavior()
        {
            if (!bot.isSmart || character.bunnyComponent.isBunny || !NeedsDrops() || IsUnarmedAndHurt(bot) || !checkCooldown.IsReady())
            {
                return null;
            }
            checkCooldown.MarkChecked();

            if (failedClumpsSection != character.section)
            {
                failedClumps.Clear();
                failedClumpsSection = character.section;
            }

            if (FindNearestClump() is TileClumpInstance clump)
            {
                if (GetTree(character.baseLayer, clump) is ShakableTree tree && BotTreeBonker.GetStandCoords(bot, tree) is (GridCoords treeStandCoords, Direction bonkDir))
                {
                    bot.BotLog($"FarmBN heading to bonk the tree at {clump.i1},{clump.j1}");
                    return new FarmBN(bot, tree, bonkDir, new MoveBN(bot, treeStandCoords, character.section, debugReason: "farm tree"));
                }

                GridCoords dest = BotClumpBreaker.GetFarSideCoords(character, clump);
                bot.BotLog($"FarmBN heading for the clump at {clump.i1},{clump.j1}");
                return new FarmBN(bot, clump, new MoveBN(bot, dest, character.section, debugReason: "farm"));
            }

            // Shoveling mostly turns up nothing, so it's only for when there's nothing better nearby
            if (character.CanUseItems() && character.inventory.HasItem(ItemType.shovel) && FindNearestDigBlock() is (GridCoords block, GridCoords standCoords))
            {
                bot.BotLog($"FarmBN heading to dig the block at {block}");
                return new FarmBN(bot, block, new MoveBN(bot, standCoords, character.section, debugReason: "farm dig"));
            }
            return null;
        }

        public static bool IsUnarmedAndHurt(Bot bot)
        {
            return DefensiveReflex.WasHurtRecently(bot.character, UnarmedHurtQuitFrames) && !bot.inventoryManager.HasAttackingWeapon();
        }

        (GridCoords block, GridCoords standCoords)? FindNearestDigBlock()
        {
            WorldSectionLayer layer = character.baseLayer;
            int blockTiles = ShovelState.DigBlockTiles;
            GridCoords center = character.GetGridCoords();
            GridCoords centerBlock = ShovelState.GetDigBlockCoords(character.GetCenterPos());
            (GridCoords, GridCoords)? best = null;
            int bestDistance = int.MaxValue;
            for (int i = centerBlock.i - SearchRadiusTiles; i <= centerBlock.i + SearchRadiusTiles; i += blockTiles)
            {
                for (int j = centerBlock.j - SearchRadiusTiles; j <= centerBlock.j + SearchRadiusTiles; j += blockTiles)
                {
                    GridCoords block = new(i, j);
                    int distance = Math.Abs(i - center.i) + Math.Abs(j - center.j);
                    if (distance >= bestDistance || !ShovelState.IsDigBlockDiggable(layer, block)) continue;
                    if ((failedClumps.TryGetValue(block, out int skipUntil) && bot.updateFrame < skipUntil) || IsInStormDanger(block)) continue;
                    if (BotDigger.GetStandCoords(bot, block) is not GridCoords standCoords) continue;

                    best = (block, standCoords);
                    bestDistance = distance;
                }
            }
            return best;
        }

        bool NeedsDrops()
        {
            PickupRarityChart chart = world.pickupRarityChart;
            return (BotItemInfos.IsLowOnHealth(character) && (chart.CanDrop(PickupType.heart) || chart.CanDrop(PickupType.fairy)))
                || (BotItemInfos.IsLowOnMagic(character) && (chart.CanDrop(PickupType.smallMagic) || chart.CanDrop(PickupType.largeMagic)))
                || (IsLowOnArrows() && chart.CanDrop(PickupType.arrows));
        }

        bool IsLowOnArrows()
        {
            return character.arrows.value < LowArrows && character.inventory.HasBow();
        }

        // By straight line distance. One the bot can't actually reach fails its move and is skipped next time
        TileClumpInstance? FindNearestClump()
        {
            WorldSectionLayer layer = character.baseLayer;
            GridCoords center = character.GetGridCoords();
            FdPoint centerPos = character.GetCenterPos();
            // A swing lands too far ahead to cut the clump the bot is standing in, i.e. tall grass, so it would just stand there until giving up
            TileClumpInstance? standingIn = layer.GetTileClumpInstance(new GridCoords(centerPos.y.intVal / 8, centerPos.x.intVal / 8));
            TileClumpInstance? best = null;
            int bestDistance = int.MaxValue;
            for (int i = center.i - SearchRadiusTiles; i <= center.i + SearchRadiusTiles; i++)
            {
                for (int j = center.j - SearchRadiusTiles; j <= center.j + SearchRadiusTiles; j++)
                {
                    GridCoords coords = new(i, j);
                    if (layer.GetTileClumpInstance(coords) is not TileClumpInstance clump || clump.i1 != i || clump.j1 != j) continue;
                    if (standingIn is TileClumpInstance s && s.i1 == i && s.j1 == j) continue;
                    if (!CanHarvest(layer, coords) || (failedClumps.TryGetValue(coords, out int skipUntil) && bot.updateFrame < skipUntil) || IsInStormDanger(coords)) continue;

                    int distance = Math.Abs(i - center.i) + Math.Abs(j - center.j);
                    if (distance < bestDistance)
                    {
                        best = clump;
                        bestDistance = distance;
                    }
                }
            }
            return best;
        }

        // By tags, which a broken clump's base doesn't have. Its nav type can still read as the clump it was, i.e. a lifted bush's
        bool CanHarvest(WorldSectionLayer layer, GridCoords coords)
        {
            if (layer.GetTileClumpInstance(coords) is not TileClumpInstance clumpInstance) return false;

            TileClump clump = clumpInstance.tileClump;
            if (clump.HasTag(TileClumpTags.Tree))
            {
                return !RollState.IsDisabled(character) && GetTree(layer, clumpInstance) is ShakableTree tree && tree.CanDropPickup() && BotTreeBonker.GetStandCoords(bot, tree) != null;
            }
            // Breaking a bush someone hides in would rat out an enemy the bot shouldn't know about, or uncover an ally
            if (clump.HasTag(TileClumpTags.Bush)) return BushHideState.GetHider(layer, clumpInstance) == null;
            if (clump.HasTag(TileClumpTags.Pot)) return true;
            if (clump.HasTag(TileClumpTags.LiftableGlove1)) return character.inventory.HasItem(ItemType.powerGlove) || character.inventory.HasItem(ItemType.titansMitt);
            return clump.HasTag(TileClumpTags.TallGrass) && character.inventory.HasSword();
        }

        static ShakableTree? GetTree(WorldSectionLayer layer, TileClumpInstance clump)
        {
            return layer.shakableTrees.GetValueOrDefault(Helpers.GetIJHashCode(clump.i1, clump.j1));
        }

        bool IsInStormDanger(GridCoords coords)
        {
            return world.storm.IsGridCoordsInStorm(coords, character.section) || world.storm.IsPosOutsideNextSafeZone(coords.ToNavMeshNodeFdPoint(), character.section);
        }

        public static bool IsHarvestable(WorldSectionLayer layer, TileClumpInstance clump)
        {
            // Not once someone hides in it on the bot's way there, see CanHarvest
            return layer.GetTileClumpInstance(new GridCoords(clump.i1, clump.j1)) is TileClumpInstance current && current.tileClump == clump.tileClump
                && !(current.tileClump.HasTag(TileClumpTags.Bush) && BushHideState.GetHider(layer, current) != null);
        }

        // So the next clump is picked right away
        public void RecordHarvest()
        {
            checkCooldown.MakeReady();
        }

        // A clump by its top left coords, or a dig block
        public void MarkFailed(GridCoords target)
        {
            failedClumps[target] = bot.updateFrame + FailedClumpSkipFrames;
            checkCooldown.MakeReady();
        }
    }

    // Walks into the clump and breaks it (see BotClumpBreaker), digs the block with the shovel (see BotDigger), or walks at the tree from
    // a little way out until RollReflex rolls into it (see BotTreeBonker)
    public class FarmBN : BehaviorNode
    {
        // After arriving, how long to wait for the roll to bonk the tree before giving up on it
        const int TreeArrivedGiveUpFrames = 60;

        readonly MoveBN moveBN;
        readonly WorldSection section;
        readonly TileClumpInstance? clump;
        readonly BotClumpBreaker? breaker;
        readonly BotDigger? digger;
        readonly ShakableTree? tree;
        readonly Direction bonkDir;
        int treeArrivedFrames;

        public FarmBN(Bot bot, TileClumpInstance clump, MoveBN moveBN) : base(bot)
        {
            this.clump = clump;
            this.moveBN = moveBN;
            section = bot.character.section;
            breaker = new BotClumpBreaker(bot, clump);
        }

        public FarmBN(Bot bot, GridCoords digBlock, MoveBN moveBN) : base(bot)
        {
            this.moveBN = moveBN;
            section = bot.character.section;
            digger = new BotDigger(bot, digBlock);
        }

        public FarmBN(Bot bot, ShakableTree tree, Direction bonkDir, MoveBN moveBN) : base(bot)
        {
            this.tree = tree;
            this.bonkDir = bonkDir;
            this.moveBN = moveBN;
            section = bot.character.section;
        }

        public override ShakableTree? GetBonkTree() => tree;

        public override BehaviorInputs Update()
        {
            inputs.Clear();

            if (character.section != section || FarmBNEligibility.IsUnarmedAndHurt(bot))
            {
                if (character.section == section) bot.BotLog($"FarmBN quit, hurt by an enemy while unarmed");
                status = BehaviorStatus.Aborted;
                return inputs;
            }

            if (tree != null) return UpdateTree(tree);

            bool harvested = digger != null ? !ShovelState.IsDigBlockDiggable(section.baseLayer, digger.block) : !FarmBNEligibility.IsHarvestable(section.baseLayer, clump!.Value);
            if (harvested)
            {
                bot.farmBNEligibility.RecordHarvest();
                status = BehaviorStatus.Done;
                return inputs;
            }

            if (digger?.TryAddInputs(inputs, moveBN.status == BehaviorStatus.Done) ?? breaker!.TryAddInputs(inputs)) return inputs;

            if (digger?.UpdateGivenUp(moveBN) ?? breaker!.UpdateGivenUp(moveBN))
            {
                bot.farmBNEligibility.MarkFailed(digger?.block ?? new GridCoords(clump!.Value.i1, clump.Value.j1));
                status = BehaviorStatus.Aborted;
                return inputs;
            }

            return moveBN.status == BehaviorStatus.Done ? inputs : moveBN.Update();
        }

        BehaviorInputs UpdateTree(ShakableTree tree)
        {
            // Bonked, by this bot or anyone else
            if (!tree.CanDropPickup())
            {
                bot.farmBNEligibility.RecordHarvest();
                status = BehaviorStatus.Done;
                return inputs;
            }

            if (moveBN.status == BehaviorStatus.Aborted || (moveBN.status == BehaviorStatus.Done && ++treeArrivedFrames > TreeArrivedGiveUpFrames))
            {
                bot.farmBNEligibility.MarkFailed(new GridCoords(tree.clumpInstance.i1, tree.clumpInstance.j1));
                status = BehaviorStatus.Aborted;
                return inputs;
            }

            if (moveBN.status != BehaviorStatus.Done) return moveBN.Update();
            // Walking in while a roll on the way there is still cooling down would carry the bot inside RollReflex's tree roll window
            if (RollState.IsOffCooldown(character)) inputs.held.Add(Control.FromDirection(bonkDir));
            return inputs;
        }

        public override GridCoordsPathData? GetCurrentPathData()
        {
            return moveBN.GetCurrentPathData();
        }
    }
}
