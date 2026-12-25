using Shared;

namespace Royale2D
{
    public enum BotDeathType
    {
        // Died to the storm out of combat while there was still a safe zone to be in
        StormDeath,
        // Died to the storm within CombatRecentFrames of fighting, dodging or being hit. Not flagged, since fights muddle it
        StormDeathInCombat,
        // Stood still out of combat while in the storm, or outside the next circle as it shrinks or is about to
        StormIdle,
        // Moon pearl mode: died to the storm after the pearl ran out
        PearlDeath,
        // Moon pearl mode: stood still out of combat while low on pearl, other than waiting right at a pearl or a drop that lands in time
        PearlIdle,
        // Moon pearl mode: very low on pearl, out of combat, with a pearl on the ground nearby, and not going for any pearl
        PearlNeglect,
        // Moon pearl mode: low on pearl and out of combat, heading for a pearl target but staying around one spot
        PearlStall,
    }

    public class BotDeathIncident
    {
        public required BotDeathType type;
        public required string botName;
        public required string storyFileName;
        // The start of what led to it, i.e. entering the storm or starting to stand still
        public required int sinceFrame;
        public required int frame;
        public int? endFrame;
        public required bool isFlagged;
        // Why it's flagged or not, in a few words
        public required string verdict;
        public required List<string> details;
        // Characters alive when it was recorded, the bot itself included
        public required int aliveCount;

        public string Describe()
        {
            return $"{type} bot=\"{botName}\" at {BotDeathReport.Time(frame)} (since {BotDeathReport.Time(sinceFrame)}, {aliveCount} alive) {verdict}";
        }
    }

    // Watches every bot in a whole match and records storm deaths, moon pearl deaths and standing still as the storm closes in, with
    // enough context to judge them from the report. Only reads the world. Call Update once per world frame. All thresholds are here
    public class BotDeathTracker
    {
        // Below this the safe zone can't hold everyone, so a storm death there is only flagged if the bot also stood still in the storm.
        // Standing still counts as long as there's any safe zone, since even a final circle is usually a short walk away
        const int MinAvoidableRadius = 24;
        const int CombatRecentFrames = 10 * 60;
        // A bot that chose to cling to safe ground this recently, with no survivable route to the next circle, is waiting it out on purpose
        const int ClingRecentFrames = 10 * 60;
        // Leaving the storm for less than this and coming back continues the same stint, so bouncing along the edge counts as one
        const int StintMergeFrames = 2 * 60;
        const int IdleFrames = 3 * 60;
        const int IdleRadius = 12;
        // Outside the next circle this close to its shrink starting, a bot should already be heading in
        const int IdleWaitLeftFrames = 15 * 60;
        const int BehaviorHistoryCount = 48;
        const int BehaviorHistoryReportFrames = 45 * 60;
        // Moon pearl mode: at this many seconds left, a pearl the bot could walk to in under half its remaining time should have been gone for
        const int PearlCriticalSeconds = Inventory.MoonPearlCriticalSeconds;
        const float PearlReachSafetyRatio = 0.5f;
        // Below this many seconds, standing still out of combat is a mistake. Bots start putting pearls first at the same point (BotItemInfos.IsLowOnMoonPearl)
        const int PearlLowSeconds = 40;
        // At or below this many seconds, a pearl on the ground within PearlNeglectRadius should be the bot's target within PearlNeglectFrames
        const int PearlNeglectSeconds = 20;
        const int PearlNeglectFrames = 5 * 60;
        // Straight line in main section pixels, about two screens
        const int PearlNeglectRadius = Game.ClassicScreenW * 2;
        // Close enough to its pearl target to count as waiting at it
        const int PearlWaitRadius = 24;
        // Heading for a pearl target but staying within PearlStallRadius of one spot for PearlStallFrames. Going by distance to the target
        // alone flagged every winding path, since straight line distance can grow while walking around something
        const int PearlStallRadius = 32;
        const int PearlStallFrames = 3 * 60;
        // Waiting this close to a drop that hasn't landed yet is fine, since bots stand at the nearest nav node rather than right on it
        const int PearlDropWaitRadius = 64;

