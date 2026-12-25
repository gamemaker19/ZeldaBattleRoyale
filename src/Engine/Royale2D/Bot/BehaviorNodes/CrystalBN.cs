using Pathfinding;
using Shared;

namespace Royale2D
{
    // Crystal drops as bots remember them. A burst crystal stays on their minds for a while, since its loot can still be lying around,
    // and to each bot it still seems to be there until it comes close enough to see it isn't (CrystalBNEligibility.KnowsIsGone).
    // Bot state, only meaningful on the bot input owner
    public class BotCrystalMemory
    {
        const int BurstMemoryFrames = 30 * 60;

        public readonly List<CrystalDropSite> sites = [];
        // When each burst site was first seen gone, in world time
        readonly Dictionary<CrystalDropSite, int> burstFrames = [];

        // Sites are announced well before they drop, so checking every so often never misses one
        public void Update(World world, CrystalDropSpawner spawner)
        {
            foreach (CrystalDropSite site in spawner.sites)
            {
                if (!sites.Contains(site)) sites.Add(site);
            }

            for (int i = sites.Count - 1; i >= 0; i--)
            {
                CrystalDropSite site = sites[i];
                // Not gone but no longer announced, i.e. cleared by a test scenario
                if (!site.isGone)
                {
                    if (!spawner.sites.Contains(site)) sites.RemoveAt(i);
                    continue;
                }

                if (!burstFrames.TryGetValue(site, out int burstFrame))
                {
                    burstFrames[site] = world.frameNum;
                }
                else if (world.frameNum - burstFrame >= BurstMemoryFrames)
                {
                    burstFrames.Remove(site);
                    sites.RemoveAt(i);
                }
            }
        }

        public void Clear()
        {
            sites.Clear();
            burstFrames.Clear();
        }
    }

    // Crystal drops are there to pull players together after the early looting, rather than everyone settling in somewhere for the rest
    // of the match. Each announced crystal recruits its own rushers (AssignRushers): the closest eligible bots, up to a quota that grows with
    // the bots still alive, filling whichever crystal has the fewest first so none is left alone. Rushers head for the landing spot as soon
    // as it shows, wait there for it to drop, and break it open, while CombatBN, which ranks above, turns their arrival into a fight. Smart
    // bots that aren't rushing also grab a landed crystal close by when nothing more pressing comes up. A burst crystal stays a target for
    // a while, see BotCrystalMemory
    public class CrystalBNEligibility
    {
        const int AssignIntervalFrames = 30;
        const int BotsPerRusher = 10;
        const int MinRushersPerSite = 2;
        const int MaxRushersPerSite = 3;
        const int MaxSites = 16;
        // Straight line, in main section pixels. A crystal that's been down a while widens it, so it's never left alone for long
        const int MaxRushDistance = 1600;
        const int NeglectedRushDistance = 3200;
        const int NeglectedFrames = 20 * 60;
        // Unarmed bots are picked as if this much farther away, so rushers tend to show up able to fight
        const int UnarmedDistancePenalty = 400;
        const int GrabDistance = 384;
        const int SkipFrames = 10 * 60;
        // A rusher is smart within SmartEnterRange of its crystal until past SmartLeaveRange, so one hovering at the edge doesn't flip back
        // and forth, and for a while after it bursts to pick up the loot. Only smart bots fight and collect items
        const int SmartEnterRange = 384;
        const int SmartLeaveRange = 480;
        const int LootGraceFrames = 10 * 60;

