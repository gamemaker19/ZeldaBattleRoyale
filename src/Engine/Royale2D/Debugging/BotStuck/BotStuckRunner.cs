using SFML.Window;
using Shared;

namespace Royale2D
{
    public class BotStuckConfig
    {
        public int runs = 1;
        public int bots = 30;
        // World seconds to measure, counted from when every bot has dropped from the battle bus
        public int seconds = 60;
        public int? seed;
        public bool replay;
        public bool moonPearl;
        // Nobody can swim (see Debug.noSwimming), to measure everything else without swimming issues in the way
        public bool noSwim;
        // Everyone spawns with flippers (see Debug.spawnWithFlippers), to hunt swimming issues
        public bool flippers;
        // Everyone spawns with pegasus boots (see Debug.spawnWithBoots), to hunt dashing issues
        public bool boots;
        // Switched off in the match's rules (see Debug.bannedItems), i.e. ban:shovel+pegasusBoots for a control run without those
        public List<ItemType> bannedItems = [];
        // Keeps bot stories on in automated runs. They're saved with the replay, so this turns on replay too
        public bool stories;
        public BotStoryPathfinding? storyPathfinding;
        // Map name, i.e. oot. Lightworld when unset
        public string? map;
        // How many bots rush the master sword (see Debug.forceMasterSwordRushers), instead of the random roll
        public int? rushers;

        // Comma separated "key:value" pairs and flags, i.e. "runs:5,bots:30,seconds:60,seed:1234,replay,moonpearl,noswim,stories,storypf:summary,map:oot,rushers:3,ban:shovel+pegasusBoots"
        public static BotStuckConfig Parse(string value)
        {
            BotStuckConfig config = new();
            foreach (string piece in value.Split(',', StringSplitOptions.TrimEntries | StringSplitOptions.RemoveEmptyEntries))
            {
                string[] keyValue = piece.Split(':', StringSplitOptions.TrimEntries);
                string key = keyValue[0].ToLowerInvariant();
                int? number = keyValue.Length > 1 && int.TryParse(keyValue[1], out int n) ? n : null;
                bool valid = key switch
                {
                    "runs" when number > 0 => Set(() => config.runs = number!.Value),
                    "bots" when number > 0 => Set(() => config.bots = Math.Min(number!.Value, OfflineMatch.MaxBotCount)),
                    "seconds" when number > 0 => Set(() => config.seconds = number!.Value),
                    "seed" when number != null => Set(() => config.seed = number),
                    "replay" when keyValue.Length == 1 => Set(() => config.replay = true),
                    "moonpearl" when keyValue.Length == 1 => Set(() => config.moonPearl = true),
                    "noswim" when keyValue.Length == 1 => Set(() => config.noSwim = true),
                    "flippers" when keyValue.Length == 1 => Set(() => config.flippers = true),
                    "boots" when keyValue.Length == 1 => Set(() => config.boots = true),
                    // Stories are only saved with the replay, so they need one
                    "stories" when keyValue.Length == 1 => Set(() => config.stories = config.replay = true),
                    "storypf" when keyValue.Length == 2 && Enum.TryParse(keyValue[1], true, out BotStoryPathfinding detail)
                        => Set(() => config.storyPathfinding = detail),
                    "map" when keyValue.Length == 2 && keyValue[1].Length > 0 => Set(() => config.map = keyValue[1]),
                    "rushers" when number >= 0 => Set(() => config.rushers = number),
                    "ban" when keyValue.Length == 2 && TryParseItems(keyValue[1], config.bannedItems) => true,
                    _ => false,
                };
                if (!valid)
                {
                    throw new ArgumentException($"{BotStuckOrchestrator.EnvVar}: bad setting \"{piece}\" in \"{value}\". Expected i.e. runs:5,bots:30,seconds:60,seed:1234,replay,moonpearl,noswim,flippers,boots,stories,storypf:summary,map:oot,rushers:3,ban:shovel+pegasusBoots");
                }
            }
            if (config.noSwim && config.flippers)
            {
                throw new ArgumentException($"{BotStuckOrchestrator.EnvVar}: noswim and flippers can't be used together, in \"{value}\"");
            }
            return config;
        }