        public readonly World world;
        public readonly List<BotDeathIncident> incidents = [];
        public readonly List<BotDeathIncident> newIncidents = [];
        public readonly Dictionary<DamagerType, int> deathsByCause = [];
        public int deaths;
        public int stormDeaths;
        readonly Dictionary<Character, Track> tracks = [];

        Storm storm => world.storm;

        // See BotDeathConfig.alive
        readonly int? maxAliveToFlag;

        public BotDeathTracker(World world, int? maxAliveToFlag)
        {
            this.world = world;
            this.maxAliveToFlag = maxAliveToFlag;
        }

        // Including the bot an incident is about, even on the frame it dies
        int CountAlive()
        {
            return world.characters.Count(chr => !chr.isDestroyed && chr.battleBusData.dropped && chr.IsAlive());
        }

        public void Update()
        {
            newIncidents.Clear();
            foreach (Character chr in world.characters)
            {
                if (!chr.player.isBot || chr.isDestroyed || !chr.battleBusData.dropped) continue;
                if (!tracks.TryGetValue(chr, out Track? track))
                {
                    track = new Track(chr);
                    tracks[chr] = track;
                }

                if (chr.IsDying())
                {
                    if (!track.wasDying) OnDeath(track);
                    track.wasDying = true;
                    EndIdle(track);
                    track.stintStartFrame = null;
                    continue;
                }
                track.wasDying = false;

                string behavior = chr.bot.behaviorNode?.GetType().Name ?? "None";
                track.RecordBehavior(world.frameNum, behavior);
                if (behavior is nameof(CombatBN) or nameof(DodgeBN)) track.lastCombatFrame = world.frameNum;

                if (world.IsMoonPearlMode())
                {
                    UpdatePearl(track);
                    UpdatePearlIdle(track, behavior);
                    UpdatePearlNeglect(track, behavior);
                    UpdatePearlStall(track);
                }
                else
                {
                    UpdateStint(track, behavior);
                    UpdateIdle(track, behavior);
                }
            }
        }

        bool HasSafeZone() => !storm.isBattleBusPhase && storm.currentStormCircle.radius > 0;

        bool IsInCombatRecently(Track track)
        {
            return track.lastCombatFrame >= world.frameNum - CombatRecentFrames
                || track.character.damagableComponent.lastHitByEnemyFrame >= world.frameNum - CombatRecentFrames;
        }

        static FdPoint GetMainPos(WorldSection section, FdPoint pos) => section.name == "main" ? pos : section.GetMainSectionPos(pos);

        static FdPoint GetMainPos(Character chr) => GetMainPos(chr.section, chr.GetCenterPos());

        // Pixels outside the circle's edge, negative inside
        static int GetEdgeDist(Character chr, StormCircle circle) => (GetMainPos(chr).DistanceTo(circle.center) - circle.radius).intVal;

        string DescribeStorm(Character chr)
        {
            string timing = storm.isShrinking ? $"shrinking, {storm.stormTimeInSeconds}s left" : $"waiting, shrink in {storm.stormTimeInSeconds}s";
            return $"storm phase {storm.stormPhase} ({timing}), safe radius {storm.currentStormCircle.radius.intVal}px. " +
                $"Bot is {GetEdgeDist(chr, storm.currentStormCircle)}px outside the safe edge and {GetEdgeDist(chr, storm.nextStormCircle)}px outside the next circle's edge (negative is inside)";
        }

        bool IsClingingRecently(Character chr)
        {
            return chr.bot.lastClingWorldFrame is int clingFrame && world.frameNum - clingFrame <= ClingRecentFrames;
        }

        static string DescribePlace(Character chr)
        {
            return $"{chr.pos.y.intVal / 8},{chr.pos.x.intVal / 8},{chr.section.name}";
        }

