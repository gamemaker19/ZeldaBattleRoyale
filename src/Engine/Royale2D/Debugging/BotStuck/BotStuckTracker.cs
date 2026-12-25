using Shared;

namespace Royale2D
{
    public enum BotStuckType
    {
        // Holding a direction but not going anywhere, i.e. running into a wall
        WallRun,
        // Standing still in a behavior that isn't meant to stand still
        Idle,
        // Standing still with no behavior at all
        NoBehavior,
        // Moving the whole time, but in a repeating pattern that goes nowhere ("stereotypical zoochosis")
        Zoochosis,
    }

    public class BotStuckIncident
    {
        public required BotStuckType type;
        public required Character character;
        public required string botName;
        // When the stuck behavior began, i.e. the start of the detection window
        public required int sinceFrame;
        public required int detectedFrame;
        public int? endFrame;
        public required string spot;
        public required WorldSection section;
        public required int x;
        public required int y;
        public required string charState;
        // Behavior switches in the detection window, and the behaviors switched between, oldest first
        public required int behaviorSwitches;
        public required string recentBehaviors;
        // Frames spent in each behavior while the incident was open
        public readonly Dictionary<string, int> behaviorFrames = [];

        public bool isOpen => endFrame == null;

        public int GetDurationFrames(int nowFrame)
        {
            return (endFrame ?? nowFrame) - sinceFrame;
        }

        public string GetMainBehavior()
        {
            return behaviorFrames.Count == 0 ? "None" : behaviorFrames.MaxBy(pair => pair.Value).Key;
        }

        public string Describe(int nowFrame)
        {
            string behaviors = string.Join(",", behaviorFrames.OrderByDescending(pair => pair.Value).Select(pair => pair.Key));
            return $"type={type} bot=\"{botName}\" spot={spot} frame={sinceFrame} duration={GetDurationFrames(nowFrame) / 60f:0.0}s state={charState} " +
                $"behaviors={(behaviors == "" ? "None" : behaviors)} switches={behaviorSwitches} recent={recentBehaviors}";
        }
    }

    // Watches every landed, alive bot and records stuck incidents. Only reads the world. Call Update once per world frame.
    // All thresholds and allowlists are here, to tune by watching incidents play out (see BotStuckRunner)
    public class BotStuckTracker
    {
        // Within this many pixels of an anchor spot counts as not moving
        const int StillRadius = 12;
        const int WallRunFrames = 4 * 60;
        const float WallRunMinHeldRatio = 0.8f;
        const int IdleFrames = 6 * 60;
        const float IdleMaxHeldRatio = 0.2f;

        // Zoochosis samples which cell the bot is in a few times a second, over a long window
        const int ZooSampleFrames = 6;
        const int ZooWindowSamples = 15 * 60 / ZooSampleFrames;
        const int ZooCellTiles = 2;
        const float ZooMinMovingRatio = 0.6f;
        const int ZooMinCellChanges = 15;
        // Cell changes divided by distinct cells. Walking straight is about 1, pacing is high
        const float ZooMinRevisitRatio = 3;
        // Another character losing health this close by means the bot is fighting, which counts as progress
        const int NearbyDamageRadius = 32;

        // A new incident this soon after one of the same type and bot ended, this close by, continues it instead
        const int MergeFrames = 5 * 60;
        const int MergeRadius = 32;
        const int RecentBehaviorCount = 32;

        // States that keep a bot still or moving on their own for a while, and end on their own
        static readonly HashSet<Type> ignoredStates =
        [
            typeof(UninitializedState), typeof(DieState), typeof(RespawnState), typeof(FallState), typeof(PitFallState), typeof(LandState), typeof(DialogState),
            typeof(LiftState), typeof(LiftHeavyState), typeof(HurtState), typeof(StunState), typeof(FrozenState), typeof(WinState),
            typeof(MasterSwordPullState), typeof(FluteBirdState), typeof(BonkState),
        ];

        // Attacking in combat (medallions, boomerangs, hookshots, the lamp, etc) stands still for a while, often holding the aim, and a bot
        // using its weapons over and over at a target that keeps dodging isn't stuck
        static bool IsAttackingInCombat(Character chr)
        {
            return chr.bot.behaviorNode is CombatBN && chr.charState is not (IdleState or SwimState);
        }

        // Waiting for danger on the path to pass, i.e. a bush fire, is standing still on purpose
        static bool IsHoldingForDanger(Character chr)
        {
            return chr.bot.behaviorNode?.GetCurrentPathData()?.isHoldingForDanger == true;
        }