        static bool Set(Action set)
        {
            set();
            return true;
        }

        // Item type names joined by +, case insensitive, i.e. shovel+pegasusBoots
        static bool TryParseItems(string value, List<ItemType> items)
        {
            foreach (string name in value.Split('+', StringSplitOptions.TrimEntries | StringSplitOptions.RemoveEmptyEntries))
            {
                if (!Enum.TryParse(name, true, out ItemType itemType)) return false;
                items.Add(itemType);
            }
            return items.Count > 0;
        }
    }

    // Plays one offline match of bots as a spectator, tracks how often they get stuck (see BotStuckTracker), and logs a report at the end.
    // Automated runs (from BotStuckOrchestrator) fast forward and exit when done. Manual runs (TemplateRunBotStuck) play in real time
    // and pause on each stuck bot with the camera locked on it (see Focus).
    public class BotStuckRunner
    {
        public const string LogPrefix = "[BotStuck]";
        const int BattleBusSeconds = 10;
        const Keyboard.Key NextStuckKey = Keyboard.Key.RBracket;

        public readonly BotStuckConfig config;
        public readonly bool isAutomated;
        readonly Debug debug;
        readonly int runIndex;

        BotStuckTracker? tracker;
        int lastFrame = -1;
        int? allDroppedFrame;
        bool finished;

        // Manual runs only. The bot the camera is locked on, and the ones that got stuck since, oldest first
        BotStuckIncident? focusedIncident;
        readonly Queue<BotStuckIncident> pendingIncidents = [];
        BotDebugTextMode? botDebugTextModeBeforeFocus;

        public bool wantsFastForward => isAutomated && !finished;

        // Applies the match settings, so construct it before the match starts
        public BotStuckRunner(Debug debug, BotStuckConfig config, int runIndex, bool automated)
        {
            this.debug = debug;
            this.config = config;
            this.runIndex = runIndex;
            isAutomated = automated;

            debug.quickStartType = QuickStartType.Offline;
            debug.quickStartSpectator = true;
            debug.cpuCount = config.bots;
            debug.battleBusMaxTime = BattleBusSeconds;
            if (config.seed != null) debug.quickStartRngSeed = config.seed.Value + runIndex;
            if (config.moonPearl) debug.forceMoonPearlMode = true;
            if (config.noSwim) debug.noSwimming = true;
            if (config.flippers) debug.spawnWithFlippers = true;
            if (config.boots) debug.spawnWithBoots = true;
            debug.bannedItems.AddRange(config.bannedItems);
            if (config.map != null) debug.quickStartMapName = config.map;
            if (config.rushers != null) debug.forceMasterSwordRushers = config.rushers;
            // Stuckness is measured across the whole map, not just where the heatmap sends bots
            debug.unbiasedBotLandings = true;
            if (automated) debug.logBotStories = config.stories;
            if (config.storyPathfinding != null) debug.botStoryPathfinding = config.storyPathfinding.Value;
        }

        public void Update(World world)
        {
            if (tracker == null || tracker.world != world)
            {
                tracker = new BotStuckTracker(world);
                Logger.Log($"{LogPrefix} START run {runIndex + 1}/{config.runs} seed={world.match.settings.rngSeed} bots={config.bots} seconds={config.seconds}");
            }

            if (!isAutomated) UpdateFocus(world);
            if (finished) return;

            if (world.frameNum == lastFrame) return;
            lastFrame = world.frameNum;

            tracker.Update();
            if (!isAutomated)
            {
                foreach (BotStuckIncident incident in tracker.newIncidents)
                {
                    if (focusedIncident == null) Focus(world, incident);
                    else pendingIncidents.Enqueue(incident);
                }
            }

            allDroppedFrame ??= tracker.AreAllBotsDropped() ? world.frameNum : null;
            bool timeUp = allDroppedFrame != null && world.frameNum - allDroppedFrame.Value >= config.seconds * 60;
            if (timeUp || world.gameMode.IsOver())
            {
                Finish(world);
            }
        }