        void UpdateStint(Track track, string behavior)
        {
            Character chr = track.character;
            int frame = world.frameNum;
            if (!HasSafeZone() || !storm.IsPosUnderStormEffect(chr.pos, chr.section))
            {
                if (track.stintStartFrame != null && (!HasSafeZone() || frame - track.stintLastInFrame > StintMergeFrames)) track.stintStartFrame = null;
                return;
            }

            track.stintLastInFrame = frame;
            if (track.stintStartFrame != null) return;
            track.stintStartFrame = frame;
            track.stoodStillInStint = false;
            track.stintEntry = $"entered the storm at {BotDeathReport.Time(frame)} in {behavior} at {DescribePlace(chr)}, " +
                $"{GetEdgeDist(chr, storm.currentStormCircle)}px outside the safe edge, hp {chr.health.value}/{chr.health.maxValue}, " +
                $"{(IsInCombatRecently(track) ? "in combat" : "out of combat")}";
        }

        // Standing still, out of combat, while in the storm, or outside the next circle once it's shrinking or about to. Catches a bot that
        // finished something (or is in a behavior that waits) and doesn't head for the safe zone
        void UpdateIdle(Track track, string behavior)
        {
            Character chr = track.character;
            int frame = world.frameNum;
            bool inStorm = storm.IsPosUnderStormEffect(chr.pos, chr.section);
            bool outsideNext = GetEdgeDist(chr, storm.nextStormCircle) > 0;
            // Not in a safe zone under MinAvoidableRadius, where every bot crowds in and can barely move, even in the storm
            bool shouldMove = HasSafeZone() && storm.currentStormCircle.radius >= MinAvoidableRadius && !IsInCombatRecently(track) && !IsClingingRecently(chr)
                && (inStorm || (outsideNext && (storm.isShrinking || storm.stormTimeInFrames <= IdleWaitLeftFrames)));
            if (!IsStandingStillTooLong(track, shouldMove)) return;
            if (inStorm) track.stoodStillInStint = true;
            if (track.idleIncident != null) return;

            track.idleIncident = AddIncident(track, BotDeathType.StormIdle, track.idleSinceFrame, true, "standing still while the storm closes in",
            [
                $"Stood still at {DescribePlace(chr)} from {BotDeathReport.Time(track.idleSinceFrame)} in {behavior}, out of combat, " +
                    $"{(inStorm ? "inside the storm" : "outside the next circle")}, hp {chr.health.value}/{chr.health.maxValue}",
                $"At {BotDeathReport.Time(frame)}: {DescribeStorm(chr)}",
                $"charState={chr.charState.GetType().Name}",
            ]);
        }

        // True once the bot has stayed within IdleRadius for IdleFrames while shouldMove held the whole time
        bool IsStandingStillTooLong(Track track, bool shouldMove)
        {
            Character chr = track.character;
            bool still = track.idleSection == chr.section && Math.Abs(chr.pos.x.intVal - track.idleX) <= IdleRadius && Math.Abs(chr.pos.y.intVal - track.idleY) <= IdleRadius;
            if (shouldMove && still) return world.frameNum - track.idleSinceFrame >= IdleFrames;

            EndIdle(track);
            track.idleSection = chr.section;
            track.idleX = chr.pos.x.intVal;
            track.idleY = chr.pos.y.intVal;
            track.idleSinceFrame = world.frameNum;
            return false;
        }

        void EndIdle(Track track)
        {
            if (track.idleIncident == null) return;
            track.idleIncident.endFrame = world.frameNum;
            track.idleIncident.details.Add($"Stood still for {(world.frameNum - track.idleIncident.sinceFrame) / 60f:0.0}s in total");
            track.idleIncident = null;
        }

