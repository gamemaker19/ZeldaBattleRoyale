#region spec
// BOT PRIORITIZER SPEC: decides every bot's priority and whether it is "smart" or "dumb".
// Update this when making significant changes to bot prioritization.
//
// WHY
// Bot AI, pathfinding especially, is too expensive to run at full quality for ~99 bots at once. So only a handful
// of bots get the expensive, higher quality behaviors: the ones near the action (i.e. the ones a human is likely to
// see or fight), then the best equipped ones. Everyone else runs a cheaper "best effort" set. Priority is also used
// to stagger periodic bot work across frames so it doesn't all land on the same one. Finally, a goal of this
// prioritizer is to avoid both underpopulation and overpopulation at any given storm phase for consistent action
// and pacing. Even if we could make all bots smart with no perf repricussions, this would result in matches going
// from 100 bots to a handful very quickly (though the maps being too small for 100 players proper is another factor)
//
// WHEN
// Runs once per world step, over every character, after all characters have updated. Priority is recomputed
// from scratch every step. Smart/dumb status is re-evaluated every step too, but only changes under the
// hysteresis rules in step 7, so it stays stable while a bot hovers around the cutoff.
//
// ALGORITHM (each step)
// 1. Reset every bot's priority to int.MaxValue (the lowest).
// 2. For each human-controlled character (its player isn't a bot):
//    a. It should be smart, with priority 0. This only matters while a bot has taken over the character (F10
//       debug bot takeover), since otherwise its bot never runs. No hysteresis applies here.
//    b. It becomes a "human target position" if it's alive, or if it died within the last DeathCamGraceFrames
//       (15 seconds). The grace period keeps bots that were closing in on a player behaving naturally through
//       that player's death cam, instead of instantly losing interest.
// 3. If there are no human targets (every human is long dead, or the match is spectators only), the bot being
//    spectated is used as the one target instead, so the bots around what's on screen are smart. Online that's the
//    host's spectate target, since only the host runs bots. A new spectate target only takes over once it's been watched
//    for SpecAnchorFrames (1 second), so cycling through targets doesn't reshuffle the smart bots at each one. Until
//    then, and if the anchored bot is dead or not a bot, the storm's pathing target center is used. The spectated bot
//    itself is smart right away though, see step 7.
// 4. Work out whether the match is underpopulated or overpopulated (see POPULATION below).
// 5. Take every alive, non-destroyed bot and sort them into one ranking:
//    0. The master sword holder (MasterSwordTracker.GetHolder) and holders of a triforce found on the map
//       (TriforceTracker.IsFoundOnMapHolder, never a spawn item one), if they're bots, always rank first. They're also
//       always smart, see step 7, and permanently become hard difficulty (see BotDifficulties, unrelated to smartness).
//       So does every bot left once at most min(EndgameCount, half the match's characters) are alive, humans included. Neither applies to an "All X" difficulty setting.
//    a. "In range" bots first, closest first. In range means within SmartMaxRange (384px, ~1.5 screen widths) of
//       the bot's nearest human target, or DumbMinRange (480px) for a bot that's already smart, so a smart bot
//       hovering around the edge doesn't keep jumping between groups.
//    b. Then everyone else. Normally they're ordered by inventory score, best first (see INVENTORY SCORE below),
//       with distance breaking ties. When underpopulated, they're ordered by distance instead.
//    c. Remaining ties are broken by player id so the order is deterministic.
//    Distance is measured in main section (overworld) coordinates, so a bot inside a house or cave counts as being
//    where that interior sits on the overworld.
// 6. Each bot's priority is its index in that ranking (0 = first), its "rank".
// 7. Smart/dumb, with hysteresis so bots near a cutoff don't flip back and forth:
//    - smartBotCount comes from BotGovernor, which sizes it to what the bot input owner's machine keeps up with (10 at match
//      start, no cap). dumbRankThreshold is smartBotCount plus a band of max(4, 40%) of it (14 at 10).
//    - A dumb bot becomes smart when its rank < smartBotCount. When underpopulated, it also has to be in range.
//    - A smart bot becomes dumb when its rank >= dumbRankThreshold. When underpopulated, it also becomes dumb
//      when it's out of range.
//    - Human characters (F10 takeover, step 2a) have no rank or range checks.
//    - The master sword and found triforce holder bots are always smart, immediately: no rank, range or transition timing checks.
//      So is the spectated bot once no human is left to rank around (step 3), so switching to an idle bot shows it smart at once.
//      Leaving it demotes it through the normal rules.
//      So are master sword rushers (GetMasterSwordBNEligibility) while the sword is still in its pedestal, though they keep their normal rank.
//      And crystal rushers (CrystalBNEligibility) near their crystal (384px to enter, 480px to leave) and for 10 seconds after it bursts.
//    - Every bot in Gladiator is always smart the same way, since there are only a few of them.
//    - Moon pearl mode skips the underpopulated range requirement, so there are always up to smartBotCount smart bots.
//    - Ranks from smartBotCount to dumbRankThreshold keep whatever the bot currently is, so up to dumbRankThreshold bots can be smart at once.
//    - Every change needs MinFramesBetweenSmartTransitions (3 seconds) since the bot's last change, EXCEPT demotion
//      for rank >= dumbRankThreshold. That one is immediate so dumbRankThreshold is a hard cap on smart bots.
// 8. Debug overrides: Debug.forceDumbBots makes every bot dumb immediately, human takeover ones included.
//    Debug.forcedSmartBotCount pins smartBotCount, for reproducible perf comparisons.
//    Debug.forceSmartBots makes every bot smart immediately, with no rank, range or transition timing checks.
//    forceDumbBots wins if both are set.
//
// Dead or destroyed bots are skipped by steps 5-7. Their priority stays int.MaxValue and they keep the Bot (and
// status) they had when they were last alive. Note that a human takeover bot and the first ranked bot both get priority 0.
//
// INVENTORY SCORE
// BotInventoryManager.GetInventoryScore: the summed bot value of every held item, plus a little for rupees and
// arrows. Cached on the Bot and refreshed every InventoryScoreRefreshFrames (1 second, staggered by player id), which
// keeps short swings (e.g. picking up an item and tossing another right after) from reshuffling the ranking.
// Smart bots are the only ones that fight or pick up field items, so smart bots promoted this way tend to stay
// smart. That's intentional: the best equipped bots become the dangerous ones.
//
// HOW A CHANGE HAPPENS
// Just setting Bot.isSmart, in either direction, with no reset. The current BN keeps running, since it's still valid, just maybe
// not what the new mode would pick, and so does a pick already underway. A switch takes effect within a pick or two: a demoted bot's
// combat or item collecting is replaced, while BNs nothing below them can preempt (i.e. roaming, farming) run to completion, and a
// promoted bot picks combat ahead of everything. That keeps a switch seamless, and flip-flopping harmless, as long as isSmart is never
// stored in anything that outlives a BN and all bot state stays valid in either mode (see src/Engine/AGENTS.md).
//
// CONTROLLING POPULATION
// The "active" count is every alive, non-destroyed character, humans included.
// - Underpopulated: below MinActiveCountByCircle for the current storm circle. Far away smart bots would keep
//   killing each other off screen, so smartness is limited to in range bots.
// - Overpopulated: above MaxActiveCountByCircle for the current storm circle. Armed smart bots roam the map
//   (RoamBN) instead of going for chests or the storm center, hunting down other bots to thin the field out.
//   Any smart bot also roams the next circle, for dropped loot and enemies, once there are no chests left, regardless of population.
//
// WHAT PRIORITY IS USED FOR
// - BotUpdater: smart bots update first, by priority, so they're the last to be skipped when the frame runs out of time.
// - ThreadedBotWorkScheduler: every smart bot's pathfinding goes in a high priority queue that runs ahead of everyone else's.
//
// WHAT SMART VS DUMB CHANGES (a summary; search for isSmart for the full, current list)
// - Only smart bots fight (CombatBN), pick up field items (CollectItemBN) and roam (RoamBN). The master sword
//   (GetMasterSwordBN) is the exception: its rushers go for it smart or dumb, though they're made smart (step 7).
//   So are field items placed in the map (PlacedFieldItemBN) and dropped legendary items (LegendaryItemBN), which dumb bots
//   walk to and pick up too. A dumb bot that picks up a legendary item becomes smart as its holder (step 7).
// - Only smart bots look for movement shortcuts, like skipping nearby nav nodes or heading straight for a close
//   destination. Dumb bots follow their node path strictly, which keeps them on the cheap precomputed nav link
//   tile paths.
// - Dumb bots skip chests once they have an attacking weapon.
// - Dumb bots only flee the storm when they're actually in it or outside the next safe circle (EvadeStormBN). When there's
//   nothing better to do and they're safe, they hold position (HoldPositionBN) instead of heading for the storm
//   center.
#endregion

