using SFML.Graphics;
using SFML.Window;
using Shared;
using System.Diagnostics;

namespace Royale2D
{
    // Contains useful code only for local testing.
    public partial class Debug
    {
        static readonly FilePath debugSavedPosFilePath = PathConstants.appFolderPath.AppendFile("DebugSavedPos.txt");

#if DEBUG
        public static Debug? main;
        public const bool IsDebugBuild = true;
#else
        // The Debug singleton should never be set in release mode. Only for quick local dev testing.
        public static Debug? main = null;
        public const bool IsDebugBuild = false;
#endif

        #region field definitions
        // Every character in a match uses the default skin
        public bool disableSkins;
        // Skin folder name, i.e. "Yoshi". Picked as the main character's skin on launch, as if chosen in the skins menu
        public string? startSkin;
        // Also loads the skin workspace's skins that aren't in assets/skins: rejected ones, and any un-rejected or added since the last skin export
        public bool showRejectedSkins;
        public PolishTweaker polishTweaker = new();
        public bool unlimitedFPS;
        public bool showHitboxes;
        public bool breakpoint;
        public bool autoBotTakeover;
        public GridCoords? hitTileCoords;
        public bool showActorGrid;
        // Highlight what the spectated character's sword swing would cut, shovel would dig and hammer would pound right now
        public bool showSwordCutTarget;
        public bool showShovelDigTarget;
        public bool showHammerStakeTarget;
        // Held shift (or left control if shift is bound) speed boost. Only applies to your own character, read through GetCharSpeedModifier
        public int charSpeedModifier = 1;

        public int GetCharSpeedModifier(Character character)
        {
            return character.IsMainChar() ? charSpeedModifier : 1;
        }
        public List<EngineLaunchArgs> otherWindowsToLaunch = [];
        public int? windowX;
        public int? windowY;
        // Set by launch args, see EngineLaunchArgs.WindowWidth
        public uint? windowWidth;
        public uint? windowHeight;
        // Full screen like the option, without saving it to the options file
        public bool forceFullScreen;

        public bool disableMusic;
        // Like the Disable Shaders option, without saving it to options. Startup only, since shaders load once
        public bool disableShaders;
        // For tuning the current music's loop points by ear
        public bool musicLoopAdjustMode;

        public string quickStartMapName;
        // Items that never spawn, as if switched off in the item switch (chests, shops, spawn items). Replays must be watched with the
        // same list they were recorded with, or chest rolls play out differently. i.e. [ItemType.flippers] keeps swim incidents out of stuck runs
        public HashSet<ItemType> debugItemsOff = [];
        public string quickStartReplayFileName = "";
        // Replay quick start only. The player to spectate once it starts, by name (i.e. "CPU 8") or just a CPU's number ("8")
        public string? quickStartReplaySpecName;
        public IntPoint quickStartPos;
        public string quickStartSection = "";
        // Offline quick start only. Spectator watches a bots only match
        public bool quickStartSpectator;
        // Offline quick start only. Starts a training match (MatchSettings.isTraining) with cpuCount clamped to 0 or 1 bots, ignoring teams
        public bool quickStartTraining;
        // While spectating, moves to the next character after this many frames on the same one. 0 is off. Left/Right still work
        public int autoCycleSpectateFrames;
        // Records frame times for this many sim seconds of the first match, after skipping its first frameTimeRecordSkipSeconds, then writes
        // FrameTimeRecorder's summary and CSV to the debug folder. 0 is off
        public int frameTimeRecordSeconds;
        public int frameTimeRecordSkipSeconds = 15;
        FrameTimeRecorder? frameTimeRecorder;

        public void RecordFrameTime(long frameStartTimestamp, long updateTicks, long renderTicks, long displayTicks, int simSteps)
        {
            if (frameTimeRecordSeconds <= 0) return;
            // Each window in a match test writes its own files
            string fileSuffix = matchTestRunner != null ? $"_p{matchTestRunner.playerIndex}" : "";
            frameTimeRecorder ??= new FrameTimeRecorder(frameTimeRecordSkipSeconds, frameTimeRecordSeconds, fileSuffix);
            frameTimeRecorder.Record(frameStartTimestamp, updateTicks, renderTicks, displayTicks, simSteps);
            // A match test ends the match itself, with every window leaving cleanly
            if (closeGameAfterFrameTimes && frameTimeRecorder.done && matchTestRunner == null)
            {
                Game.window.Close();
            }
        }
        Character? autoCycleSpecCharacter;
        int autoCycleFramesOnSpecCharacter;
        public int? quickStartRngSeed;

        public bool isTeams;
        public int teamCount;
        public int teamSize;
        public Dictionary<int, int> offlinePlayerAllianceOverrides = [];
        public bool skipBattleBus;
        public int? battleBusMaxTime;
        // Tints the battle bus map by bot landing weight and shows the weight under the cursor
        public bool showLandingHeatmap;
        // Bots pick landing spots uniformly instead of by LandingHeatmap, i.e. so harness runs cover the whole map
        public bool unbiasedBotLandings;
        // Bots land in the safe zone even when it's too small for them all to spread out, i.e. harness runs starting on a late twilight circle
        public bool botsAlwaysLandInSafeZone;
        public bool debugStorm;
        // The storm never updates, so it stays at its starting size and phase
        public bool freezeStorm;
        // Offline quick start only. Moon pearl mode's pearls drain everywhere from the start, so this alone tests a draining pearl. False turns it off on a map that defaults to it
        public bool? forceMoonPearlMode;
        // Offline quick start only. The Twilight Start Circle custom setting
        public int? forceStormStartCircle;
        // Quick start only (offline and online host). Sets the match's Camera Size and Allow Widescreen, which still need High Fidelity
        // (and, in a window, a Window Scale above 1x for zoom) to show
        public float? forceCameraZoom;
        public bool forceWidescreen;
        // Offline quick start only. Switches flippers off in the match's rules, so nobody can swim, bots never path through water and
        // anyone knocked into deep water is put back on land. Lets harness runs ignore swimming issues. Saved with replays like any rule
        public bool noSwimming;
        // Offline quick start only. Turns off the match's Roll setting. Saved with replays like any rule
        public bool disableRoll;
        // Offline quick start only. Everyone spawns with flippers, added to the match's fixed spawn items (in the first free slot), so
        // harness runs hit swimming issues far more often. Saved with replays like any rule
        public bool spawnWithFlippers;
        // The same with pegasus boots, so harness runs hit dashing issues far more often
        public bool spawnWithBoots;
        // Offline quick start only. Switches these items off in the match's rules, so they never show up, i.e. for a control run without
        // newer bot item use. Saved with replays like any rule
        public List<ItemType> bannedItems = [];
        // Seconds each character's moon pearl mode pearl starts with instead of the max
        public int? moonPearlStartSeconds;
        // A crystal drop's landing spot shows right where the main character starts (i.e. the quick start spot), dropping after the usual warning
        public bool debugCrystal;