        // Bot state, only meaningful on the bot input owner like everything else here. Runs on world time since it covers every bot
        public static void AssignRushers(World world)
        {
            if (world.crystalDropSpawner is not CrystalDropSpawner spawner || world.frameNum % AssignIntervalFrames != 0 || !world.IsOfflineOrBotInputOwner()) return;
            world.botCrystalMemory.Update(world, spawner);
            List<CrystalDropSite> sites = world.botCrystalMemory.sites;
            int siteCount = Math.Min(sites.Count, MaxSites);
            Span<int> rusherCounts = stackalloc int[MaxSites];

            int aliveBots = 0;
            foreach (Character character in world.characters)
            {
                if (!character.IsBotOrTakeover()) continue;
                CrystalBNEligibility eligibility = character.bot.crystalBNEligibility;
                if (character.isDestroyed || !character.IsAlive())
                {
                    eligibility.rushSite = null;
                    continue;
                }
                aliveBots++;
                if (eligibility.rushSite is not CrystalDropSite rushSite) continue;
                int siteIndex = sites.IndexOf(rushSite);
                if (siteIndex == -1) eligibility.ReleaseRushSite("forgot about its crystal");
                else if (eligibility.KnowsIsGone(rushSite)) eligibility.ReleaseRushSite("its crystal burst");
                else if (IsInStorm(world, rushSite)) eligibility.ReleaseRushSite("its crystal is in the storm");
                else if (GetMasterSwordBNEligibility.IsActiveRusher(character)) eligibility.ReleaseRushSite("rushing the master sword instead");
                else if (siteIndex < siteCount) rusherCounts[siteIndex]++;
            }

            int quota = Math.Clamp(aliveBots / BotsPerRusher, MinRushersPerSite, MaxRushersPerSite);
            for (int i = 0; i < siteCount; i++)
            {
                if (IsInStorm(world, sites[i])) rusherCounts[i] = quota;
            }
            while (true)
            {
                int neediest = -1;
                for (int i = 0; i < siteCount; i++)
                {
                    if (rusherCounts[i] >= quota) continue;
                    // Live crystals first, since a burst one's rushers were let go once they saw it's gone, and then the one with the fewest
                    if (neediest == -1 || (sites[i].isGone != sites[neediest].isGone ? !sites[i].isGone : rusherCounts[i] < rusherCounts[neediest])) neediest = i;
                }
                if (neediest == -1) return;

                if (FindClosestCandidate(world, sites[neediest]) is not Character recruit)
                {
                    // Nobody left in range, so stop filling it this pass
                    rusherCounts[neediest] = quota;
                    continue;
                }
                recruit.bot.crystalBNEligibility.TakeRushSite(sites[neediest]);
                rusherCounts[neediest]++;
            }
        }

        // Rushing ranks above evading the storm, so a crystal a later circle swallowed would pull rushers to their deaths
        static bool IsInStorm(World world, CrystalDropSite site)
        {
            return world.storm.IsPosInStorm(site.currentPos, site.currentSection);
        }

        static Character? FindClosestCandidate(World world, CrystalDropSite site)
        {
            // Not for a burst one, whose memory would run out before rushers from that far could get there
            bool neglected = !site.isIncoming && !site.isGone && world.frameNum - site.droppedFrame >= NeglectedFrames;
            int maxDistance = neglected ? NeglectedRushDistance : MaxRushDistance;
            FdPoint sitePos = site.currentSection.GetMainSectionPos(site.currentPos);
            Character? best = null;
            int bestScore = int.MaxValue;
            foreach (Character character in world.characters)
            {
                if (!IsRushCandidate(character, site)) continue;
                int distance = character.section.GetMainSectionPos(character.GetCenterPos()).DistanceTo(sitePos).intVal;
                if (distance > maxDistance) continue;
                int score = distance + (character.bot.inventoryManager.HasAttackingWeapon() ? 0 : UnarmedDistancePenalty);
                if (score < bestScore)
                {
                    best = character;
                    bestScore = score;
                }
            }
            return best;
        }

        // Squad followers go wherever their lead goes, and master sword rushers already have somewhere to be
        static bool IsRushCandidate(Character character, CrystalDropSite site)
        {
            if (!character.IsBotOrTakeover() || character.isDestroyed || !character.IsAlive() || !character.battleBusData.dropped) return false;
            CrystalBNEligibility eligibility = character.bot.crystalBNEligibility;
            if (eligibility.rushSite != null || eligibility.IsSkipped(site) || eligibility.KnowsIsGone(site)) return false;
            return !GetMasterSwordBNEligibility.IsSquadFollower(character) && !GetMasterSwordBNEligibility.IsActiveRusher(character);
        }

        readonly Bot bot;
        readonly NoAllocList<NavMeshNode> nodePath = new();
        readonly BotCooldown checkCooldown;
        // Crystals the bot couldn't get to or activate, left for others for a while, in bot time
        readonly Dictionary<CrystalDropSite, int> skippedUntilFrame = [];
        // Burst crystals the bot has seen are gone. Never pruned, like skippedUntilFrame
        readonly HashSet<CrystalDropSite> knownGoneSites = [];
        public CrystalDropSite? rushSite { get; private set; }
        bool nearRushSite;
        // In world time, since BotPrioritizer checks it whether or not the bot updates
        int lootGraceEndFrame;

        Character character => bot.character;

        public CrystalBNEligibility(Bot bot)
        {
            this.bot = bot;
            checkCooldown = new BotCooldown(bot, 15);
        }

        // Called by BotPrioritizer every frame. Skips the smart budget like master sword rushers do, which BotGovernor makes up for
        public bool ShouldBeSmart()
        {
            if (rushSite is CrystalDropSite site)
            {
                FdPoint pos = character.section.GetMainSectionPos(character.GetCenterPos());
                int distance = pos.DistanceTo(site.currentSection.GetMainSectionPos(site.currentPos)).intVal;
                nearRushSite = distance <= (nearRushSite ? SmartLeaveRange : SmartEnterRange);
            }
            else nearRushSite = false;
            return nearRushSite || bot.world.frameNum < lootGraceEndFrame;
        }