using Shared;

namespace Royale2D
{
    public class BotPrioritizer
    {
        // Sized to what this machine keeps up with, see BotGovernor
        int smartBotCount => Debug.main?.forcedSmartBotCount ?? world.botGovernor.smartBotCount;
        // Ranks from smartBotCount up to this keep whatever they are, so bots near the cutoff don't flip back and forth
        int dumbRankThreshold => smartBotCount + Math.Max(4, smartBotCount * 2 / 5);
        const int MinFramesBetweenSmartTransitions = 3 * 60;
        const int InventoryScoreRefreshFrames = 60;
        // In pixels, to the bot's nearest human target. Same enter/leave band idea as the rank thresholds
        const int SmartMaxRange = 384;
        const int DumbMinRange = 480;

        // Squared, in the same fixed point units as GetNearestHumanTargetDistanceSq
        const long SmartMaxRangeSq = (long)SmartMaxRange * SmartMaxRange * LongFd.IntScale;
        const long DumbMinRangeSq = (long)DumbMinRange * DumbMinRange * LongFd.IntScale;

        // How long a human player's last-known position keeps counting as a valid bot-priority target after they
        // die, so bots that were closing in on them keep behaving naturally through the player's death cam instead
        // of instantly losing interest.
        const int DeathCamGraceFrames = 15 * 60;
        const int SpecAnchorFrames = 60;