        // Arrows, rods, sword beams, boomerangs and hookshots fly above everything off ledges until slope tiles reground them
        public bool projFlyAboveOffLedges;
        // Every human player's sword swing's bot danger zone stays forever where it was swung, for testing how bots path around danger
        public bool lingeringSwordDangerZones;

        public bool oneShotKill;
        // A killing blow refills health instead, still hurting and knocking back, so fights keep going (i.e. for TemplatePairwiseFights)
        public bool unkillable;
        // Online: ignores every input message from other players, like a stalled connection
        public bool dropReceivedInputs;
        // Cuccos start one hit away from summoning a swarm
        public bool cuccoOneHitFromSwarm;
        // Everything thrown into water makes a fish leap out, instead of only some
        public bool alwaysSpawnFish;
        public int startRupees;
        public int startArrows;
        // Offline quick starts only
        public int? startHearts;
        public int? startMagic;
        // Every random pickup roll (bushes, grass, pots, etc) drops this instead
        public PickupType? forcePickupType;
        // Signs and the Book of Mudora only pick from these tips
        public List<List<string>>? forceTips;

        public int? sword;
        public int? shield;

        public bool hasEverything;
        public bool passiveItemSlot;
        public bool framePerfectWalk;
        
        public bool paused;
        public bool debugWorldHotkeys;
        // Minimap shows every living character, not just yours (and allies in teams)
        public bool showAllMinimapDots;
        // Top left line with the storm phase and BotPrioritizer population counts
        public bool showPopulationDebugText;
        // Puts the storm phase in debugString1
        public bool showStormPhaseDebugText;
        // Online input delay, stalls, time sync skips and per-peer slack
        public bool showNetDebugText;

        public EngineLaunchArgs? engineLaunchArgs;

        public List<ItemType?>? debugItems;

        // Set when a scenario suite is running. Its hotkeys (Home, Insert, Delete) only apply then
        public TestScenarioRunner? testScenarioRunner;
        // Set when this process is part of an online match test, automated or from TemplateRunMatchTest
        public MatchTestRunner? matchTestRunner;
        // Set when measuring how often bots get stuck, automated or from TemplateRunBotStuck
        public BotStuckRunner? botStuckRunner;
        // Set when reviewing bot deaths over whole matches, always automated
        public BotDeathRunner? botDeathRunner;
        public bool isRunningTests => testScenarioRunner?.isAutoRunning == true || matchTestRunner?.isAutomated == true || botStuckRunner?.isAutomated == true
            || botDeathRunner != null;
        public Action<WorldSection, FdPoint>? addDebugActors;

        // Each bot records its log lines and pathfinding results in memory (see BotStory)
        public bool logBotStories;
        // How much of each pathfinding query goes into bot stories. Full is most of a story's size
        public BotStoryPathfinding botStoryPathfinding = BotStoryPathfinding.Full;

        public bool pauseOnReplayDesyncReached;
        // If non-zero, replays pause a few frames before reaching this frame
        public int replayDesyncFrame;

        // Debug hotkey effects aren't recorded in replays, so a replay saved with them on plays back differently
        public static bool ReplaySavingBlockedByDebugHotkeys() => main?.debugWorldHotkeys == true;

        #endregion

        // Set in RunDebugScenario. Program.cs then drops this Debug object, so a Debug build plays like release
        public bool ignoreDebugInDebug;

        // Optional partial methods: if no file implements them, the compiler removes them and their calls. Adding one file beside
        // AdHocDebugScenarios.cs (i.e. AdHocDebugTemp.cs) that implements both replaces RunDebugScenario, without editing any other file:
        //   static partial void MarkScenarioOverride(ref bool has) => has = true;
        //   partial void RunScenarioOverride() { ... }
        static partial void MarkScenarioOverride(ref bool has);
        partial void RunScenarioOverride();

        public static bool HasScenarioOverride()
        {
            bool has = false;
            MarkScenarioOverride(ref has);
            return has;
        }

        // Don't modify this constructor directly if doing ad-hoc changes to test something. Change AdHocDebugScenarios.cs instead
        public Debug(EngineLaunchArgs? engineLaunchArgs = null)
        {
            this.engineLaunchArgs = engineLaunchArgs;

            SaveOriginalBotMaxVisitedTiles();

            // DO NOT CHANGE THESE IF AD-HOC TESTING. Change AdHocDebugScenarios.cs
            EnableAllPerfMetrics();
            disableMusic = true;
            quickStartMapName = "lightworld";
            disableDirectConnections = true;

            // Headless scenario suite runs take priority over whatever RunDebugScenario would pick (see TestScenarioRunner)
            if (engineLaunchArgs?.MatchTestAutomated == true)
            {
                matchTestRunner = new MatchTestRunner(this,engineLaunchArgs.MatchTestName!, engineLaunchArgs.PlayerIndex, automated: true);
            }
            else if (engineLaunchArgs?.BotStuckSettings != null)
            {
                botStuckRunner = new BotStuckRunner(this, BotStuckConfig.Parse(engineLaunchArgs.BotStuckSettings), engineLaunchArgs.BotStuckRunIndex, automated: true);
            }
            else if (engineLaunchArgs?.BotDeathSettings != null)
            {
                botDeathRunner = new BotDeathRunner(this, BotDeathConfig.Parse(engineLaunchArgs.BotDeathSettings), engineLaunchArgs.BotDeathMatchIndex);
            }
            bool hasHarnessRunner = matchTestRunner != null || botStuckRunner != null || botDeathRunner != null;
            testScenarioRunner = !hasHarnessRunner ? TestScenarioRunner.TryCreateFromEnvVar(this) : null;
            if (testScenarioRunner == null && !hasHarnessRunner && !TryRunLaunchScenario())
            {
                if (HasScenarioOverride())
                {
                    Logger.Log("Debug scenario from a scenario override file (i.e. AdHocDebugTemp.cs) instead of RunDebugScenario");
                    RunScenarioOverride();
                }
                else
                {
                    RunDebugScenario();
                }
            }
            if (ignoreDebugInDebug) return;

            ApplyEngineLaunchArgs();
            ApplyNetcodeConfig();
            LaunchOtherWindows();
        }