        void TakeRushSite(CrystalDropSite site)
        {
            rushSite = site;
            bot.BotLog($"Rushing the crystal {(site.isIncoming ? "dropping" : "down")} at {site.currentSection.name} {site.currentPos}");
        }

        void ReleaseRushSite(string reason)
        {
            if (nearRushSite && rushSite?.isGone == true) lootGraceEndFrame = bot.world.frameNum + LootGraceFrames;
            nearRushSite = false;
            rushSite = null;
            bot.BotLog($"No longer rushing a crystal: {reason}");
        }

        // Never pruned, since a match only drops a few dozen crystals at most
        public void Skip(CrystalDropSite site, string reason)
        {
            skippedUntilFrame[site] = bot.updateFrame + SkipFrames;
            if (rushSite == site) ReleaseRushSite(reason);
            else bot.BotLog($"Skipping a crystal: {reason}");
        }

        bool IsSkipped(CrystalDropSite site)
        {
            return skippedUntilFrame.TryGetValue(site, out int untilFrame) && bot.updateFrame < untilFrame;
        }

        // A burst crystal still seems to be there until the bot is in the same section and about a screen away from it, where it would see
        // it's gone
        public bool KnowsIsGone(CrystalDropSite site)
        {
            if (!site.isGone) return false;
            if (knownGoneSites.Contains(site)) return true;

            FdPoint delta = character.GetCenterPos() - site.currentPos;
            if (character.section != site.currentSection || delta.x.abs.intVal > Game.ClassicScreenW / 2 || delta.y.abs.intVal > Game.ScreenH / 2) return false;

            knownGoneSites.Add(site);
            bot.BotLog($"Saw the crystal at {site.currentSection.name} {site.currentPos} is gone");
            return true;
        }

        public async ValueTask<CrystalBN?> GetRushBehaviorAsync()
        {
            if (rushSite is not CrystalDropSite site) return null;
            if (KnowsIsGone(site))
            {
                ReleaseRushSite("its crystal burst");
                return null;
            }
            return await GetBehaviorForSiteAsync(site, isRush: true);
        }

        // Smart bots only, since dumb ones don't pick up the loot
        public async ValueTask<CrystalBN?> GetGrabBehaviorAsync()
        {
            if (!bot.isSmart || rushSite != null || bot.world.crystalDropSpawner == null) return null;

            FdPoint pos = character.section.GetMainSectionPos(character.GetCenterPos());
            CrystalDropSite? closest = null;
            int closestDistance = GrabDistance;
            foreach (CrystalDropSite site in bot.world.botCrystalMemory.sites)
            {
                if (site.crystal is not CrystalDrop crystal || IsSkipped(site) || IsInStorm(bot.world, site)) continue;
                // One being broken by someone else can't be grabbed, while a burst one is still worth checking until the bot sees it's gone
                if (site.isGone ? KnowsIsGone(site) : !crystal.CanBeBroken()) continue;
                int distance = pos.DistanceTo(crystal.section.GetMainSectionPos(crystal.pos)).intVal;
                if (distance <= closestDistance)
                {
                    closest = site;
                    closestDistance = distance;
                }
            }
            return closest != null ? await GetBehaviorForSiteAsync(closest, isRush: false) : null;
        }

        async ValueTask<CrystalBN?> GetBehaviorForSiteAsync(CrystalDropSite site, bool isRush)
        {
            if (bot.behaviorNode is CrystalBN current && current.site == site && !current.IsDoneOrAborted()) return current;
            if (!checkCooldown.IsReady()) return null;
            checkCooldown.MarkChecked();
            return await CreateBNAsync(site, isRush);
        }