        // Once this many characters are left alive, humans included, or half the match's characters if that's fewer, every bot left becomes hard under Mixed difficulty
        const int EndgameCount = 4;

        // POPULATION
        // Active count bounds, see CONTROLLING POPULATION in the spec comment. One entry per storm circle, the last entry
        // covers every later circle. Index 0 is the first circle, which also covers the battle bus phase before it since
        // the map is full size for both (see GetCircleIndex). Max must stay above Min for every circle, or a match could
        // be underpopulated and overpopulated at once
        static readonly int[] MinActiveCountByCircle = [50, 25, 12, 6, 4, 2];
        static readonly int[] MaxActiveCountByCircle = [100, 50, 25, 12, 10, 5];

        public int activeCount { get; private set; }
        public int aliveBotCount { get; private set; }
        // Ranked bots that are smart now, which can differ from smartBotCount (range rules, hysteresis, legendary holders)
        public int currentSmartCount { get; private set; }
        public int minActiveCount { get; private set; }
        public int maxActiveCount { get; private set; }
        public bool isUnderpopulated { get; private set; }
        public bool isOverpopulated { get; private set; }

        readonly struct RankedBot
        {
            public readonly Character character;
            public readonly long distanceSq;
            public readonly bool inRange;
            public readonly int inventoryScore;
            public readonly bool holdsLegendaryItem;

            public RankedBot(Character character, long distanceSq, bool inRange, int inventoryScore, bool holdsLegendaryItem)
            {
                this.character = character;
                this.distanceSq = distanceSq;
                this.inRange = inRange;
                this.inventoryScore = inventoryScore;
                this.holdsLegendaryItem = holdsLegendaryItem;
            }
        }

        readonly World world;
        readonly NoAllocList<RankedBot> rankedBots = new();
        readonly NoAllocList<FdPoint> humanTargetPositions = new();
        readonly Comparison<RankedBot> compareRankedBots;
        List<FdPoint> currentHumanTargetPositions = new();
        // Local camera state, which is fine since smartness is bot state, only meaningful on the bot input owner
        Character? pendingSpecCharacter;
        int pendingSpecStartFrame;
        Character? anchoredSpecCharacter;
        // Set only while no human is left to rank around
        Character? spectatedBot;

        public BotPrioritizer(World world)
        {
            this.world = world;
            compareRankedBots = CompareRankedBots;
        }