        public void Update()
        {
            StartNetcodeIfApplicable();
            World? world = Match.current?.world;

            if (matchTestRunner != null)
            {
                matchTestRunner.Update();

                // Automated runs are isolated from every other debug key, like test scenario auto runs. Manual runs keep them all
                if (matchTestRunner.isAutomated)
                {
                    return;
                }
            }

            if (world != null && quickStartReplaySpecName != null && world.match is ReplayMatch)
            {
                SpectateQuickStartReplayPlayer(world, quickStartReplaySpecName);
                quickStartReplaySpecName = null;
            }

            if (world != null && botStuckRunner != null)
            {
                botStuckRunner.Update(world);

                // Like test scenario auto runs, automated runs are isolated from every other debug key
                if (botStuckRunner.isAutomated)
                {
                    UpdateFastForwardFpsLimit(Game.window);
                    return;
                }
            }

            if (world != null && botDeathRunner != null)
            {
                botDeathRunner.Update(world);
                UpdateFastForwardFpsLimit(Game.window);
                return;
            }

            if (world != null && testScenarioRunner != null)
            {
                testScenarioRunner.Update(world);

                // Auto runs are isolated from every other debug key, so nothing can interfere with the results. Manual runs keep them all
                if (testScenarioRunner.isAutoRunning)
                {
                    UpdateFastForwardFpsLimit(Game.window);
                    return;
                }
            }

            // Debug keys are already hidden while typing, but nothing below needs to run then either. Except fast forward, which has to
            // turn off, or holding Space into typing would leave it stuck on
            if (Game.input.isCapturingText)
            {
                UpdateFastForwardFpsLimit(Game.window);
                return;
            }

            polishTweaker.Update();
            UpdateMessageMenuSamples();
            if (world != null) UpdateHudMocks(world);

            // Enters music loop adjust mode, and pressing again jumps back to just before the loop end
            if (Game.input.IsKeyPressed(Keyboard.Key.F11))
            {
                //EnterMusicLoopAdjustMode();
            }
            // Its keys overlap with world hotkeys and training hotkeys (PageUp / PageDown), so those are skipped while it's on
            if (musicLoopAdjustMode)
            {
                UpdateMusicLoopAdjustMode();
                return;
            }

            if (Game.input.IsKeyPressed(Keyboard.Key.P))
            {
                TogglePerfMetrics(hideGraphs: false);
            }
            else if (Game.input.IsKeyPressed(Keyboard.Key.O))
            {
                TogglePerfMetrics(hideGraphs: true);
            }
            else if (Game.input.IsKeyPressed(Keyboard.Key.R))
            {
                // Hot reload
                Assets.LoadGuis();
                PolishData.Reload();
                polishTweaker.OnPolishDataReloaded();
                if (Match.current == null) Menu.ChangeMenu(new MainMenu());
            }
            else if (Game.input.IsKeyPressed(Keyboard.Key.V))
            {
                PrintGpuMemoryReport();
            }

            if (world != null && debugWorldHotkeys)
            {
                Character? chr = world.mainCharacter;

                if (Game.input.IsKeyPressed(Keyboard.Key.F1))
                {
                    showHitboxes = !showHitboxes;
                }
                else if (Game.input.IsKeyPressed(Keyboard.Key.F2))
                {
                    showActorGrid = !showActorGrid;
                }
                else if (chr != null && Game.input.IsKeyPressed(Keyboard.Key.F3))
                {
                    chr.colliderComponent.disabled = !chr.colliderComponent.disabled;
                }
                else if (Game.input.IsKeyPressed(Keyboard.Key.F4))
                {
                    showBotGridCoordsPath = !showBotGridCoordsPath;
                    showNavMesh = showBotGridCoordsPath;
                }
                else if (chr != null && Game.input.IsKeyPressed(Keyboard.Key.F5))
                {
                    debugSavedPosFilePath.WriteAllText(chr.pos.x.intVal + "," + chr.pos.y.intVal + "," + chr.section.name + "," + chr.dir.ToString());
                }
                else if (Game.input.IsKeyPressed(Keyboard.Key.F6))
                {
                    showSwordCutTarget = !showSwordCutTarget;
                }
                else if (chr != null && Game.input.IsKeyPressed(Keyboard.Key.F7))
                {
                    if (debugSavedPosFilePath.Exists())
                    {
                        string text = debugSavedPosFilePath.ReadAllText();
                        FdPoint pos = new FdPoint(int.Parse(text.Split(',')[0]), int.Parse(text.Split(',')[1]));
                        string sectionName = text.Split(',')[2];
                        string dirStr = text.Split(',')[3];
                        if (dirStr == "Up") chr.directionComponent.Change(Direction.Up);
                        if (dirStr == "Down") chr.directionComponent.Change(Direction.Down);
                        if (dirStr == "Left") chr.directionComponent.Change(Direction.Left);
                        if (dirStr == "Right") chr.directionComponent.Change(Direction.Right);
                        chr.ChangeSectionDebug(sectionName, pos);
                    }
                }
                else if (Game.input.IsKeyPressed(Keyboard.Key.F8))
                {
                    showShovelDigTarget = !showShovelDigTarget;
                }
                else if (Game.input.IsKeyPressed(Keyboard.Key.F9))
                {
                    showHammerStakeTarget = !showHammerStakeTarget;
                }
                // DO NOT USE F10 - reserved for bot takeover
                // DO NOT USE F12 - reserved for screenshots
                else if (chr != null && Game.input.IsKeyPressed(Keyboard.Key.LBracket))
                {
                    hasEverything = !hasEverything;
                    chr.health.value = chr.health.maxValue;
                    chr.magic.value = chr.magic.maxValue;
                    chr.arrows.value = 99;
                    chr.rupees.value = 999;
                }
                else if (chr != null && Game.input.IsKeyPressed(Keyboard.Key.Semicolon))
                {
                    // Not the dead, which healing wouldn't bring back properly
                    foreach (Character character in chr.world.characters)
                    {
                        if (character.health.value > 0) character.health.value = character.health.maxValue;
                    }
                }
                else if (chr != null && Game.input.IsKeyPressed(Keyboard.Key.Quote))
                {
                    chr.magic.value = chr.magic.maxValue;
                }
                else if (chr != null && Game.input.IsKeyPressed(Keyboard.Key.J))
                {
                    chr.health.value = Damager.GetDamageFromStr("0.5");
                }
                else if (chr != null && Game.input.IsKeyPressed(Keyboard.Key.B))
                {
                    if (chr.bunnyComponent.isBunny) chr.bunnyComponent.Unbunnify();
                    else chr.bunnyComponent.Bunnify(60 * 100, null);
                }
                else if (chr != null && Game.input.IsKeyPressed(Keyboard.Key.U))
                {
                    // A game accurate hit through the normal damage path (invuln, flinch, hurt state, mail), knocked back away from where you face
                    Damager damager = Damagers.damagers[DamagerType.debug];
                    damager.damage = Damager.GetDamageFromStr("0.5");
                    chr.damagableComponent.ApplyDamage(damager, null, null, chr.directionComponent.ForwardFdVec(1) * -1);
                }
                // PageUp / PageDown and the numpad are training hotkeys, which debug world hotkeys turn on too (see TrainingHotkeys)
                else if (chr != null && Game.input.IsKeyPressed(Keyboard.Key.N))
                {
                    chr.burnableComponent.Burn(BurnableComponent.DefaultBurnTime, DamagerType.lamp, null);
                }
                else if (chr != null && Game.input.IsKeyPressed(Keyboard.Key.I))
                {
                    chr.ChangeState(new FrozenState(chr));
                }
                else if (chr != null && Game.input.IsKeyPressed(Keyboard.Key.Comma))
                {
                    chr.ChangeState(new StunState(chr, FdPoint.Zero, StunState.DefaultStunTime * 3));
                }
                else if (chr != null && Game.input.IsKeyPressed(Keyboard.Key.K))
                {
                    DebugKillCharacter(world, chr);
                }
                else if (Game.input.IsKeyPressed(Keyboard.Key.L))
                {
                    DebugKillAllBotsExceptOne(world);
                }
                // Lets a scenario set up with frozen bots before they start acting
                else if (Game.input.IsKeyPressed(Keyboard.Key.End))
                {
                    botUpdatesDisabled = !botUpdatesDisabled;
                }
                else if (Game.input.IsKeyPressed(Keyboard.Key.Backspace))
                {
                    paused = true;
                    frameAdvance = true;
                }
                else if (Game.input.IsKeyPressed(Keyboard.Key.Backslash))
                {
                    paused = false;
                }

                Keyboard.Key? walkFastKey = GetUnboundKey(Keyboard.Key.LShift, Keyboard.Key.LControl);
                charSpeedModifier = walkFastKey != null && Game.input.IsKeyHeld(walkFastKey.Value) ? 5 : 1;

                if (world.storm != null)
                {
                    if (Game.input.IsKeyHeld(Keyboard.Key.Grave)) world.storm.isFastStormTimer = true;
                    else world.storm.isFastStormTimer = false;
                }
            }

            if (world != null)
            {
                UpdateFastForwardFpsLimit(Game.window);
            }
        }