        void UpdatePearl(Track track)
        {
            Character chr = track.character;
            int heldSeconds = GetHeldPearlSeconds(chr);
            if (heldSeconds > PearlCriticalSeconds)
            {
                track.pearlCriticalNote = null;
                return;
            }
            if (track.pearlCriticalNote != null || heldSeconds <= 0) return;

            FieldItem? nearest = GetNearestPearl(chr, out int dist);
            int reachPixels = (chr.speed * (heldSeconds * Inventory.MoonPearlFramesPerQuantity)).intVal;
            // A pearl another bot is closer to is likely theirs, which made early mass run outs (everyone's first pearl at once) look stupid
            int closerBots = nearest == null ? 0 : CountCloserBots(chr, nearest, dist);
            track.pearlCriticalReachable = nearest != null && dist <= reachPixels * PearlReachSafetyRatio && closerBots == 0;
            track.pearlCriticalNote = $"At {BotDeathReport.Time(world.frameNum)} the pearl hit {heldSeconds}s left at {DescribePlace(chr)} in {track.lastBehavior}: " +
                $"{world.moonPearlTracker.fieldItems.Count} pearls on the ground, nearest {(nearest == null ? "none" : $"{dist}px away in a straight line, {closerBots} bots closer to it")}, " +
                $"about {reachPixels}px walkable in the time left. Target: {DescribePearlTarget(chr)}";
        }

        void UpdatePearlIdle(Track track, string behavior)
        {
            Character chr = track.character;
            int heldSeconds = GetHeldPearlSeconds(chr);
            bool shouldMove = heldSeconds < PearlLowSeconds && !IsInCombatRecently(track) && !IsWaitingAtPearlTarget(chr, heldSeconds)
                && HasPearlToGoFor(chr) && !IsUnableToAct(chr);
            if (!IsStandingStillTooLong(track, shouldMove) || track.idleIncident != null) return;

            track.madePearlMistake = true;
            track.idleIncident = AddIncident(track, BotDeathType.PearlIdle, track.idleSinceFrame, true, "standing still while low on pearl",
            [
                $"Stood still at {DescribePlace(chr)} from {BotDeathReport.Time(track.idleSinceFrame)} in {behavior}, out of combat, {heldSeconds}s of pearl left, " +
                    $"hp {chr.health.value}/{chr.health.maxValue}, charState={chr.charState.GetType().Name}",
                DescribePearls(chr),
            ]);
        }

        void UpdatePearlNeglect(Track track, string behavior)
        {
            Character chr = track.character;
            int heldSeconds = GetHeldPearlSeconds(chr);
            int dist = int.MaxValue;
            FieldItem? nearest = heldSeconds <= PearlNeglectSeconds && chr.inventory.HasRoomFor(ItemType.moonPearl) ? GetNearestPearl(chr, out dist) : null;
            bool neglecting = nearest != null && dist <= PearlNeglectRadius && !IsInCombatRecently(track) && behavior != nameof(MoveToMoonPearlBN);
            if (!neglecting)
            {
                track.pearlNeglectSinceFrame = null;
                track.pearlNeglectReported = false;
                return;
            }

            track.pearlNeglectSinceFrame ??= world.frameNum;
            if (track.pearlNeglectReported || world.frameNum - track.pearlNeglectSinceFrame.Value < PearlNeglectFrames) return;

            track.pearlNeglectReported = true;
            track.madePearlMistake = true;
            AddIncident(track, BotDeathType.PearlNeglect, track.pearlNeglectSinceFrame.Value, true, "not going for a nearby pearl while nearly out",
            [
                $"From {BotDeathReport.Time(track.pearlNeglectSinceFrame.Value)} at {DescribePlace(chr)}, out of combat, with {heldSeconds}s of pearl left, " +
                    $"it was in {behavior} rather than MoveToMoonPearlBN, with a pearl {dist}px away in a straight line" +
                    $"{(chr.bot.unpickupableFieldItems.Count > 0 ? $" ({chr.bot.unpickupableFieldItems.Count} items marked unpickupable)" : "")}",
                DescribePearls(chr),
            ]);
        }