        public void Update()
        {
            GetMasterSwordBNEligibility.ReleasePullJoiners(world);
            CrystalBNEligibility.AssignRushers(world);
            using var humanTargetPositionsContext = humanTargetPositions.Use();
            List<FdPoint> humanTargetPositionsResults = humanTargetPositionsContext.list;

            int aliveHumanCount = 0;
            aliveBotCount = 0;
            List<Character> characters = world.characters;
            for (int i = 0; i < characters.Count; i++)
            {
                Character character = characters[i];
                Bot bot = character.bot;
                bot.priority = int.MaxValue;

                if (character.IsAlive())
                {
                    bot.lastAliveFrame = world.frameNum;
                    if (!character.isDestroyed)
                    {
                        if (character.player.isBot) aliveBotCount++;
                        else aliveHumanCount++;
                    }
                }

                // Bot takeover case: make it the highest pri
                if (!character.player.isBot)
                {
                    ApplySmartness(bot, Debug.main?.forceDumbBots != true, 0);
                    bot.priority = 0;

                    if (character.IsAlive() || (bot.lastAliveFrame is int lastAliveFrame && world.frameNum - lastAliveFrame <= DeathCamGraceFrames))
                    {
                        humanTargetPositionsResults.Add(GetMainSectionPos(character));
                    }
                }
            }

            spectatedBot = null;
            if (humanTargetPositionsResults.Count == 0)
            {
                humanTargetPositionsResults.Add(GetNoHumanTargetPos());
            }

            currentHumanTargetPositions = humanTargetPositionsResults;

            int circleIndex = GetCircleIndex();
            minActiveCount = MinActiveCountByCircle[Math.Min(circleIndex, MinActiveCountByCircle.Length - 1)];
            maxActiveCount = MaxActiveCountByCircle[Math.Min(circleIndex, MaxActiveCountByCircle.Length - 1)];
            activeCount = aliveHumanCount + aliveBotCount;
            isUnderpopulated = activeCount < minActiveCount;
            isOverpopulated = activeCount > maxActiveCount;

            using var rankedBotsContext = rankedBots.Use();
            List<RankedBot> rankedBotsResults = rankedBotsContext.list;
            Character? masterSwordHolder = world.masterSwordTracker.GetHolder();
            bool isMixedDifficulty = world.GetBotDifficultySetting() == Shared.BotDifficulty.Mixed;
            bool isEndgame = activeCount <= Math.Min(EndgameCount, characters.Count / 2);
            for (int i = 0; i < characters.Count; i++)
            {
                Character character = characters[i];
                if (!character.player.isBot || character.isDestroyed || !character.IsAlive())
                {
                    continue;
                }

                bool holdsLegendaryItem = character == masterSwordHolder || world.triforceTracker.IsFoundOnMapHolder(character);
                // Permanent, even if the item is lost later. An "All X" difficulty setting is kept for every bot
                if ((holdsLegendaryItem || isEndgame) && isMixedDifficulty) character.botDifficulty = Shared.BotDifficulty.Hard;

                long distanceSq = GetNearestHumanTargetDistanceSq(character);
                bool inRange = distanceSq <= (character.bot.isSmart ? DumbMinRangeSq : SmartMaxRangeSq);
                rankedBotsResults.Add(new RankedBot(character, distanceSq, inRange, GetInventoryScore(character), holdsLegendaryItem));
            }

            rankedBotsResults.Sort(compareRankedBots);

            currentSmartCount = 0;
            for (int i = 0; i < rankedBotsResults.Count; i++)
            {
                RankedBot rankedBot = rankedBotsResults[i];
                Bot bot = rankedBot.character.bot;
                ApplySmartness(bot, ShouldBotBeSmart(rankedBot, i), i);
                bot.priority = i;
                if (bot.isSmart) currentSmartCount++;
            }
        }

        // See step 3 of the spec comment
        FdPoint GetNoHumanTargetPos()
        {
            Character spec = world.specCharacter;
            if (spec.player.isBot) spectatedBot = spec;
            if (spec != pendingSpecCharacter)
            {
                pendingSpecCharacter = spec;
                pendingSpecStartFrame = world.frameNum;
            }
            if (world.frameNum - pendingSpecStartFrame >= SpecAnchorFrames) anchoredSpecCharacter = spec;

            if (anchoredSpecCharacter is Character anchored && anchored.player.isBot && anchored.IsAlive() && !anchored.isDestroyed)
            {
                return GetMainSectionPos(anchored);
            }
            return world.storm.GetPathingTargetStormCenter();
        }