        void EnterMusicLoopAdjustMode()
        {
            musicLoopAdjustMode = true;
            MusicInstance musicInstance = MusicManager.main.musicInstance;
            if (musicInstance.music != null && musicInstance.musicData.hasLoopPoints)
            {
                float jumpPos = Math.Max(0, musicInstance.musicData.loopEndPos - 2);
                MusicSeeker.SetPlayingOffset(musicInstance.music, jumpPos);
            }
        }

        void UpdateMusicLoopAdjustMode()
        {
            MusicInstance musicInstance = MusicManager.main.musicInstance;
            if (musicInstance.music == null || !musicInstance.musicData.hasLoopPoints)
            {
                debugString1 = "Music loop adjust: no looping music playing";
                debugString2 = "";
                debugString3 = "";
                return;
            }

            MusicData musicData = musicInstance.musicData;
            float duration = musicInstance.music.Duration.AsSeconds();
            float startDelta = 0;
            float endDelta = 0;
            if (Game.input.IsKeyHeld(Keyboard.Key.Insert)) startDelta += 0.01f;
            if (Game.input.IsKeyHeld(Keyboard.Key.Delete)) startDelta -= 0.01f;
            if (Game.input.IsKeyHeld(Keyboard.Key.PageUp)) endDelta += 0.01f;
            if (Game.input.IsKeyHeld(Keyboard.Key.PageDown)) endDelta -= 0.01f;

            if (startDelta != 0 || endDelta != 0)
            {
                // Rounded so repeated 0.01 steps don't drift from what gets typed into the file name
                musicData.loopStartPos = Math.Clamp(MathF.Round(musicData.loopStartPos + startDelta, 2), 0, musicData.loopEndPos - 0.01f);
                musicData.loopEndPos = Math.Clamp(MathF.Round(musicData.loopEndPos + endDelta, 2), musicData.loopStartPos + 0.01f, duration);
                MusicSeeker.SetLoopPoints(musicInstance.music, musicData.loopStartPos, musicData.loopEndPos);
            }

            debugString1 = $"Music loop adjust: {musicData.name} ({musicInstance.music.PlayingOffset.AsSeconds():F2}s)";
            debugString2 = $"Loop start: {musicData.loopStartPos:F2} (Insert / Delete)";
            debugString3 = $"Loop end: {musicData.loopEndPos:F2} (PageUp / PageDown)";
        }

        public string debugString1 = "";
        public string debugString2 = "";
        public string debugString3 = "";