        // Behaviors that stand still on purpose
        static readonly HashSet<Type> deliberatelyIdleBehaviors =
        [
            typeof(HoldPositionBN), typeof(UsePotionBN), typeof(ReadBookBN), typeof(OpenChestBN), typeof(DropItemBN), typeof(EmptyBN),
        ];

        public readonly World world;
        public readonly List<BotStuckIncident> incidents = [];
        // Incidents opened by the last Update
        public readonly List<BotStuckIncident> newIncidents = [];
        public long trackedBotFrames;

        readonly Dictionary<Character, BotTrack> tracks = [];
        readonly Dictionary<WorldSection, int> sectionIndices = [];
        readonly HashSet<long> distinctCells = [];
        readonly List<Character> damagedCharacters = [];
        readonly Dictionary<Character, int> lastHealths = [];

        public BotStuckTracker(World world)
        {
            this.world = world;
            for (int i = 0; i < world.sections.Count; i++)
            {
                sectionIndices[world.sections[i]] = i;
            }
        }

        public double botMinutes => trackedBotFrames / 3600.0;

        public void Update()
        {
            newIncidents.Clear();
            UpdateDamagedCharacters();

            foreach (Character character in world.characters)
            {
                if (!character.player.isBot) continue;
                if (!tracks.TryGetValue(character, out BotTrack? track))
                {
                    track = new BotTrack(character);
                    tracks[character] = track;
                }
                UpdateTrack(track);
            }
        }

        public bool AreAllBotsDropped()
        {
            return world.characters.All(character => !character.player.isBot || character.battleBusData.dropped);
        }

        void UpdateDamagedCharacters()
        {
            damagedCharacters.Clear();
            foreach (Character character in world.characters)
            {
                int health = character.health.value;
                if (lastHealths.TryGetValue(character, out int lastHealth) && health < lastHealth) damagedCharacters.Add(character);
                lastHealths[character] = health;
            }
        }

        void UpdateTrack(BotTrack track)
        {
            Character chr = track.character;
            if (chr.isDestroyed || !chr.IsAlive() || !chr.battleBusData.dropped)
            {
                EndIncident(track);
                track.ResetAnchor(chr);
                track.ClearZooWindow();
                return;
            }

            trackedBotFrames++;
            int frame = world.frameNum;
            string? behavior = chr.bot.behaviorNode?.GetType().Name;
            track.RecordBehavior(behavior, frame, RecentBehaviorCount);
            if (track.incident != null && track.incident.isOpen)
            {
                string key = behavior ?? "None";
                track.incident.behaviorFrames[key] = track.incident.behaviorFrames.GetValueOrDefault(key) + 1;
            }

            if (MadeProgress(track))
            {
                track.ClearZooWindow();
                if (track.incident?.type == BotStuckType.Zoochosis) EndIncident(track);
            }

            if (ignoredStates.Contains(chr.charState.GetType()) || IsAttackingInCombat(chr))
            {
                if (track.incident?.type != BotStuckType.Zoochosis) EndIncident(track);
                track.ResetAnchor(chr);
                return;
            }

            UpdateStill(track, behavior);
            if (frame % ZooSampleFrames == 0) UpdateZoochosis(track);
        }

        bool MadeProgress(BotTrack track)
        {
            Character chr = track.character;
            int inventorySignature = GetInventorySignature(chr);
            // A clang counts too: two bots' swords can clang off each other forever without either taking damage, a known stalemate
            bool progress = chr.health.value != track.lastHealth || inventorySignature != track.lastInventorySignature
                || chr.rupees.value != track.lastRupees || chr.arrows.value != track.lastArrows || (chr.lastMeleeBlockFrame >= 0 && world.frameNum - chr.lastMeleeBlockFrame <= 1);
            track.lastHealth = chr.health.value;
            track.lastInventorySignature = inventorySignature;
            track.lastRupees = chr.rupees.value;
            track.lastArrows = chr.arrows.value;

            foreach (Character damaged in damagedCharacters)
            {
                if (damaged != chr && damaged.section == chr.section && IsWithin(damaged.pos, chr.pos.x.intVal, chr.pos.y.intVal, NearbyDamageRadius))
                {
                    progress = true;
                }
            }
            return progress;
        }

