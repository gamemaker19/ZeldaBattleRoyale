namespace Royale2D
{
    // Smart bots with the pegasus boots or quake go shake a sparkling tree about a screen away, which hides a chest item and only drops it to a
    // boots dash or quake. Like DigSpotBN, players only see trees' sparkles on screen, so bots don't look further. CollectItemBN, which ranks
    // above this, picks the item up
    public class ItemTreeBNEligibility
    {
        const int CheckFrames = 30;
        // Long enough not to keep retrying one that's really out of reach, short enough that one that failed for a passing reason comes back
        const int FailedTreeSkipFrames = 30 * 60;

        readonly Bot bot;
        Character character => bot.character;
        World world => bot.world;

        readonly BotCooldown checkCooldown;
        readonly Dictionary<ShakableTree, int> failedTrees = [];

        public ItemTreeBNEligibility(Bot bot)
        {
            this.bot = bot;
            checkCooldown = new BotCooldown(bot, CheckFrames);
        }

        public ItemTreeBN? GetEligibleBehavior()
        {
            if (!bot.isSmart || !character.CanUseItems() || character.bunnyComponent.isBunny || !checkCooldown.IsReady()) return null;
            checkCooldown.MarkChecked();

            bool usesBoots = character.inventory.HasItem(ItemType.pegasusBoots);
            if (!usesBoots && !ItemTreeBN.CanQuake(character)) return null;

            WorldSection section = character.section;
            if (section.itemTrees.Count == 0) return null;

            FdPoint center = character.GetCenterPos();
            ShakableTree? bestTree = null;
            (GridCoords coords, Direction dir) bestStand = default;
            int bestDistance = int.MaxValue;
            foreach (ShakableTree tree in section.itemTrees)
            {
                FdPoint sparklePos = tree.GetSparklePos();
                int dx = (sparklePos.x - center.x).abs.intVal;
                int dy = (sparklePos.y - center.y).abs.intVal;
                if (dx > Game.HalfClassicScreenW || dy > Game.HalfScreenH || dx + dy >= bestDistance) continue;
                if (failedTrees.TryGetValue(tree, out int skipUntil) && bot.updateFrame < skipUntil) continue;
                FdPoint treeCenter = tree.clumpInstance.GetCenterPos();
                if (world.storm.IsPosInStorm(treeCenter, section) || world.storm.IsPosOutsideNextSafeZone(treeCenter, section)) continue;
                if (BotTreeBonker.GetStandCoords(bot, tree) is not (GridCoords, Direction) stand) continue;

                bestTree = tree;
                bestStand = stand;
                bestDistance = dx + dy;
            }
            if (bestTree == null) return null;

            bot.BotLog($"ItemTreeBN heading to {(usesBoots ? "dash into" : "quake")} the sparkling tree at {bestTree.clumpInstance.i1},{bestTree.clumpInstance.j1}");
            return new ItemTreeBN(bot, bestTree, bestStand.dir, usesBoots, new MoveBN(bot, bestStand.coords, section, debugReason: "item tree"));
        }

        public void MarkFailed(ShakableTree tree)
        {
            failedTrees[tree] = bot.updateFrame + FailedTreeSkipFrames;
            checkCooldown.MakeReady();
        }
    }

    // With the boots, walks at the tree from a little way out until PegasusBootsReflex dashes into it. With quake, casts it once the tree
    // is well within its radius, on the way or after arriving
    public class ItemTreeBN : BehaviorNode
    {
        // After arriving, how long to wait for the dash or quake before giving up
        const int ArrivedGiveUpFrames = 120;
        // Inside quake's radius by this much, so the tree's center is surely shaken
        const int QuakeRadiusMargin = 16;
        // Presses land a frame late, so the bot still reads as idle for a frame or two after one
        const int PressPendingFrames = 2;

        readonly ShakableTree tree;
        readonly Direction bonkDir;
        readonly bool usesBoots;
        readonly MoveBN moveBN;
        readonly WorldSection section;
        int arrivedFrames;
        int lastQuakePressFrame = int.MinValue / 2;

        public ItemTreeBN(Bot bot, ShakableTree tree, Direction bonkDir, bool usesBoots, MoveBN moveBN) : base(bot)
        {
            this.tree = tree;
            this.bonkDir = bonkDir;
            this.usesBoots = usesBoots;
            this.moveBN = moveBN;
            section = bot.character.section;
        }

        public static bool CanQuake(Character character)
        {
            return character.inventory.HasItem(ItemType.quake) && character.inventory.SwordLevel() > 0 && character.magic.value >= QuakeState.MagicCost;
        }

        public override ShakableTree? GetBonkTree() => usesBoots ? tree : null;

        public override BehaviorInputs Update()
        {
            inputs.Clear();

            if (character.section != section)
            {
                status = BehaviorStatus.Aborted;
                return inputs;
            }

            // Shaken, by this bot or anyone else
            if (!tree.HasItem())
            {
                status = BehaviorStatus.Done;
                return inputs;
            }

            if (!usesBoots && bot.updateFrame - lastQuakePressFrame <= PressPendingFrames) return inputs;
            if (!usesBoots && TryAddQuakeInputs()) return inputs;

            if (moveBN.status == BehaviorStatus.Aborted || (moveBN.status == BehaviorStatus.Done && character.charState is IdleState && ++arrivedFrames > ArrivedGiveUpFrames)
                // Quake takes its magic up front but shakes trees at its end, so not out of magic mid cast
                || (!usesBoots && character.charState is not QuakeState && !CanQuake(character)))
            {
                bot.BotLog($"ItemTreeBN gave up on the sparkling tree at {tree.clumpInstance.i1},{tree.clumpInstance.j1}");
                bot.itemTreeBNEligibility.MarkFailed(tree);
                status = BehaviorStatus.Aborted;
                return inputs;
            }

            if (moveBN.status != BehaviorStatus.Done) return moveBN.Update();
            if (usesBoots) inputs.held.Add(Control.FromDirection(bonkDir));
            return inputs;
        }

        bool TryAddQuakeInputs()
        {
            if (character.charState is not IdleState || !character.CanUseItems() || !CanQuake(character)) return false;
            if (character.pos.DistanceTo(tree.clumpInstance.GetCenterPos()).intVal > QuakeState.Radius - QuakeRadiusMargin) return false;

            int slot = character.inventory.GetFirstSelectableItemSlot(ItemType.quake);
            if (slot < 0) return false;

            inputs.pressed.Add(Control.GetSelectItemControl(slot));
            inputs.pressed.Add(Control.Item);
            lastQuakePressFrame = bot.updateFrame;
            bot.BotLog($"Quaking the sparkling tree at {tree.clumpInstance.i1},{tree.clumpInstance.j1}");
            return true;
        }

        public override GridCoordsPathData? GetCurrentPathData()
        {
            return moveBN.GetCurrentPathData();
        }
    }
}