        public void RenderToScreen(Drawer drawer)
        {
            string debugStatus = "";
            if (Debugger.IsAttached) debugStatus = "DEBUGGING";
            if ((Match.current as OnlineMatch)?.isHost == true) debugStatus = debugStatus.DelimAppend(",HOST");
            if ((Match.current as OnlineMatch)?.isClient == true) debugStatus = debugStatus.DelimAppend(",CLIENT");

            if (debugStatus != "")
            {
                //drawer.DrawText(debugStatus, 0, 10, fontType: FontType.Small, batch: false);
            }

            //debugString1 = (Match.current as OnlineMatch)?.world?.inputSyncer?.inputSyncDatas?.FirstOrDefault()?.latestFrameOfTheirsIAcked.ToString() ?? "";
            //debugString2 = (Match.current as OnlineMatch)?.world?.inputSyncer?.inputSyncDatas?.FirstOrDefault()?.latestFrameOfMineTheyAcked.ToString() ?? "";
            //debugString3 = (Match.current as OnlineMatch)?.world?.frameNum.ToString() ?? "";

            /*
            ushort? myPing = (Match.current as OnlineMatch)?.matchUdpClient?.client?.ServerConnection?.GetUshortPing(false);
            debugString1 = "My ping: " + (myPing != null ? myPing.ToString() : "?");

            ushort? otherPlayerPing = (Match.current as OnlineMatch)?.otherPlayer?.ping;
            debugString2 = "Other ping: " + (otherPlayerPing != null ? otherPlayerPing.ToString() : "?");

            int? delayFrames = (Match.current as OnlineMatch)?.world?.inputSyncer?.inputDelayFrames;
            debugString3 = "Delay frames: " + (delayFrames != null ? delayFrames.ToString() : "?");
            */

            //debugString1 = Match.current?.world?.mainCharacter?.pos.ToString() ?? "";
            if (showStormPhaseDebugText && Match.current?.world != null)
            {
                debugString1 = "Storm phase: " + Match.current.world.storm.stormPhase;
            }

            if (debugString1 != "") drawer.DrawText(debugString1, 0, 20, fontType: FontType.Small);
            if (debugString2 != "") drawer.DrawText(debugString2, 0, 30, fontType: FontType.Small);
            if (debugString3 != "") drawer.DrawText(debugString3, 0, 40, fontType: FontType.Small);

            if (showPopulationDebugText && Match.current?.world?.botPrioritizer is BotPrioritizer botPrioritizer)
            {
                string populationText = $"Phase {Match.current.world.storm.stormPhase}, active {botPrioritizer.activeCount} (min {botPrioritizer.minActiveCount}, max {botPrioritizer.maxActiveCount}){(botPrioritizer.isUnderpopulated ? " underpopulated" : "")}{(botPrioritizer.isOverpopulated ? " overpopulated" : "")}";
                drawer.DrawText(populationText, 0, 50, fontType: FontType.Small);

                World world = Match.current.world;
                int smartTarget = forcedSmartBotCount ?? world.botGovernor.smartBotCount;
                string governorText = $"Smart {botPrioritizer.currentSmartCount}/{smartTarget}{(forcedSmartBotCount != null ? " (forced)" : "")}, skipped {world.botGovernor.skipFraction:P0}, frame work {world.botGovernor.workFraction:P0}, smart wait {world.botWorkScheduler.highPriorityWaitMs:0}ms";
                drawer.DrawText(governorText, 0, 60, fontType: FontType.Small);
            }

            if (showNetDebugText && Match.current is OnlineMatch onlineMatch && onlineMatch.onlineWorldHost?.inputSyncer is InputSyncer inputSyncer)
            {
                RenderNetDebugText(drawer, onlineMatch, inputSyncer);
            }

            RenderPerfCharts(drawer);
        }

        // Slack is how many frames of a peer's inputs this client had past its current frame (below 0 is a stall).
        // Advantage is how many frames this client is running ahead of that peer; time sync skips a step when it reaches 1
        static void RenderNetDebugText(Drawer drawer, OnlineMatch onlineMatch, InputSyncer inputSyncer)
        {
            int y = 60;
            drawer.DrawText($"Delay {inputSyncer.delayFrames}, ping {onlineMatch.mainPlayer.ping?.ToString() ?? "?"}, stalls/s {inputSyncer.stallsLastSecond}, sync skips/s {inputSyncer.timeSyncSkipsLastSecond} (total {inputSyncer.totalTimeSyncSkips})", 0, y, fontType: FontType.Small);
            foreach (RemotePlayerSyncedInputs remotePlayer in inputSyncer.remotePlayers)
            {
                y += 10;
                string status = remotePlayer.disconnected ? " (disconnected)" : remotePlayer.noMoreInputs ? " (not waited on)" : "";
                drawer.DrawText($"{remotePlayer.name}{status}: ping {remotePlayer.playerData.ping?.ToString() ?? "?"}, slack {remotePlayer.mySlack}, advantage {remotePlayer.timeSyncAdvantage:0.0}", 0, y, fontType: FontType.Small);
            }
        }

        public void RenderToWorld(Drawer drawer, WorldSection section, ColliderGrid colliderGrid)
        {
            if (showNavMesh)
            {
                RenderNavMesh(drawer, section);
            }

            if (showBotGridCoordsPath)
            {
                // GridCoordsPathData.path can be actively Clear()/Add()'d by ThreadedBotWorkScheduler's worker
                // thread while this renders it on the main thread - a plain List<T> isn't safe for that, so refuse
                // to render rather than risk an exception or corrupted read.
                if (!singleThreadedPathfinding)
                {
                    if (!warnedShowBotGridCoordsPathRequiresNonThreadedPathfinding)
                    {
                        Logger.Log("showBotGridCoordsPath requires multithreadedPathfinding to be off; not rendering bot grid coords paths.");
                        warnedShowBotGridCoordsPathRequiresNonThreadedPathfinding = true;
                    }
                }
                else
                {
                    RenderBotGridCoordsPath(drawer, section);
                }
            }

            if (section.world.match is not ReplayMatch && !Options.main.showBotDebugText && botDebugTextMode != BotDebugTextMode.None)
            {
                BotDebugTextRenderer.Render(drawer, section, botDebugTextMode == BotDebugTextMode.Spectated);
            }

            if (showBotHitZones)
            {
                RenderBotHitZones(drawer, section);
            }

            if (showHitboxes)
            {
                RenderBotDangerZones(drawer, section);
            }

            if (showSwordCutTarget)
            {
                RenderSwordCutTarget(drawer, section);
            }

            if (showShovelDigTarget)
            {
                RenderShovelDigTarget(drawer, section);
            }

            if (showHammerStakeTarget)
            {
                RenderHammerStakeTarget(drawer, section);
            }
        }