        static int GetInventorySignature(Character chr)
        {
            int signature = 17;
            foreach (InventoryItem? item in chr.inventory.items)
            {
                signature = signature * 31 + (item == null ? 0 : ((int)item.itemType * 1000) + item.quantity);
            }
            return signature;
        }

        // WallRun, Idle and NoBehavior: staying near one spot for a while
        void UpdateStill(BotTrack track, string? behavior)
        {
            Character chr = track.character;
            int frame = world.frameNum;
            if (track.anchorSection != chr.section || !IsWithin(chr.pos, track.anchorX, track.anchorY, StillRadius))
            {
                if (track.incident?.type != BotStuckType.Zoochosis) EndIncident(track);
                track.ResetAnchor(chr);
                return;
            }

            track.anchorFrames++;
            if (IsHoldingDirection(chr)) track.anchorHeldFrames++;
            if (behavior == null) track.anchorNoBehaviorFrames++;
            else if (deliberatelyIdleBehaviors.Contains(chr.bot.behaviorNode!.GetType()) || IsHoldingForDanger(chr)) track.anchorDeliberateFrames++;

            if (track.incident != null && track.incident.isOpen) return;

            float heldRatio = track.anchorHeldFrames / (float)track.anchorFrames;
            BotStuckType? type = null;
            if (track.anchorFrames >= WallRunFrames && heldRatio >= WallRunMinHeldRatio)
            {
                type = BotStuckType.WallRun;
            }
            else if (track.anchorFrames >= IdleFrames && heldRatio <= IdleMaxHeldRatio && track.anchorDeliberateFrames * 2 < track.anchorFrames)
            {
                type = track.anchorNoBehaviorFrames * 2 >= track.anchorFrames ? BotStuckType.NoBehavior : BotStuckType.Idle;
            }

            if (type != null) OpenIncident(track, type.Value, frame - track.anchorFrames);
        }

        void UpdateZoochosis(BotTrack track)
        {
            Character chr = track.character;
            int cellSize = ZooCellTiles * 8;
            long cell = ((long)sectionIndices.GetValueOrDefault(chr.section) << 40) | ((long)(chr.pos.x.intVal / cellSize) << 20) | (long)(chr.pos.y.intVal / cellSize);
            bool moved = track.lastSamplePos != chr.pos || track.lastSampleSection != chr.section;
            track.lastSamplePos = chr.pos;
            track.lastSampleSection = chr.section;
            track.AddZooSample(cell, moved, ZooWindowSamples);

            if (track.zooCount < ZooWindowSamples)
            {
                if (track.incident?.type == BotStuckType.Zoochosis) EndIncident(track);
                return;
            }

            int movingSamples = 0;
            int cellChanges = 0;
            distinctCells.Clear();
            long previousCell = 0;
            for (int n = 0; n < ZooWindowSamples; n++)
            {
                int index = (track.zooHead + n) % ZooWindowSamples;
                long sampleCell = track.zooCells[index];
                if (track.zooMoved[index]) movingSamples++;
                if (n > 0 && sampleCell != previousCell) cellChanges++;
                distinctCells.Add(sampleCell);
                previousCell = sampleCell;
            }

            bool isZoochosis = movingSamples >= ZooMinMovingRatio * ZooWindowSamples
                && cellChanges >= ZooMinCellChanges
                && cellChanges >= ZooMinRevisitRatio * distinctCells.Count;

            if (!isZoochosis)
            {
                if (track.incident?.type == BotStuckType.Zoochosis) EndIncident(track);
                return;
            }

            if (track.incident == null || !track.incident.isOpen)
            {
                OpenIncident(track, BotStuckType.Zoochosis, world.frameNum - ZooWindowSamples * ZooSampleFrames);
            }
        }