        // Catches a bot that's moving (so not standing still) but going nowhere, i.e. pacing or pushing into a wall on the way to its pearl
        void UpdatePearlStall(Track track)
        {
            Character chr = track.character;
            int heldSeconds = GetHeldPearlSeconds(chr);
            MoveToMoonPearlBN? moonPearlBN = chr.bot.behaviorNode as MoveToMoonPearlBN;
            int dist = moonPearlBN != null ? GetTargetDist(chr, moonPearlBN.target) : -1;
            bool waitingForDrop = moonPearlBN?.target.pearl == null && dist <= PearlDropWaitRadius;
            if (moonPearlBN == null || dist <= PearlWaitRadius || waitingForDrop || heldSeconds >= PearlLowSeconds || IsInCombatRecently(track) || IsUnableToAct(chr))
            {
                track.pearlStallSinceFrame = null;
                return;
            }

            bool sameTarget = track.pearlStallTarget is MoonPearlTarget lastTarget && lastTarget.IsSameAs(moonPearlBN.target);
            bool nearAnchor = track.pearlStallSection == chr.section && Math.Abs(chr.pos.x.intVal - track.pearlStallX) <= PearlStallRadius
                && Math.Abs(chr.pos.y.intVal - track.pearlStallY) <= PearlStallRadius;
            if (track.pearlStallSinceFrame == null || !sameTarget || !nearAnchor)
            {
                track.pearlStallTarget = moonPearlBN.target;
                track.pearlStallSinceFrame = world.frameNum;
                track.pearlStallStartDist = dist;
                track.pearlStallSection = chr.section;
                track.pearlStallX = chr.pos.x.intVal;
                track.pearlStallY = chr.pos.y.intVal;
                track.pearlStallReported = false;
                return;
            }
            if (track.pearlStallReported || world.frameNum - track.pearlStallSinceFrame.Value < PearlStallFrames) return;

            track.pearlStallReported = true;
            track.madePearlMistake = true;
            AddIncident(track, BotDeathType.PearlStall, track.pearlStallSinceFrame.Value, true, $"stuck within {PearlStallRadius}px of one spot on the way to its pearl target while low",
            [
                $"From {BotDeathReport.Time(track.pearlStallSinceFrame.Value)} at {DescribePlace(chr)}, out of combat, with {heldSeconds}s of pearl left, its target went from " +
                    $"{track.pearlStallStartDist}px to {dist}px away in {(world.frameNum - track.pearlStallSinceFrame.Value) / 60f:0.0}s, charState={chr.charState.GetType().Name}",
                DescribePearls(chr),
            ]);
        }

        // Dumb bots only go for pearls on the ground, so with none down they wait for the next drop to land by design
        bool HasPearlToGoFor(Character chr)
        {
            if (world.moonPearlTracker.fieldItems.Any(pearl => !pearl.isDestroyed && !chr.bot.unpickupableFieldItems.Contains(pearl))) return true;
            return chr.bot.isSmart && world.moonPearlSpawner?.AreNextDropsShown() == true;
        }

        // Not the bot's choice, i.e. frozen by an ice rod
        static bool IsUnableToAct(Character chr) => chr.charState is FrozenState or StunState or HurtState;

        // Waiting at a pearl on the ground is fine (MoveToMoonPearlBN waits until picking it up wastes none), and so is waiting at a drop that
        // lands before the bot's own pearl runs out
        bool IsWaitingAtPearlTarget(Character chr, int heldSeconds)
        {
            if (chr.bot.behaviorNode is not MoveToMoonPearlBN moonPearlBN) return false;
            MoonPearlTarget target = moonPearlBN.target;
            if (GetTargetDist(chr, target) > PearlWaitRadius) return false;
            return target.pearl != null || GetFramesUntilDrop(target) < heldSeconds * Inventory.MoonPearlFramesPerQuantity;
        }

        // Live, since a target's framesUntilDrop is from when it was picked
        int GetFramesUntilDrop(MoonPearlTarget target)
        {
            MoonPearlSpawner? spawner = world.moonPearlSpawner;
            return spawner != null && spawner.dropIndex == target.dropIndex ? spawner.framesUntilDrop : 0;
        }

        static int GetTargetDist(Character chr, MoonPearlTarget target)
        {
            FdPoint targetPos = target.pearl?.pos ?? target.coords.ToFdPoint();
            return GetMainPos(chr).DistanceTo(GetMainPos(target.section, targetPos)).intVal;
        }