        static Character? GetToolTargetCharacter(WorldSection section)
        {
            Character? character = section.world.specCharacter;
            return character?.section == section ? character : null;
        }

        static void RenderSwordCutTarget(Drawer drawer, WorldSection section)
        {
            if (GetToolTargetCharacter(section) is not Character character) return;
            // The attack key swings the best sword owned
            FdPoint contactPos = CharState.GetSwordSwingContactPos(character, SwordSwingState.GetSwordForLevel(character.inventory.SwordLevel()));
            RenderToolTarget(drawer, contactPos, character.baseLayer.GetTileClumpAt(contactPos, TileClumpTags.Cuttable), new SFML.Graphics.Color(255, 0, 0));
        }

        static void RenderHammerStakeTarget(Drawer drawer, WorldSection section)
        {
            if (GetToolTargetCharacter(section) is not Character character) return;
            FdPoint contactPos = HammerState.GetHammerContactPos(character);
            RenderToolTarget(drawer, contactPos, character.baseLayer.GetTileClumpAt(contactPos, TileClumpTags.Stake), new SFML.Graphics.Color(255, 220, 0));
        }

        // Digging has no existing tile clump to target, just a 16x16 aligned block of diggable tiles, so the block is always outlined
        // and only filled in if it would be dug
        static void RenderShovelDigTarget(Drawer drawer, WorldSection section)
        {
            if (GetToolTargetCharacter(section) is not Character character) return;
            FdPoint digPos = ShovelState.GetDigPos(character);
            GridCoords digBlockCoords = ShovelState.GetDigBlockCoords(digPos);
            bool diggable = ShovelState.IsDigBlockDiggable(character.baseLayer, digBlockCoords);
            RenderToolTarget(drawer, digPos, digBlockCoords.j * 8, digBlockCoords.i * 8, 16, 16, diggable, new SFML.Graphics.Color(255, 140, 0));
        }

        static void RenderToolTarget(Drawer drawer, FdPoint contactPos, TileClumpInstance? target, SFML.Graphics.Color color)
        {
            if (target is TileClumpInstance t)
            {
                RenderToolTarget(drawer, contactPos, t.j1 * 8, t.i1 * 8, t.GetPixelWidth(), t.GetPixelHeight(), true, color);
            }
            else
            {
                RenderToolContactPos(drawer, contactPos, color);
            }
        }

        // A filled rect is what the tool would act on, an unfilled one is a candidate it wouldn't
        static void RenderToolTarget(Drawer drawer, FdPoint contactPos, int x, int y, int w, int h, bool filled, SFML.Graphics.Color color)
        {
            SFML.Graphics.Color outlineColor = new SFML.Graphics.Color(color.R, color.G, color.B, 220);
            if (filled)
            {
                drawer.DrawRectWH(x, y, w, h, true, new SFML.Graphics.Color(color.R, color.G, color.B, 96), 1, outlineColor, ZIndex.UIGlobal);
            }
            else
            {
                drawer.DrawRectWH(x, y, w, h, false, outlineColor, 1, zIndex: ZIndex.UIGlobal);
            }
            RenderToolContactPos(drawer, contactPos, color);
        }

        static void RenderToolContactPos(Drawer drawer, FdPoint contactPos, SFML.Graphics.Color color)
        {
            drawer.DrawCircle(contactPos.x.floatVal, contactPos.y.floatVal, 1, true, color, zIndex: ZIndex.UIGlobal);
        }

        public List<InventoryItem?> GetDebugItems()
        {
            List<InventoryItem?> items = [null, null, null, null, null, null];
            if (debugItems == null) return items;

            int count = Math.Min(debugItems.Count, items.Count);
            for (int i = 0; i < count; i++)
            {
                ItemType? itemType = debugItems[i];
                if (itemType == null)
                {
                    continue;
                }

                items[i] = itemType == ItemType.heartPiece ? new InventoryItem(ItemType.heartPiece, 3) : TrainingMode.CreateFullInventoryItem(itemType.Value);
            }

            return items;
        }

        // Called once per update while spectating. The timer restarts whenever the spectated character changes, i.e. from Left/Right
        public bool ShouldAutoCycleSpectate(Character specCharacter)
        {
            if (autoCycleSpectateFrames <= 0) return false;
            if (specCharacter != autoCycleSpecCharacter)
            {
                autoCycleSpecCharacter = specCharacter;
                autoCycleFramesOnSpecCharacter = 0;
            }
            return ++autoCycleFramesOnSpecCharacter >= autoCycleSpectateFrames;
        }

        static void SpectateQuickStartReplayPlayer(World world, string name)
        {
            string cpuName = "CPU " + name;
            Character? character = world.characters.FirstOrDefault(chr =>
                chr.player.name.Equals(name, StringComparison.OrdinalIgnoreCase) || chr.player.name.Equals(cpuName, StringComparison.OrdinalIgnoreCase));
            if (character == null)
            {
                Console.WriteLine($"Replay quick start: no player named \"{name}\" or \"{cpuName}\" to spectate");
                return;
            }
            world.ChangeSpecChar(character);
        }

        // mapName, if set, wins over the csv's map
        public void SetQuickStartFromCsv(string csv, string mapName = "")
        {
            if (quickStartType == QuickStartType.None)
                quickStartType = QuickStartType.Offline;
            skipBattleBus = true;
            ParseDebugSpot(csv, out quickStartSection, out quickStartPos, out string csvMapName);

            if (mapName.IsSet()) quickStartMapName = mapName;
            else if (csvMapName.IsSet()) quickStartMapName = csvMapName;
        }

        public static void ParseDebugSpot(string csv, out string sectionName, out IntPoint pos)
        {
            ParseDebugSpot(csv, out sectionName, out pos, out _);
        }