        // Pauses with the camera locked on the stuck bot. Backslash unpauses to watch it. NextStuckKey moves on to the next bot that's
        // still stuck, or unlocks the camera and resumes if there isn't one
        void Focus(World world, BotStuckIncident incident)
        {
            focusedIncident = incident;
            debug.paused = true;
            world.ChangeSpecChar(incident.character);
            botDebugTextModeBeforeFocus ??= debug.botDebugTextMode;
            debug.botDebugTextMode = BotDebugTextMode.Spectated;
            Logger.Log($"{LogPrefix} WATCHING {incident.Describe(world.frameNum)}");
            Logger.Log($"{LogPrefix} Bot state: {DescribeBotState(incident.character)}");
            Logger.Log($"{LogPrefix} Paused on this bot. Press \\ to unpause and watch, ] for the next stuck bot (or to unlock the camera and resume)");
        }

        void UpdateFocus(World world)
        {
            BotStuckIncident? incident = focusedIncident;
            if (incident == null) return;

            if (world.specCharacter != incident.character && !incident.character.isDestroyed) world.ChangeSpecChar(incident.character);
            int stillStuckCount = pendingIncidents.Count(pending => pending.isOpen);
            string next = stillStuckCount > 0 ? $"next stuck bot ({stillStuckCount} waiting)" : "unlock camera";
            world.hud.SetAlert1($"{incident.type}: {incident.botName} ({incident.GetMainBehavior()})  \\: unpause  ]: {next}", 2);

            if (!Game.input.IsKeyPressed(NextStuckKey)) return;

            focusedIncident = null;
            while (pendingIncidents.TryDequeue(out BotStuckIncident? pending))
            {
                if (pending.isOpen && !pending.character.isDestroyed)
                {
                    Focus(world, pending);
                    return;
                }
            }
            debug.paused = false;
            debug.botDebugTextMode = botDebugTextModeBeforeFocus ?? debug.botDebugTextMode;
            botDebugTextModeBeforeFocus = null;
        }

        static string DescribeBotState(Character chr)
        {
            Bot bot = chr.bot;
            BehaviorNode? behaviorNode = bot.behaviorNode;
            BotInputs inputs = bot.botInputs;
            string held = string.Join(",", new[] { Control.Up, Control.Down, Control.Left, Control.Right }.Where(inputs.IsHeld));
            string text = $"behavior={behaviorNode?.GetType().Name ?? "None"} status={behaviorNode?.status.ToString() ?? "-"} {(bot.isSmart ? "smart" : "dumb")} " +
                $"charState={chr.charState.GetType().Name} held=[{held}]";

            GridCoordsPathData? pathData = behaviorNode?.GetCurrentPathData();
            if (pathData != null)
            {
                string dest = pathData.destinationGridCoords?.ToString() ?? pathData.destNode?.coords.ToString() ?? "?";
                text += $" path: section={pathData.sectionName} step={pathData.pathIndex}/{pathData.path.Count} dest={dest}";
            }
            return text;
        }
        void Finish(World world)
        {
            finished = true;
            debug.paused = false;
            foreach (string line in BotStuckReport.Build(tracker!, world.match.settings.rngSeed, config))
            {
                Logger.Log($"{LogPrefix} {line}");
            }

            if (config.replay)
            {
                string error = ReplayFiles.SaveCurrentMatchReplay(world.match, null, out string savedFilePath);
                Logger.Log(error.IsSet() ? $"{LogPrefix} replay not saved: {error}" : $"{LogPrefix} replay saved to {savedFilePath}");
                if (!error.IsSet() && BotStory.IsEnabled())
                {
                    Logger.Log($"{LogPrefix} bot stories saved to {ReplayFiles.GetBotStoriesFolder(savedFilePath).fullPath}");
                }
            }

            if (isAutomated) Environment.Exit(0);
            world.hud.SetAlert1("Bot stuck run done, see the log for the report", 600);
        }
    }
}
