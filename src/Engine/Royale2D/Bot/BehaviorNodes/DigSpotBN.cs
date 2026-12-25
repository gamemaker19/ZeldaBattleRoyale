namespace Royale2D
{
    // Smart bots with a shovel dig up a sparkling dig spot about a screen away, which hides a chest item. Players only see spots by their
    // sparkles, which only show on screen, so bots don't look further. CollectItemBN, which ranks above this, picks the item up
    public class DigSpotBNEligibility
    {
        const int CheckFrames = 30;
        // Long enough not to keep retrying one that's really out of reach, short enough that one that failed for a passing reason comes back
        const int FailedSpotSkipFrames = 30 * 60;

        readonly Bot bot;
        Character character => bot.character;
        World world => bot.world;

        readonly BotCooldown checkCooldown;
        readonly Dictionary<GridCoords, int> failedSpots = [];
        WorldSection? failedSpotsSection;

        public DigSpotBNEligibility(Bot bot)
        {
            this.bot = bot;
            checkCooldown = new BotCooldown(bot, CheckFrames);
        }

        public DigSpotBN? GetEligibleBehavior()
        {
            if (!bot.isSmart || !character.CanUseItems() || !character.inventory.HasItem(ItemType.shovel) || !checkCooldown.IsReady())
            {
                return null;
            }
            checkCooldown.MarkChecked();

            WorldSection section = character.section;
            if (section.digSpots.Count == 0) return null;
            if (failedSpotsSection != section)
            {
                failedSpots.Clear();
                failedSpotsSection = section;
            }

            FdPoint center = character.GetCenterPos();
            GridCoords? bestSpot = null;
            GridCoords bestStandCoords = default;
            int bestDistance = int.MaxValue;
            foreach (GridCoords spot in section.digSpots)
            {
                FdPoint spotCenter = ShovelState.GetDigBlockCenter(spot);
                int dx = (spotCenter.x - center.x).abs.intVal;
                int dy = (spotCenter.y - center.y).abs.intVal;
                if (dx > Game.HalfClassicScreenW || dy > Game.HalfScreenH || dx + dy >= bestDistance) continue;
                if (failedSpots.TryGetValue(spot, out int skipUntil) && bot.updateFrame < skipUntil) continue;
                if (world.storm.IsGridCoordsInStorm(spot, section) || world.storm.IsPosOutsideNextSafeZone(spotCenter, section)) continue;
                if (BotDigger.GetStandCoords(bot, spot) is not GridCoords standCoords) continue;

                bestSpot = spot;
                bestStandCoords = standCoords;
                bestDistance = dx + dy;
            }
            if (bestSpot is not GridCoords target) return null;

            bot.BotLog($"DigSpotBN heading to dig up the spot at {target}");
            return new DigSpotBN(bot, target, new MoveBN(bot, bestStandCoords, section, debugReason: "dig spot"));
        }

        public void MarkFailed(GridCoords spot)
        {
            failedSpots[spot] = bot.updateFrame + FailedSpotSkipFrames;
            checkCooldown.MakeReady();
        }
    }

    public class DigSpotBN : BehaviorNode
    {
        readonly GridCoords spot;
        readonly MoveBN moveBN;
        readonly WorldSection section;
        readonly BotDigger digger;

        public DigSpotBN(Bot bot, GridCoords spot, MoveBN moveBN) : base(bot)
        {
            this.spot = spot;
            this.moveBN = moveBN;
            section = bot.character.section;
            digger = new BotDigger(bot, spot);
        }

        public override BehaviorInputs Update()
        {
            inputs.Clear();

            if (character.section != section)
            {
                status = BehaviorStatus.Aborted;
                return inputs;
            }

            // Dug up, by this bot or anyone else
            if (!section.digSpots.Contains(spot))
            {
                status = BehaviorStatus.Done;
                return inputs;
            }

            if (digger.TryAddInputs(inputs, moveBN.status == BehaviorStatus.Done)) return inputs;

            if (digger.UpdateGivenUp(moveBN))
            {
                bot.BotLog($"DigSpotBN gave up on the spot at {spot}");
                bot.digSpotBNEligibility.MarkFailed(spot);
                status = BehaviorStatus.Aborted;
                return inputs;
            }

            return moveBN.status == BehaviorStatus.Done ? inputs : moveBN.Update();
        }

        public override GridCoordsPathData? GetCurrentPathData()
        {
            return moveBN.GetCurrentPathData();
        }
    }
}