        // csv is "i,j,sectionName" or "i,j,sectionName,mapName" in tiles, like the DebugSpot constants. pos is the center of that tile.
        // mapName is empty when the csv leaves it out
        public static void ParseDebugSpot(string csv, out string sectionName, out IntPoint pos, out string mapName)
        {
            string[] pieces = csv.Split(',', StringSplitOptions.TrimEntries);
            if (pieces.Length is not 3 and not 4)
            {
                throw new ArgumentException("Quick start CSV must be in the format i,j,sectionName or i,j,sectionName,mapName.", nameof(csv));
            }

            if (!int.TryParse(pieces[0], out int i))
            {
                throw new ArgumentException("Quick start CSV i value must be an integer.", nameof(csv));
            }

            if (!int.TryParse(pieces[1], out int j))
            {
                throw new ArgumentException("Quick start CSV j value must be an integer.", nameof(csv));
            }

            if (!pieces[2].IsSet())
            {
                throw new ArgumentException("Quick start CSV section name must be set.", nameof(csv));
            }

            pos = new IntPoint((j * 8) + 4, (i * 8) + 4);
            sectionName = pieces[2];
            mapName = pieces.Length == 4 ? pieces[3] : "";
        }

        void TryDebugDropAtHardcodedCoords(World world, Character chr, int dropI, int dropJ)
        {
            if (chr.battleBusData.dropped)
            {
                return;
            }

            WorldSection? section = world.sections.FirstOrDefault(s => s.name == "main");
            if (section == null)
            {
                return;
            }

            if (world.battleBusScreen == null || !world.battleBusScreen.TryGetRawMapCoords(section, dropI, dropJ, out int rawI, out int rawJ))
            {
                return;
            }

            chr.battleBusData.dropIFd = rawI;
            chr.battleBusData.dropJFd = rawJ;
            chr.battleBusData.droppingTime = 1;
        }

        void DebugKillCharacter(World world, Character character)
        {
            if (character.IsDying())
            {
                return;
            }

            character.health.value = 0;
            character.Die(DamagerType.debugKill);
        }

        bool DebugSaveReplay()
        {
            string errorMessage = ReplayFiles.SaveCurrentMatchReplay(Match.current, null, out string savedFilePath);
            if (errorMessage.IsSet())
            {
                Logger.Log("Failed to save replay: " + errorMessage);
                debugString2 = "Replay save failed";
                debugString3 = errorMessage;
                return false;
            }

            Logger.Log("Saved replay: " + savedFilePath);
            debugString2 = "Saved replay";
            debugString3 = Path.GetFileName(savedFilePath);
            return true;
        }

        void DebugLoadFirstReplay()
        {
            string errorMessage = ReplayFiles.LoadFirstReplay(out ReplayData? replay, out string loadedFilePath);
            if (errorMessage.IsSet() || replay == null)
            {
                Logger.Log("Failed to load replay: " + errorMessage);
                debugString2 = "Replay load failed";
                debugString3 = errorMessage;
                return;
            }

            int frameCount = 0;
            for (int i = 0; i < replay.players.Count; i++)
            {
                frameCount = Math.Max(frameCount, replay.players[i].frameInputBits.Count);
            }

            string summary = $"Loaded replay {Path.GetFileName(loadedFilePath)}: version={replay.replayVersion}, map={replay.mapName}, players={replay.players.Count}, frames={frameCount}, chat={replay.chatEntries.Count}";
            Logger.Log(summary);
            debugString2 = "Loaded replay";
            debugString3 = $"{replay.replayVersion} {replay.mapName} P{replay.players.Count} F{frameCount}";
        }

        public static string? GetClipboardText()
        {
#if WINDOWS
            try
            {
                return SFML.Window.Clipboard.Contents;
            }
            catch
            {
                return null;
            }
#else
            return null;
#endif
        }

        bool TryGetClipboardGridCoords(out GridCoords gridCoords)
        {
            gridCoords = default;

            string? text = GetClipboardText();
            if (text == null)
            {
                return false;
            }

            string[] pieces = text.Split(',', StringSplitOptions.TrimEntries);
            if (pieces.Length != 2)
            {
                return false;
            }

            int? i = TryParseGridCoordPiece(pieces[0], "i");
            int? j = TryParseGridCoordPiece(pieces[1], "j");
            if (i == null || j == null)
            {
                return false;
            }

            gridCoords = new GridCoords(i.Value, j.Value);
            return true;
        }

        int? TryParseGridCoordPiece(string piece, string expectedLabel)
        {
            string[] labelAndValue = piece.Split(':', StringSplitOptions.TrimEntries);
            if (labelAndValue.Length != 2 || !labelAndValue[0].Equals(expectedLabel, StringComparison.OrdinalIgnoreCase))
            {
                return null;
            }

            if (!int.TryParse(labelAndValue[1], out int value))
            {
                return null;
            }

            return value;
        }

        static void AddFixedSpawnItem(Shared.GameModeSettings settings, ItemType itemType)
        {
            if (settings.spawnItemMode != Shared.SpawnItemMode.Fixed)
            {
                throw new InvalidOperationException($"Can't add {itemType} to spawn items: the map's spawn item mode is {settings.spawnItemMode}, not Fixed");
            }

            for (int slot = 0; slot < Shared.GameModeSettings.MaxSpawnItems; slot++)
            {
                if (settings.spawnItems.Any(s => s.slot == slot)) continue;
                settings.spawnItems.Add(new Shared.SpawnItem { slot = slot, itemType = itemType });
                settings.spawnItems.Sort((a, b) => a.slot.CompareTo(b.slot));
                return;
            }
            throw new InvalidOperationException($"Can't add {itemType} to spawn items: every slot is taken");
        }

        void ApplyForcedViewSettings(Shared.GameModeSettings settings)
        {
            if (forceCameraZoom != null) settings.cameraZoom = Shared.GameModeSettings.SnapCameraZoom(forceCameraZoom.Value);
            if (forceWidescreen) settings.allowCustomAspect = true;
        }

