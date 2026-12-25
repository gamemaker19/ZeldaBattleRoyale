using Shared;

namespace Royale2D
{
    public class BotDeathConfig
    {
        public int matches = 1;
        public int bots = 30;
        public int? seed;
        // Null keeps the map's default. nomoonpearl turns it off on a map that defaults to it (darkworld)
        public bool? moonPearl;
        public string map = "lightworld";
        // The Twilight Start Circle custom setting, i.e. to skip to the late game
        public int? circle;
        // Every bot smart, ignoring the smart bot cap
        public bool smart;
        // World minutes before a match is cut off, in case it never ends
        public int minutes = 20;
        // Saves the replay, bot stories and analysis even for a match with nothing flagged
        public bool keepAll;
        // Only flags incidents once this many or fewer characters are alive, i.e. to focus on the late game. Earlier ones are still listed, unflagged
        public int? alive;

        // Comma separated "key:value" pairs and flags, i.e. "matches:5,bots:30,seed:1000,map:darkworld,nomoonpearl,circle:4,smart,minutes:20,keepall,alive:8"
        public static BotDeathConfig Parse(string value)
        {
            BotDeathConfig config = new();
            foreach (string piece in value.Split(',', StringSplitOptions.TrimEntries | StringSplitOptions.RemoveEmptyEntries))
            {
                string[] keyValue = piece.Split(':', StringSplitOptions.TrimEntries);
                string key = keyValue[0].ToLowerInvariant();
                int? number = keyValue.Length > 1 && int.TryParse(keyValue[1], out int n) ? n : null;
                bool isFlag = keyValue.Length == 1;
                bool valid = true;
                switch (key)
                {
                    case "matches" when number > 0: config.matches = number!.Value; break;
                    case "bots" when number > 0: config.bots = Math.Min(number!.Value, OfflineMatch.MaxBotCount); break;
                    case "seed" when number != null: config.seed = number; break;
                    case "minutes" when number > 0: config.minutes = number!.Value; break;
                    case "moonpearl" when isFlag: config.moonPearl = true; break;
                    case "nomoonpearl" when isFlag: config.moonPearl = false; break;
                    case "map" when keyValue.Length > 1 && keyValue[1].IsSet(): config.map = keyValue[1].ToLowerInvariant(); break;
                    case "circle" when number > 0: config.circle = number; break;
                    case "smart" when isFlag: config.smart = true; break;
                    case "keepall" when isFlag: config.keepAll = true; break;
                    case "alive" when number > 0: config.alive = number; break;
                    default: valid = false; break;
                }
                if (!valid)
                {
                    throw new ArgumentException($"{BotDeathOrchestrator.EnvVar}: bad setting \"{piece}\" in \"{value}\". Expected i.e. matches:5,bots:30,seed:1000,map:darkworld,nomoonpearl,circle:4,smart,minutes:20,keepall,alive:8");
                }
            }
            return config;
        }
    }

    // Plays one whole offline match of bots as a spectator, fast forwarded, with the real battle bus, storm and AI. BotDeathTracker watches
    // every bot for stupid deaths (and standing still as the storm closes in). If it flags any, the replay and bot stories are saved, with an
    // analysis text file next to them (see BotDeathReport). Exits when done
    public class BotDeathRunner
    {
        public const string LogPrefix = "[BotDeaths]";
        const int BattleBusSeconds = 10;

        readonly BotDeathConfig config;
        readonly int matchIndex;
        BotDeathTracker? tracker;
        int lastFrame = -1;
        bool finished;

        public bool wantsFastForward => !finished;

        // Applies the match settings, so construct it before the match starts
        public BotDeathRunner(Debug debug, BotDeathConfig config, int matchIndex)
        {
            this.config = config;
            this.matchIndex = matchIndex;

            debug.quickStartType = QuickStartType.Offline;
            debug.quickStartSpectator = true;
            debug.cpuCount = config.bots;
            debug.battleBusMaxTime = BattleBusSeconds;
            if (config.seed != null) debug.quickStartRngSeed = config.seed.Value + matchIndex;
            debug.quickStartMapName = config.map;
            debug.forceMoonPearlMode = config.moonPearl;
            debug.forceStormStartCircle = config.circle;
            debug.botsAlwaysLandInSafeZone = config.circle != null;
            if (config.smart) debug.forceSmartBots = true;
            // Stories are only kept if the match gets flagged, but they have to be recorded from the start
            debug.logBotStories = true;
            debug.botStoryPathfinding = BotStoryPathfinding.Summary;
        }

        public void Update(World world)
        {
            if (finished) return;
            if (tracker == null || tracker.world != world)
            {
                tracker = new BotDeathTracker(world, config.alive);
                Logger.Log($"{LogPrefix} START match {matchIndex + 1}/{config.matches} seed={world.match.settings.rngSeed} bots={config.bots} map={config.map} " +
                    $"mode={(world.IsMoonPearlMode() ? "moonpearl" : "battleroyale")}");
            }

            if (world.frameNum == lastFrame) return;
            lastFrame = world.frameNum;

            tracker.Update();
            foreach (BotDeathIncident incident in tracker.newIncidents)
            {
                if (incident.isFlagged) Logger.Log($"{LogPrefix} FLAGGED {incident.Describe()}");
            }

            if (world.gameMode.IsOver() || world.frameNum >= config.minutes * 3600)
            {
                Finish(world);
            }
        }

        void Finish(World world)
        {
            finished = true;
            BotDeathTracker tracker = this.tracker!;
            bool flagged = tracker.incidents.Any(incident => incident.isFlagged);
            string? reportPath = null;
            if (flagged || config.keepAll)
            {
                string error = ReplayFiles.SaveCurrentMatchReplay(world.match, null, out string replayPath);
                if (error.IsSet())
                {
                    Logger.Log($"{LogPrefix} replay not saved: {error}");
                }
                else
                {
                    FolderPath storiesFolder = ReplayFiles.GetBotStoriesFolder(replayPath);
                    FilePath reportFile = new FilePath(replayPath).ChangeFileName(name => name + "_deaths").ChangeFileExt("txt");
                    reportFile.WriteAllText(BotDeathReport.Build(tracker, config, world.match.settings.rngSeed, replayPath, storiesFolder));
                    reportPath = reportFile.fullPath;
                    Logger.Log($"{LogPrefix} replay saved to {replayPath}");
                    Logger.Log($"{LogPrefix} bot stories saved to {storiesFolder.fullPath}");
                    Logger.Log($"{LogPrefix} analysis saved to {reportPath}");
                }
            }

            int flaggedCount = tracker.incidents.Count(incident => incident.isFlagged);
            Logger.Log($"{LogPrefix} RESULT flagged={flaggedCount} deaths={tracker.deaths} stormDeaths={tracker.stormDeaths} " +
                $"minutes={world.frameNum / 3600.0:0.0} report={reportPath ?? "none"}");
            Environment.Exit(0);
        }
    }
}