        // Storm phase 0 is the battle bus phase and phase 1 is the first circle. Both share circle index 0, since the map is full size for both
        int GetCircleIndex()
        {
            return Math.Max(0, world.storm.stormPhase - 1);
        }

        int GetInventoryScore(Character character)
        {
            Bot bot = character.bot;
            if (bot.cachedInventoryScore == null || (world.frameNum + character.playerId) % InventoryScoreRefreshFrames == 0)
            {
                bot.cachedInventoryScore = bot.inventoryManager.GetInventoryScore();
            }

            return bot.cachedInventoryScore.Value;
        }

        bool ShouldBotBeSmart(RankedBot rankedBot, int rank)
        {
            if (Debug.main?.forceDumbBots == true)
            {
                return false;
            }

            // Immediate and unconditional, like human takeover characters. Gladiator has at most a few bots, so the perf budget
            // isn't a concern, and out of range dumb bots never fight, which could stall a bot-only arena
            if (rankedBot.holdsLegendaryItem || rankedBot.character == spectatedBot || Debug.main?.forceSmartBots == true || world.IsGladiator())
            {
                return true;
            }

            // Only smart bots fight, and a rusher that can't fight anyone it meets at the pedestal would just give it away. Skips the budget, which is
            // fine since the only rushers past the few picked at match start were already smart when they joined
            if (GetMasterSwordBNEligibility.IsActiveRusher(rankedBot.character))
            {
                return true;
            }

            // Likewise for crystal rushers close to their crystal, who'd otherwise break it and leave the loot behind
            if (rankedBot.character.bot.crystalBNEligibility.ShouldBeSmart())
            {
                return true;
            }

            // Moon pearl mode's storm never shrinks to draw bots together, so far away smart bots are needed to go for pearls and fight over them
            bool requiresRange = isUnderpopulated && !world.IsMoonPearlMode();

            Bot bot = rankedBot.character.bot;
            if (bot.isSmart)
            {
                // Not gated, so dumbRankThreshold is a hard cap on smart bots, and a cut from the governor takes effect right away
                if (rank >= dumbRankThreshold)
                {
                    return false;
                }

                return !(requiresRange && !rankedBot.inRange && CanTransition(bot));
            }

            return rank < smartBotCount && (!requiresRange || rankedBot.inRange) && CanTransition(bot);
        }

        bool CanTransition(Bot bot)
        {
            return bot.lastSmartTransitionFrame is not int lastTransitionFrame || world.frameNum - lastTransitionFrame >= MinFramesBetweenSmartTransitions;
        }

        void ApplySmartness(Bot bot, bool shouldBeSmart, int rank)
        {
            if (bot.isSmart == shouldBeSmart) return;
            bot.isSmart = shouldBeSmart;
            bot.lastSmartTransitionFrame = world.frameNum;
            bot.BotLog($"Became {(shouldBeSmart ? "smart" : "dumb")} (rank {rank})");
        }

        // See step 5 of the spec comment
        int CompareRankedBots(RankedBot a, RankedBot b)
        {
            if (a.holdsLegendaryItem != b.holdsLegendaryItem)
            {
                return a.holdsLegendaryItem ? -1 : 1;
            }

            if (a.inRange != b.inRange)
            {
                return a.inRange ? -1 : 1;
            }

            if (!a.inRange && !isUnderpopulated)
            {
                int scoreCompare = b.inventoryScore.CompareTo(a.inventoryScore);
                if (scoreCompare != 0)
                {
                    return scoreCompare;
                }
            }

            int distanceCompare = a.distanceSq.CompareTo(b.distanceSq);
            if (distanceCompare != 0)
            {
                return distanceCompare;
            }

            return a.character.player.id.CompareTo(b.character.player.id);
        }

        long GetNearestHumanTargetDistanceSq(Character character)
        {
            FdPoint pos = GetMainSectionPos(character);
            long nearestDistanceSq = long.MaxValue;
            for (int i = 0; i < currentHumanTargetPositions.Count; i++)
            {
                long distanceSq = pos.SqeuDistanceTo(currentHumanTargetPositions[i]).internalVal;
                if (distanceSq < nearestDistanceSq)
                {
                    nearestDistanceSq = distanceSq;
                }
            }

            return nearestDistanceSq;
        }

        FdPoint GetMainSectionPos(Character character)
        {
            return character.section.GetMainSectionPos(character.GetCenterPos());
        }
    }
}