        public void CreateAndStartOfflineMatch()
        {
            var settings = new MatchSettings(quickStartMapName, Assets.GetDefaultGameModeSettings(quickStartMapName, isOnline: false));
            if (quickStartRngSeed != null) settings.rngSeed = quickStartRngSeed.Value;
            if (forceMoonPearlMode != null) settings.gameModeSettings.moonPearlMode = forceMoonPearlMode.Value;
            if (forceStormStartCircle != null) settings.gameModeSettings.stormStartCircle = forceStormStartCircle.Value;
            if (startHearts != null) settings.gameModeSettings.startHearts = startHearts.Value;
            ApplyForcedViewSettings(settings.gameModeSettings);
            if (disableRoll) settings.gameModeSettings.disableRoll = true;
            if (noSwimming) settings.gameModeSettings.SetItemFrequencyOverride(ItemType.flippers, Shared.ItemFrequency.Off);
            if (spawnWithFlippers) AddFixedSpawnItem(settings.gameModeSettings, ItemType.flippers);
            if (spawnWithBoots) AddFixedSpawnItem(settings.gameModeSettings, ItemType.pegasusBoots);
            foreach (ItemType bannedItem in bannedItems) settings.gameModeSettings.SetItemFrequencyOverride(bannedItem, Shared.ItemFrequency.Off);
            // Training has at most one bot, like the create offline match menu's training, but cpuCount 0 leaves you alone
            if (quickStartTraining)
            {
                settings.isTraining = true;
                settings.cpuCount = Math.Clamp(cpuCount, 0, 1);
            }

            Match.current = isTeams
                ? OfflineMatch.Create(settings, GetOfflineTeamCount(), GetOfflineTeamSize(), GetOfflineTeamSize(), quickStartSpectator)
                : OfflineMatch.Create(settings, OfflineMatch.MinTeamCount, OfflineMatch.MinOpponentTeamSize, OfflineMatch.MinOpponentTeamSize, quickStartSpectator);
            ApplyOfflinePlayerAllianceOverrides(Match.current);
            Match.current.Start();
        }

        int GetOfflineTeamCount()
        {
            return Math.Max(teamCount, OfflineMatch.MinTeamCount);
        }

        int GetOfflineTeamSize()
        {
            return Math.Max(teamSize, OfflineMatch.MinOpponentTeamSize);
        }

        void ApplyOfflinePlayerAllianceOverrides(Match match)
        {
            foreach ((int playerId, int alliance) in offlinePlayerAllianceOverrides)
            {
                SyncedPlayerData? player = match.players.FirstOrDefault(p => p.id == playerId);
                if (player != null) player.alliance = alliance;
            }
        }

        // A debug hotkey falls back to its fallback key while a control is bound to its key, and does nothing if both are bound
        static Keyboard.Key? GetUnboundKey(Keyboard.Key key, Keyboard.Key fallback)
        {
            Dictionary<string, Keyboard.Key> binding = Bindings.main.keyboardBinding;
            if (!binding.ContainsValue(key)) return key;
            if (!binding.ContainsValue(fallback)) return fallback;
            return null;
        }

        // Fast forwards every match like holding Space, for unattended ad-hoc runs
        public bool fastForward;
        // Test scenario auto runs play at normal speed instead of fast forwarding, to watch them
        public bool testScenarioAutoRunRealTime;
        public bool fastForwardFpsUnlocked { get; private set; }
        // Game.StartGameLoop runs sim steps back to back while this is set. Only within a match, since UpdateFastForwardFpsLimit only runs in one
        public bool isFastForwarding => fastForwardFpsUnlocked && Match.current?.world != null;
        public void UpdateFastForwardFpsLimit(RenderWindow window)
        {
            if (unlimitedFPS == true)
            {
                return;
            }

            // Test scenario auto runs fast forward on their own. Their checks count world frames, so they're unaffected
            // Space is read raw from SFML, so it skips the input capture gate on its own
            Keyboard.Key? fastForwardKey = GetUnboundKey(Keyboard.Key.Space, Keyboard.Key.LAlt);
            bool shouldUnlockFps = fastForward
                || (debugWorldHotkeys && !Game.input.isCapturingText && fastForwardKey != null && Keyboard.IsKeyPressed(fastForwardKey.Value))
                || (testScenarioRunner?.isAutoRunning == true && !testScenarioAutoRunRealTime)
                || botStuckRunner?.wantsFastForward == true
                || botDeathRunner?.wantsFastForward == true;
            if (fastForwardFpsUnlocked == shouldUnlockFps)
            {
                return;
            }

            fastForwardFpsUnlocked = shouldUnlockFps;
            if (shouldUnlockFps)
            {
                window.SetVerticalSyncEnabled(false);
                window.SetFramerateLimit(0);
            }
            else
            {
                Game.ApplyFrameRateLimit(window);
            }
        }


        void ApplyEngineLaunchArgs()
        {
            if (engineLaunchArgs == null)
            {
                return;
            }

            quickStartType = engineLaunchArgs.QuickStartType;
            cpuCount = engineLaunchArgs.CpuCount;
            autoStartPlayerCount = engineLaunchArgs.AutoStartPlayerCount;
            if (engineLaunchArgs.WindowX != null) windowX = engineLaunchArgs.WindowX.Value;
            if (engineLaunchArgs.WindowY != null) windowY = engineLaunchArgs.WindowY.Value;
            windowWidth = engineLaunchArgs.WindowWidth;
            windowHeight = engineLaunchArgs.WindowHeight;
        }

        void LaunchOtherWindows()
        {
            if (engineLaunchArgs != null)
            {
                return;
            }

            if (otherWindowsToLaunch.Count == 0)
            {
                return;
            }

            string exePath = Environment.ProcessPath ?? Path.Combine(AppContext.BaseDirectory, Versions.ExeName + ".exe");
            string workingDirectory = Path.GetDirectoryName(exePath)!;

            for (int i = 0; i < otherWindowsToLaunch.Count; i++)
            {
                ProcessStartInfo startInfo = new ProcessStartInfo
                {
                    FileName = exePath,
                    WorkingDirectory = workingDirectory,
                    UseShellExecute = false
                };
                startInfo.ArgumentList.Add(JsonHelpers.SerializeToJson(otherWindowsToLaunch[i]));

                Process.Start(startInfo);
            }
        }
    }
}