        async ValueTask<CrystalBN?> CreateBNAsync(CrystalDropSite site, bool isRush)
        {
            NavMeshNode? startNode = await bot.FindClosestNodeToCharacterAsync();
            if (startNode == null || KnowsIsGone(site)) return null;

            WorldSectionLayer layer = site.currentSection.baseLayer;
            FdPoint destPos = site.currentPos;
            GridCoords destCoords = bot.GetPathfindingGridCoords(layer, new GridCoords(destPos.y.intVal / 8, destPos.x.intVal / 8));
            NavMeshNode? endNode = await layer.FindClosestNodeAsync(bot, bot.pathfinder, "FindClosestNodeToCrystal", destCoords, Bot.FindClosestNodeToSquadLeadMaxVisitedTiles);
            if (endNode == null)
            {
                Skip(site, $"no nav mesh node near it at {layer.section.name} {destCoords}");
                return null;
            }

            using var nodePathContext = nodePath.Use();
            List<NavMeshNode> nodePathResults = nodePathContext.list;
            await new NodePathfinder(bot.world.pathfinderNoAllocObjectPool.BorrowNodePathfinderNoAllocCache()).FindBestPathAsync(bot, "CrystalBN", nodePathResults, startNode, endNode, bot.GetPathfindingCostToNode, isLinkPathable: bot.IsNavMeshLinkWalkable);
            if (nodePathResults.Count == 0)
            {
                Skip(site, $"no path to it at {layer.section.name} {destCoords}");
                return null;
            }
            if (StormCenterPathing.CanCling(bot) && !StormCenterPathing.IsRouteSurvivable(bot, "CrystalBN", nodePathResults, destCoords, layer.section))
            {
                Skip(site, $"no survivable path to it at {layer.section.name} {destCoords}");
                return null;
            }

            var moveBN = new MoveBN(bot, nodePathResults, destinationGridCoords: destCoords, destinationSection: layer.section, debugReason: isRush ? "crystal rush" : "crystal grab");
            return new CrystalBN(bot, site, isRush, moveBN, layer.section, destPos);
        }
    }

    // Goes to a crystal drop's landing spot (or wherever the crystal is now), waits for it to drop, and activates it
    public class CrystalBN : BehaviorNode
    {
        const int MaxActivateFrames = 120;
        const int MoveToCrystalThreshold = 2;
        // A crystal this far off where the path led, i.e. dropped by a breaker who was cut short, gets a new path
        const int RepathDistance = 24;

        public readonly CrystalDropSite site;
        public readonly bool isRush;
        readonly MoveBN moveBN;
        readonly WorldSection destSection;
        readonly FdPoint destPos;
        int activateFrames;

        public CrystalBN(Bot bot, CrystalDropSite site, bool isRush, MoveBN moveBN, WorldSection destSection, FdPoint destPos) : base(bot)
        {
            this.site = site;
            this.isRush = isRush;
            this.moveBN = moveBN;
            this.destSection = destSection;
            this.destPos = destPos;
        }

        // The eligibility only hands back a new one when it should replace the current one
        public override int TiebreakPriorityNew() => -1;

        public override BehaviorInputs Update()
        {
            inputs.Clear();

            if (bot.crystalBNEligibility.KnowsIsGone(site) || (isRush && bot.crystalBNEligibility.rushSite != site) || site.currentSection != destSection || site.currentPos.DistanceTo(destPos) > RepathDistance)
            {
                status = BehaviorStatus.Done;
                return inputs;
            }
            if (character.charState is CrystalBreakState) return inputs;

            if (moveBN.status != BehaviorStatus.Done)
            {
                BehaviorInputs moveInputs = moveBN.Update();
                if (moveBN.status == BehaviorStatus.Aborted)
                {
                    bot.crystalBNEligibility.Skip(site, "couldn't reach it");
                    status = BehaviorStatus.Aborted;
                }
                return moveInputs;
            }

            // Otherwise waits on the spot for it to land, or for someone else's break to end
            if (site.crystal is CrystalDrop crystal && crystal.CanBeBroken()) AddActivateInputs(crystal);
            return inputs;
        }

        void AddActivateInputs(CrystalDrop crystal)
        {
            if (character.charState is not IdleState idleState) return;

            activateFrames++;
            if (activateFrames > MaxActivateFrames)
            {
                bot.crystalBNEligibility.Skip(site, "couldn't activate it");
                status = BehaviorStatus.Aborted;
                return;
            }

            if (idleState.GetPotentialAction() is PotentialAction action && action.IsBreakingCrystal(crystal))
            {
                // CancelCrystalBreakReflex would only back out of it again
                if (!CancelCrystalBreakReflex.IsEnemyWithin(bot, CancelCrystalBreakReflex.EnemyRange)) inputs.pressed.Add(Control.Action);
                return;
            }

            FdPoint delta = bot.GetCurrentOrPredictedCenterPos().DirTo(crystal.pos);
            if (delta.x < -MoveToCrystalThreshold) inputs.held.Add(Control.Left);
            else if (delta.x > MoveToCrystalThreshold) inputs.held.Add(Control.Right);
            if (delta.y < -MoveToCrystalThreshold) inputs.held.Add(Control.Up);
            else if (delta.y > MoveToCrystalThreshold) inputs.held.Add(Control.Down);
        }

        public override GridCoordsPathData? GetCurrentPathData()
        {
            return moveBN.GetCurrentPathData();
        }
    }
}