        string DescribePearls(Character chr)
        {
            FieldItem? nearest = GetNearestPearl(chr, out int dist);
            int alive = world.characters.Count(c => !c.isDestroyed && !c.IsDying() && c.battleBusData.dropped);
            return $"{alive} alive, {world.moonPearlTracker.fieldItems.Count} pearls on the ground, nearest {(nearest == null ? "none" : $"{dist}px away in a straight line")}, " +
                $"next drop in {(world.moonPearlSpawner?.framesUntilDrop ?? 0) / 60}s. Target: {DescribePearlTarget(chr)}";
        }

        void OnDeath(Track track)
        {
            Character chr = track.character;
            int frame = world.frameNum;
            DamagerType cause = chr.charState is DeathState dieState ? dieState.killDamagerType : DamagerType.debugKill;
            deaths++;
            deathsByCause[cause] = deathsByCause.GetValueOrDefault(cause) + 1;
            if (cause is not (DamagerType.storm or DamagerType.stormBunnifier)) return;
            stormDeaths++;

            bool inCombat = IsInCombatRecently(track);
            string combatNote = inCombat ? $"Fought, dodged or was hit within the last {CombatRecentFrames / 60}s" : $"No combat in the last {CombatRecentFrames / 60}s";
            if (world.IsMoonPearlMode())
            {
                // Flagged even in combat, since fighting with a pearl nearly gone and one in reach is the mistake
                bool reachable = track.pearlCriticalReachable;
                string pearlVerdict = reachable ? "a pearl was in easy reach when its own ran low"
                    : track.madePearlMistake ? "stood still or ignored a nearby pearl while low before this"
                    : "no pearl in easy reach when its own ran low";
                AddIncident(track, BotDeathType.PearlDeath, frame, reachable || track.madePearlMistake, pearlVerdict,
                    [track.pearlCriticalNote ?? "Never had a pearl at critical while tracked", combatNote, $"Died at {DescribePlace(chr)} in {track.lastBehavior}"]);
                return;
            }

            if (track.stintStartFrame == null)
            {
                return;
            }

            bool roomInSafeZone = storm.currentStormCircle.radius >= MinAvoidableRadius;
            bool clung = IsClingingRecently(chr);
            BotDeathType type = inCombat ? BotDeathType.StormDeathInCombat : BotDeathType.StormDeath;
            bool isFlagged = !inCombat && !clung && (roomInSafeZone || track.stoodStillInStint);
            string verdict = inCombat ? "died in the storm during combat"
                : clung ? "died in the storm out of combat after clinging to safe ground, with no survivable route to the next circle"
                : track.stoodStillInStint ? "died in the storm out of combat after standing still in it"
                : roomInSafeZone ? "died in the storm out of combat"
                : $"died in the storm out of combat with the safe zone under {MinAvoidableRadius}px, without standing still";
            AddIncident(track, type, track.stintStartFrame.Value, isFlagged, verdict,
            [
                $"It {track.stintEntry}",
                $"Died at {BotDeathReport.Time(frame)} at {DescribePlace(chr)} in {track.lastBehavior} after {(frame - track.stintStartFrame.Value) / 60f:0.0}s in the storm. {DescribeStorm(chr)}",
                combatNote,
            ]);
        }

        BotDeathIncident AddIncident(Track track, BotDeathType type, int sinceFrame, bool isFlagged, string verdict, List<string> details)
        {
            details.Add($"Behaviors from {BotDeathReport.Time(Math.Max(0, sinceFrame - BehaviorHistoryReportFrames))}: {track.GetBehaviorHistory(sinceFrame - BehaviorHistoryReportFrames)}");
            int alive = CountAlive();
            if (isFlagged && maxAliveToFlag != null && alive > maxAliveToFlag.Value)
            {
                isFlagged = false;
                verdict += $" (not flagged: {alive} alive, over alive:{maxAliveToFlag.Value})";
            }
            BotDeathIncident incident = new()
            {
                type = type,
                botName = track.character.player.name,
                storyFileName = track.character.bot.story.fileName,
                sinceFrame = sinceFrame,
                frame = world.frameNum,
                isFlagged = isFlagged,
                verdict = verdict,
                details = details,
                aliveCount = alive,
            };
            incidents.Add(incident);
            newIncidents.Add(incident);
            track.character.bot.BotLog($"{BotDeathRunner.LogPrefix} {incident.Describe()}");
            return incident;
        }

