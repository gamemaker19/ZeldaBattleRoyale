namespace Royale2D
{
    // This file should contain templates of recurring clusters of debug settings for re-use chaining of debug testing settings.
    // As a rule, ad-hoc testing changes should NOT be modifying these. Changes here should be "bureaucratic" and "institutionalized"
    // and only made if they tangibly benefit a lot of places/scenarios
    public partial class Debug
    {
        // Only put commonly used, reusable spots, otherwise we can have hundreds or thousands and too noisy to pare down.
        // Ad-hoc spots for one or few specific bug(s) or case(s) should be in AdHocDebugScenarios.cs
        // The 4th value is the map, which SetQuickStartFromCsv switches to
        public static class DebugSpot
        {
            // Light world
            public const string MasterSword = "21,14,woods_grove,lightworld"; // Right next to master sword pedastel
            public const string OpenArea = "480,49,main,lightworld"; // Open area in desert, good for testing certain cases where walls/terrain could impede
            public const string CastleCenter = "245,255,main,lightworld";
            public const string YourHouse = "357,279,main,lightworld"; // Good for ledge jump testing
            public const string FortuneTeller = "17,15,house/fortune_teller1,lightworld";
            public const string Smithy = "18,17,house/smithy,lightworld";
            public const string ItemSlotFairy = "15,15,cave/fairy_island,lightworld";
            public const string ItemUpgradeFairy = "15,15,cave/fairy_waterfall,lightworld";
            public const string GamblingGame = "361,109,main,lightworld";
            public const string GamblingGame2 = "9,94,woods,lightworld";
            public const string BottleSalesman = "242,48,main,lightworld";
            public const string Shop = "301,55,main,lightworld";
            public const string MountainTowerBridge = "23,74,mountain,lightworld";
            public const string MountainEntranceCliff = "81,173,main,lightworld";
            public const string CuccoTest = "301,46,main,lightworld";

            // Dark world
            public const string ShootingGallery = "19,19,house/bow_game,darkworld";
        }

        // Template to jump straight into a replay from the replays folder, with or without the extension (i.e. "replay1"). Empty plays the first replay
        // specName: the player to spectate, by name (i.e. "CPU 8") or just a CPU's number ("8")
        public void TemplateTestReplay(string replayName, string? specName = null)
        {
            quickStartType = QuickStartType.Replay;
            quickStartReplayFileName = replayName;
            quickStartReplaySpecName = specName;
        }

        // Template to jump straight into a training match on mapName, like picking Training in the create offline match menu with
        // default custom settings. Keeps the battle bus on, since training's storm waits for the main character to land from it
        public void TemplateTestTraining(string mapName)
        {
            quickStartType = QuickStartType.Offline;
            quickStartTraining = true;
            quickStartMapName = mapName;
            cpuCount = 1;
        }

        // Template to quickly test an offline match with bots
        public void TemplateTestOfflineWithBots(int aCpuCount)
        {
            cpuCount = aCpuCount;
            quickStartType = QuickStartType.Offline;
        }

        // Template to profile combat under load: spectate bots that spawn in pairs at PairwiseFightSpots across lightworld, each with the
        // next loadout from the pool (DefaultPairwiseFightLoadouts by default), and only fight. Storm frozen so the spots stay safe.
        // All bots smart and hard, since TemplateTestOfflineWithBots already covers dumb bots. The spectated bot cycles several times a
        // second, so the camera keeps jumping across the map and rendering gets stressed too. Left/Right still cycle by hand.
        //
        // Bots are unkillable so fights keep going: otherwise most pairs finish within seconds of spawning, before the game has warmed
        // up, so a capture only sees idle survivors afterwards. For profiling, build with -p:Optimize=true -p:TieredCompilation=false
        // (see src/PerfTools/readme.md). With tiered compilation on, combat code runs unoptimized for its first several seconds whenever it
        // starts, which made fights look ~2-3x more expensive. Waiting before fights start wouldn't help, since that warm-up is per code
        // path. With it off, each method is JIT'd once on first call, so leave the first few seconds of fighting out (--from)
        public void TemplatePairwiseFights(int botCount, List<List<ItemType?>>? loadouts = null)
        {
            unkillable = true;
            // Fixed so runs are comparable, i.e. before and after a perf change. Bots' threaded pathfinding finishes at slightly different
            // times each run, so fights still won't match exactly
            quickStartRngSeed = 1;
            autoCycleSpectateFrames = 10;
            forceBotDifficulty = Shared.BotDifficulty.Hard;
            quickStartType = QuickStartType.Offline;
            quickStartSpectator = true;
            cpuCount = botCount;
            skipBattleBus = true;
            freezeStorm = true;
            forceSmartBots = true;
            forceBehaviorNode = ForceBehaviorNode.Combat;
            startArrows = 99;
            debugSpawnLayout = DebugSpawnLayout.PairwiseFightSpots;
            debugBotLoadouts = loadouts ?? DefaultPairwiseFightLoadouts;
        }

        // Template to stress test crowds: spectate bots packed into one small, overlapping clump in the open desert, each with 5 golden
        // swords, fighting until they kill each other. Every death drops all 5, so the area fills with field items too, stressing collision
        // between many characters and field items in one spot. Bots aren't forced into combat, so survivors also go for the loot. Profile
        // it like TemplatePairwiseFights (see there), though here the load drops off as bots die
        public void TemplateCrowdBrawl(int botCount)
        {
            // Fixed so runs are comparable, see TemplatePairwiseFights
            quickStartRngSeed = 1;
            autoCycleSpectateFrames = 10;
            forceBotDifficulty = Shared.BotDifficulty.Hard;
            quickStartSpectator = true;
            cpuCount = botCount;
            SetQuickStartFromCsv(DebugSpot.OpenArea);
            freezeStorm = true;
            forceSmartBots = true;
            startArrows = 99;
            debugSpawnLayout = DebugSpawnLayout.Crowd;
            debugBotLoadouts = CrowdBrawlLoadouts;
        }

        // Template for testing interactions with another character: offline, you and one frozen bot spawned next to each other at
        // debugSpotCsv, storm frozen, and some rupees/arrows to spend. The numpad drives the bot (see TrainingHotkeys.AddNumpadBotInputs)
        public void TemplateTestWithFrozenBot(string debugSpotCsv)
        {
            quickStartType = QuickStartType.Offline;
            cpuCount = 1;
            botUpdatesDisabled = true;
            freezeStorm = true;
            startRupees = 300;
            startArrows = 20;
            SetQuickStartFromCsv(debugSpotCsv);
        }

        // Template to test two windows side by side, both at the main menu. Good for manually testing create/join flows.
        void TemplateTestTwoWindows()
        {
            if (engineLaunchArgs == null)
            {
                quickStartType = QuickStartType.None;
                windowX = GetTiledWindowX(0);
                windowY = GetTiledWindowY(0);

                otherWindowsToLaunch =
                [
                    new EngineLaunchArgs
                    {
                        QuickStartType = QuickStartType.None,
                        WindowX = GetTiledWindowX(1),
                        WindowY = GetTiledWindowY(1),
                    }
                ];
            }
        }

        // Template to quickly test an online match. playerCount is the total number of windows (this host plus clients), tiled two per row.
        // With autoStart, the host starts the match as soon as all of them have joined
        void TemplateTestOnline(int playerCount, int aCpuCount, bool autoStart, bool aAutoBotTakeover)
        {
            debugWorldHotkeys = false;

            if (engineLaunchArgs == null)
            {
                quickStartType = QuickStartType.Host;
                windowX = GetTiledWindowX(0);
                windowY = GetTiledWindowY(0);
                cpuCount = aCpuCount;

                otherWindowsToLaunch = [];
                for (int i = 1; i < playerCount; i++)
                {
                    otherWindowsToLaunch.Add(new EngineLaunchArgs
                    {
                        QuickStartType = QuickStartType.Client,
                        WindowX = GetTiledWindowX(i),
                        WindowY = GetTiledWindowY(i),
                    });
                }

                autoStartPlayerCount = autoStart ? playerCount : 0;
            }

            autoBotTakeover = aAutoBotTakeover;
        }

        public static int GetTiledWindowX(int windowIndex) => 100 + (windowIndex % 2 * 1350);
        public static int GetTiledWindowY(int windowIndex) => windowIndex / 2 * 900;

        // Tuned on a 4K monitor (3840 x 2160 at 150% display scaling). Other resolutions or scaling may need these allowances tweaked.
        // Allowance for each window's title bar, and for the taskbar at the bottom of the screen
        const int GridTitleBarHeight = 40;
        const int GridTaskbarHeight = 48;
        // The default window scale, so a two window test isn't blown up past what a player sees
        const float GridMaxWindowScale = 5;

        // Lays windowCount windows out in a grid on the primary screen, picking the columns that make them biggest, so every window
        // of a big match test can be watched at once. Returns windowIndex's top left corner and inside size
        public static (int x, int y, uint width, uint height) GetGridWindowRect(int windowIndex, int windowCount)
        {
            int screenW = (int)SFML.Window.VideoMode.DesktopMode.Width;
            int screenH = (int)SFML.Window.VideoMode.DesktopMode.Height - GridTaskbarHeight;
            int bestColumns = 1;
            float bestScale = 0;
            for (int columns = 1; columns <= windowCount; columns++)
            {
                int rows = (windowCount + columns - 1) / columns;
                float scale = MathF.Min((float)screenW / columns / Game.ScreenW, ((float)screenH / rows - GridTitleBarHeight) / Game.ScreenH);
                if (scale > bestScale)
                {
                    bestScale = scale;
                    bestColumns = columns;
                }
            }

            int bestRows = (windowCount + bestColumns - 1) / bestColumns;
            bestScale = MathF.Min(bestScale, GridMaxWindowScale);
            return ((windowIndex % bestColumns) * (screenW / bestColumns), (windowIndex / bestColumns) * (screenH / bestRows),
                (uint)MathF.Max(1, Game.ScreenW * bestScale), (uint)MathF.Max(1, Game.ScreenH * bestScale));
        }

        // Simulated network conditions for online testing. See the simulated* fields for what the numbers mean
        public void TemplateTestOnlineLag(SimulatedLag lag)
        {
            (simulatedLatency, simulatedPacketLoss, simulatedDuplicates) = lag switch
            {
                SimulatedLag.VeryFast => (0.01f, 0f, 0f),
                SimulatedLag.Fast => (0.02f, 0.005f, 0f),
                SimulatedLag.Moderate => (0.05f, 0.01f, 0.001f),
                SimulatedLag.Slow => (0.1f, 0.02f, 0.005f),
                SimulatedLag.VerySlow => (0.18f, 0.05f, 0.01f),
                SimulatedLag.Pathological => (0.3f, 0.1f, 0.02f),
                _ => (0f, 0f, 0f),
            };
        }

        // Call this before profiling allocation issues in VS debugger. Disable some dev code that would add a ton of confounding allocations
        void TemplateTestPrepForAllocProfiling()
        {
            debugProfileMode = true;
            debugWorldHotkeys = false;
            logBotStories = false;
        }

        public void TemplateMidBotVisibility()
        {
            logBotStories = true;
            botDebugTextMode = BotDebugTextMode.All;
            showAllMinimapDots = true;
        }

        public void TemplateMaxBotVisibility()
        {
            logBotStories = true;
            botDebugTextMode = BotDebugTextMode.All;
            showBotHitZones = true;
            showBotGridCoordsPath = true;
            showNavMesh = true;
            showPopulationDebugText = true;
            showStormPhaseDebugText = true;
            showAllMinimapDots = true;
        }

        // Runs a scenario suite in a match (see TestScenarioRunner), starting on startScenarioName if given, i.e. nameof(BotCombatTestScenarios.TestBowHitsTarget).
        // Manual mode (no autoRun): the scenario is set up and waits. Press F10 to hand the main character to the bot, which starts the scenario's
        // clock, Home to reset it, and Delete / Insert for the next / previous one. PASS / FAIL shows as a HUD alert and a log line
        void TemplateRunTestScenarios(TestScenarioSuite suite, bool autoRun = false, string? startScenarioName = null)
        {
            List<Func<TestScenario>> scenarios = suite.GetScenarios();
            int startIndex = 0;
            if (startScenarioName != null)
            {
                startIndex = scenarios.FindIndex(s => s.Method.Name == startScenarioName);
                if (startIndex < 0)
                {
                    throw new ArgumentException($"No scenario named {startScenarioName} in suite {suite.name}.", nameof(startScenarioName));
                }
            }
            testScenarioRunner = new TestScenarioRunner(this, suite, startIndex, scenarios.Count - 1, autoRun, exitWhenDone: false);
        }

        // Watches a bots only match in real time and measures how often bots get stuck (see BotStuckRunner). Pauses on each stuck bot with the
        // camera locked on it: \ unpauses to watch, ] moves on to the next stuck bot. The report is logged after seconds of world time
        void TemplateRunBotStuck(int bots = 30, int seconds = 60, int? seed = null)
        {
            BotStuckConfig config = new() { bots = bots, seconds = seconds, seed = seed };
            botStuckRunner = new BotStuckRunner(this, config, 0, automated: false);
        }

        // Runs one online match test by hand (see MatchTestRunner), i.e. nameof(OnlineMatchTests.TestClientLeaves). This window hosts and opens
        // the client windows, which run RunDebugScenario too, so ad-hoc debug code after this call applies to every window and can't desync them.
        // With automated, every window exits when the test is done, like the orchestrator's runs
        void TemplateRunMatchTest(string testName, bool automated = false)
        {
            int playerIndex = engineLaunchArgs?.PlayerIndex ?? 0;
            matchTestRunner = new MatchTestRunner(this, testName, playerIndex, automated);
            if (engineLaunchArgs != null)
            {
                return;
            }

            MatchTest test = matchTestRunner.test;
            EngineLaunchArgs hostArgs = MatchTestOrchestrator.CreateLaunchArgs(test, testName, 0, automated: false);
            quickStartType = hostArgs.QuickStartType;
            cpuCount = hostArgs.CpuCount;
            autoStartPlayerCount = hostArgs.AutoStartPlayerCount;
            windowX = hostArgs.WindowX;
            windowY = hostArgs.WindowY;
            windowWidth = hostArgs.WindowWidth;
            windowHeight = hostArgs.WindowHeight;
            otherWindowsToLaunch = [];
            for (int i = 1; i < test.playerCount; i++)
            {
                otherWindowsToLaunch.Add(MatchTestOrchestrator.CreateLaunchArgs(test, testName, i, automated: false));
            }
        }

        // Quickly test a bot behavior node being enacted. Drops you straight into a match with the BN turned on and the bot takeover on
        void TemplateTestBotBN(string debugSpot, ForceBehaviorNode forceBehaviorNode)
        {
            quickStartType = QuickStartType.Offline;
            autoBotTakeover = true;
            botUpdatesDisabled = false;
            this.forceBehaviorNode = forceBehaviorNode;
            SetQuickStartFromCsv(debugSpot);
        }

        void TemplateTestBotTakeover(string debugSpot)
        {
            quickStartType = QuickStartType.Offline;
            botUpdatesDisabled = false;
            SetQuickStartFromCsv(debugSpot);
        }
    }

    // Rough network quality presets for TemplateTestOnlineLag, from a LAN-like connection (NearInstant) up to severe congestion or dialup (Pathological)
    public enum SimulatedLag
    {
        NearInstant,
        VeryFast,
        Fast,
        Moderate,
        Slow,
        VerySlow,
        Pathological
    }
}