        void OpenIncident(BotTrack track, BotStuckType type, int sinceFrame)
        {
            Character chr = track.character;
            int frame = world.frameNum;
            BotStuckIncident? last = track.lastIncident;
            if (last != null && !last.isOpen && last.type == type && frame - last.endFrame!.Value <= MergeFrames
                && last.section == chr.section && IsWithin(chr.pos, last.x, last.y, MergeRadius))
            {
                last.endFrame = null;
                track.incident = last;
                chr.bot.BotLog($"[BotStuck] RESUMED {last.Describe(frame)}");
                return;
            }

            (int switches, string recent) = track.GetRecentBehaviors(sinceFrame);
            BotStuckIncident incident = new()
            {
                type = type,
                character = chr,
                botName = chr.player.name,
                sinceFrame = sinceFrame,
                detectedFrame = frame,
                spot = $"{chr.pos.y.intVal / 8},{chr.pos.x.intVal / 8},{chr.section.name}",
                section = chr.section,
                x = chr.pos.x.intVal,
                y = chr.pos.y.intVal,
                charState = chr.charState.GetType().Name,
                behaviorSwitches = switches,
                recentBehaviors = recent,
            };
            // So the behavior shows from the start, before any frames are counted while open
            incident.behaviorFrames[chr.bot.behaviorNode?.GetType().Name ?? "None"] = 1;
            track.incident = incident;
            track.lastIncident = incident;
            incidents.Add(incident);
            newIncidents.Add(incident);
            chr.bot.BotLog($"[BotStuck] INCIDENT {incident.Describe(frame)}");
        }

        void EndIncident(BotTrack track)
        {
            if (track.incident == null) return;
            if (track.incident.isOpen)
            {
                track.incident.endFrame = world.frameNum;
                track.character.bot.BotLog($"[BotStuck] ENDED {track.incident.Describe(world.frameNum)}");
            }
            track.incident = null;
        }

        static bool IsHoldingDirection(Character chr)
        {
            BotInputs inputs = chr.bot.botInputs;
            return inputs.IsHeld(Control.Up) || inputs.IsHeld(Control.Down) || inputs.IsHeld(Control.Left) || inputs.IsHeld(Control.Right);
        }

        static bool IsWithin(FdPoint pos, int x, int y, int radius)
        {
            int dx = pos.x.intVal - x;
            int dy = pos.y.intVal - y;
            return dx * dx + dy * dy <= radius * radius;
        }

        class BotTrack
        {
            public readonly Character character;
            public BotStuckIncident? incident;
            public BotStuckIncident? lastIncident;

            public WorldSection? anchorSection;
            public int anchorX;
            public int anchorY;
            public int anchorFrames;
            public int anchorHeldFrames;
            public int anchorNoBehaviorFrames;
            public int anchorDeliberateFrames;

            public readonly long[] zooCells = new long[ZooWindowSamples];
            public readonly bool[] zooMoved = new bool[ZooWindowSamples];
            public int zooHead;
            public int zooCount;
            public FdPoint lastSamplePos;
            public WorldSection? lastSampleSection;

            public int lastHealth;
            public int lastInventorySignature;
            public int lastRupees;
            public int lastArrows;

            string? lastBehavior;
            readonly (int frame, string behavior)[] recentBehaviors = new (int, string)[RecentBehaviorCount];
            int recentBehaviorCount;

            public BotTrack(Character character)
            {
                this.character = character;
                lastHealth = character.health.value;
                lastInventorySignature = GetInventorySignature(character);
                lastRupees = character.rupees.value;
                lastArrows = character.arrows.value;
            }

            public void ResetAnchor(Character chr)
            {
                anchorSection = chr.section;
                anchorX = chr.pos.x.intVal;
                anchorY = chr.pos.y.intVal;
                anchorFrames = 0;
                anchorHeldFrames = 0;
                anchorNoBehaviorFrames = 0;
                anchorDeliberateFrames = 0;
            }

            public void ClearZooWindow()
            {
                zooHead = 0;
                zooCount = 0;
            }

            // zooHead is the oldest sample once the window is full
            public void AddZooSample(long cell, bool moved, int windowSamples)
            {
                int index = (zooHead + zooCount) % windowSamples;
                zooCells[index] = cell;
                zooMoved[index] = moved;
                if (zooCount < windowSamples) zooCount++;
                else zooHead = (zooHead + 1) % windowSamples;
            }

            public void RecordBehavior(string? behavior, int frame, int capacity)
            {
                if (behavior == lastBehavior) return;
                lastBehavior = behavior;
                recentBehaviors[recentBehaviorCount % capacity] = (frame, behavior ?? "None");
                recentBehaviorCount++;
            }

            public (int switches, string recent) GetRecentBehaviors(int sinceFrame)
            {
                int capacity = recentBehaviors.Length;
                List<string> names = [];
                for (int n = Math.Max(0, recentBehaviorCount - capacity); n < recentBehaviorCount; n++)
                {
                    (int frame, string behavior) = recentBehaviors[n % capacity];
                    if (frame >= sinceFrame) names.Add(behavior);
                }
                return (names.Count, names.Count == 0 ? "-" : string.Join(">", names));
            }
        }
    }
}