        static int GetHeldPearlSeconds(Character chr)
        {
            int slot = chr.inventory.GetFirstItemSlot(ItemType.moonPearl);
            return slot == -1 ? 0 : chr.inventory.items[slot]!.quantity;
        }

        // Straight line distance in main section pixels, skipping pearls the bot gave up on
        FieldItem? GetNearestPearl(Character chr, out int dist)
        {
            FdPoint pos = GetMainPos(chr);
            FieldItem? nearest = null;
            dist = int.MaxValue;
            foreach (FieldItem pearl in world.moonPearlTracker.fieldItems)
            {
                if (pearl.isDestroyed || chr.bot.unpickupableFieldItems.Contains(pearl)) continue;
                int pearlDist = pos.DistanceTo(GetMainPos(pearl.section, pearl.pos)).intVal;
                if (pearlDist < dist)
                {
                    nearest = pearl;
                    dist = pearlDist;
                }
            }
            return nearest;
        }

        int CountCloserBots(Character chr, FieldItem pearl, int dist)
        {
            FdPoint pearlPos = GetMainPos(pearl.section, pearl.pos);
            int count = 0;
            foreach (Character other in world.characters)
            {
                if (other == chr || other.isDestroyed || other.IsDying() || !other.battleBusData.dropped) continue;
                if (GetMainPos(other).DistanceTo(pearlPos).intVal < dist) count++;
            }
            return count;
        }

        string DescribePearlTarget(Character chr)
        {
            if (chr.bot.behaviorNode is not MoveToMoonPearlBN moonPearlBN) return "not in MoveToMoonPearlBN";
            MoonPearlTarget target = moonPearlBN.target;
            int dist = GetTargetDist(chr, target);
            return target.pearl != null ? $"a pearl {dist}px away" : $"a drop landing in {GetFramesUntilDrop(target) / 60}s, {dist}px away";
        }

        class Track
        {
            public readonly Character character;
            public bool wasDying;
            public int lastCombatFrame = int.MinValue / 2;
            public string lastBehavior = "None";
            readonly List<(int frame, string behavior)> behaviorHistory = [];

            public int? stintStartFrame;
            public int stintLastInFrame;
            public string stintEntry = "";
            public bool stoodStillInStint;

            public WorldSection? idleSection;
            public int idleX;
            public int idleY;
            public int idleSinceFrame;
            public BotDeathIncident? idleIncident;

            public string? pearlCriticalNote;
            public bool pearlCriticalReachable;
            public int? pearlNeglectSinceFrame;
            public bool pearlNeglectReported;
            public int? pearlStallSinceFrame;
            public int pearlStallStartDist;
            public MoonPearlTarget? pearlStallTarget;
            public WorldSection? pearlStallSection;
            public int pearlStallX;
            public int pearlStallY;
            public bool pearlStallReported;
            // A PearlIdle or PearlNeglect was flagged, so a pearl death after counts as stupid too
            public bool madePearlMistake;

            public Track(Character character)
            {
                this.character = character;
            }

            public void RecordBehavior(int frame, string behavior)
            {
                if (behavior == lastBehavior && behaviorHistory.Count > 0) return;
                lastBehavior = behavior;
                behaviorHistory.Add((frame, behavior));
                if (behaviorHistory.Count > BehaviorHistoryCount) behaviorHistory.RemoveAt(0);
            }

            public string GetBehaviorHistory(int sinceFrame)
            {
                List<string> entries = [];
                foreach ((int frame, string behavior) in behaviorHistory)
                {
                    if (frame >= sinceFrame) entries.Add($"{BotDeathReport.Time(frame)} {behavior}");
                }
                return entries.Count == 0 ? $"{lastBehavior} the whole time" : string.Join(" > ", entries);
            }
        }
    }
}
