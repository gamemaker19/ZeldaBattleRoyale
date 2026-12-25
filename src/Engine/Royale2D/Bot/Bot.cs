using Pathfinding;
using Shared;
using System.Collections.Concurrent;
using System.Numerics;
using System.Runtime.CompilerServices;
using System.Runtime.ExceptionServices;

namespace Royale2D
{
    public class Bot
    {
        const double StormPathfindingCostMultiplier = 10;
        // Used instead while the bot is in the storm, see GetPathfindingCostToTile
        const double InStormPathfindingCostMultiplier = 2;
        const double DangerPathfindingCostMultiplier = 20;

        // Follow nav link tile paths pre-computed at export instead of A* between nodes. Toggleable for perf comparison.
        public static bool UseNavMeshTilePaths = true;

        // Consider reducing some of these for perf, but it means bots can get stuck if not enough nodes placed on map, putting burden on map maker
        public static int FindClosestNodeToCharacterMaxVisitedTiles = 2048;
        public static int TryCreateDirectMoveBNToNearestChestMaxVisitedTiles = 2048;
        // Candidates are pre-filtered to a Game.ClassicScreenW x Game.ScreenH scan rect (32x28 tiles = 896 cells)
        // around the bot before either of these searches runs, so 2048 was ~2.3x more budget than the
        // worst case (the whole scan box) could ever need. 1024 keeps headroom for minor detours outside
        // the box's edges while still being a real cut.
        public static int TryFindTilePathToPickupMaxVisitedTiles = 1024;
        public static int TryFindTilePathToTargetMaxVisitedTiles = 1024;
        public static int TryFindNodePathToTargetMaxVisitedTiles = 2048;
        public static int UpdatePathToNodeMaxVisitedTiles = 2048;
        public static int UpdatePathToGridCoordsMaxVisitedTiles = 2048;
        public static int TryFindNodePathToMasterSwordMaxVisitedTiles = 2048;
        public static int FindClosestNodeToSquadLeadMaxVisitedTiles = 2048;
        public static int FindClosestNodeToStormCenterMaxVisitedTiles = 2048;
        public static int FindNextSafeZoneTileMaxVisitedTiles = 2048;
        public static int MeasureNodeSkipPathLengthMaxVisitedTiles = 2048;
        public static int TryShortcutToDirectDestinationPathMaxVisitedTiles = 2048;

        public Character character;
        public World world => character.world;
        internal string sectionName => character.section.name;
        public TilePathfinder pathfinder;
        // Also weighs danger and walls off obstacles (see IsTileObstructed), for detours planned on the main thread
        public TilePathfinder dangerDetourPathfinder;
        // For walking nav links into or out of water, the only paths that start a swim. See IsTilePathableForPathfinding
        public TilePathfinder swimLinkPathfinder;
        public TilePathfinder swimLinkDangerDetourPathfinder;
        // Hazard costs can run live A* past its visited tile cap, so path updates fall back to these
        public TilePathfinder hazardIgnoringPathfinder;
        public TilePathfinder swimLinkHazardIgnoringPathfinder;
        // Spreads across water whether or not the bot can swim, to find the shore nearest a swimmer
        public TilePathfinder shoreSearchPathfinder;
        // A swimmer or sleeper combat couldn't get a shot at, ignored by combat until it leaves the water or bed
        public Character? givenUpUnwalkableTarget;
        // A combat target seen warping away with the magic mirror, whose portal UsePortalBN follows through
        public Character? mirrorChaseTarget;
        // Portals UsePortalBN already took, so it doesn't take them again. Destroyed ones are dropped as it checks
        public readonly List<MirrorPortal> usedMirrorPortals = new();
        public BotInputs botInputs = new BotInputs();
        public BotInventoryManager inventoryManager;
        public int priority = int.MaxValue;
        // Changes at any time with no reset. Never store it in anything that outlives a BN, see src/Engine/AGENTS.md
        public bool isSmart;
        public int? lastSmartTransitionFrame;
        // World frame this bot last chose to cling to safe ground with no survivable route to the next circle (StormClingSearch), for logging
        public int? lastClingWorldFrame;
        // Last frameNum this character was observed alive. Used by BotPrioritizer to keep a just-died human
        // player's last position counting as a bot-priority target through their death cam. Stays null for
        // characters never observed alive (e.g. pure spectators), so they're never mistaken for a "recently died"
        // human.
        public int? lastAliveFrame;
        // BotInventoryManager.GetInventoryScore, cached and periodically refreshed by BotPrioritizer. Null until first computed
        public int? cachedInventoryScore;
        // Bot time: only advances when the bot updates, so skipped updates pause its timers. See src/Engine/AGENTS.md
        public int updateFrame;
        // In updateFrame
        public int? lastAttackFrame;

        public BattleBusBNEligibility battleBusBNEligibility;
        public CombatBNEligibility combatBNEligibility;
        public DodgeBNEligibility dodgeBNEligibility;
        public UsePotionBNEligibility usePotionBNEligibility;
        public ReadBookBNEligibility readBookBNEligibility;
        public UsePortalBNEligibility usePortalBNEligibility;
        public CollectItemBNEligibility collectItemBNEligibility;
        public MoveToSquadLeadBNEligibility moveToSquadLeadBNEligibility;
        public ChestBNEligibility chestBNEligibility;
        public SeekFairyBNEligibility seekFairyBNEligibility;
        public SeekBedBNEligibility seekBedBNEligibility;
        public EvadeStormBNEligibility evadeStormBNEligibility;
        public HoldPositionBNEligibility holdPositionBNEligibility;
        public GetMasterSwordBNEligibility getMasterSwordBNEligibility;
        public FarmBNEligibility farmBNEligibility;
        public DigSpotBNEligibility digSpotBNEligibility;
        public ItemTreeBNEligibility itemTreeBNEligibility;
        public PlacedFieldItemBNEligibility placedFieldItemBNEligibility;
        public LegendaryItemBNEligibility legendaryItemBNEligibility;
        public RoamBNEligibility roamBNEligibility;
        public MoveToStormCenterBNEligibility moveToStormCenterBNEligibility;
        public MoveToMoonPearlBNEligibility moveToMoonPearlBNEligibility;
        public CrystalBNEligibility crystalBNEligibility;
        public BehaviorNode? behaviorNode;
        // When no node can be reached without crossing deep water, water opens up for a while, enough to start swimming out. From then
        // on the swimming exception keeps it open. In updateFrame, and only written on the main thread
        int cutOffByWaterUntilFrame;
        const int CutOffByWaterFrames = 300;
        bool isCutOffByWater => updateFrame < cutOffByWaterUntilFrame;
        // Nav links this bot couldn't build a tile path along (i.e. the editor's link goes through a cracked wall cell that stays solid once
        // opened), skipped for a while so behaviors don't pick the same dead route every few frames. Link key to updateFrame it's skipped
        // until. Written on the main thread, read by pathfinding threads
        readonly ConcurrentDictionary<int, int> failedNavLinkUntilFrame = new();
        const int FailedNavLinkSkipFrames = 20 * 60;
        public HashSet<FieldItem> unpickupableFieldItems = [];
        // On the requester's bot: the frame of its voice command a bot teammate already answered, so only one of them does
        public int? answeredVoiceCommandFrame;
        // What a dodge interrupted, picked back up as soon as the dodge ends instead of waiting on a fresh GetBehaviorNode pass
        public BehaviorNode? pausedBehaviorNode { get; private set; }
        int pausedFrame;
        // Past this, what was paused is likely stale, so a fresh pick is made instead
        const int MaxPauseFrames = 120;

        // The fight the bot is in, even while a dodge has it paused
        public CombatBN? GetCombatBN() => behaviorNode as CombatBN ?? pausedBehaviorNode as CombatBN;

        // While cornered in a melee threat box, or held at its edge with no way to attack from there, the bot stops keeping out and fights back
        // for a while, see BotDangerZones.IsMeleeThreatTo. In updateFrame, and only written on the main thread
        int meleeThreatsIgnoredUntilFrame = int.MinValue;
        const int MeleeThreatsIgnoredFrames = 5 * 60;
        // Dodging or held back by danger for this long gives up on keeping out of melee threats
        public const int MeleeThreatStandGroundFrames = 150;
        int dangerHoldStartFrame;
        int lastDangerHoldFrame = int.MinValue;
        public bool AreMeleeThreatsIgnored() => updateFrame < meleeThreatsIgnoredUntilFrame;

        public void OnHeldForDanger()
        {
            if (lastDangerHoldFrame < updateFrame - 1) dangerHoldStartFrame = updateFrame;
            lastDangerHoldFrame = updateFrame;
            if (updateFrame - dangerHoldStartFrame >= MeleeThreatStandGroundFrames) IgnoreMeleeThreats("held back by danger a while");
        }

        public void IgnoreMeleeThreats(string reason)
        {
            if (AreMeleeThreatsIgnored()) return;
            meleeThreatsIgnoredUntilFrame = updateFrame + MeleeThreatsIgnoredFrames;
            BotLog($"Ignoring melee threats for a while: {reason}");
        }

        // In priority order, see BotReflex
        readonly List<BotReflex> reflexes;
        public readonly ClearBlockingStateReflex clearBlockingStateReflex;
        readonly HashSet<string> lastFramePresses = [];
        bool wasBunny;
        DebugRandomInputBN debugRandomInputChangeBN;
        DebugRandomInputBN debugRandomInputHoldBN;
        ForceMoveToTarget? forcedMoveToTarget;
        MoveBN? forcedMoveToBN;
        BehaviorInputs nacInputs = new();

        public readonly BotStory story;

        public Bot(Character character, bool isSmart)
        {
            this.character = character;
            this.isSmart = isSmart;
            story = new BotStory(character);
            // These 3 callbacks (and IsNavMeshLinkWalkable below, passed per-call as isLinkPathable) run inside
            // TilePathfinder/NodePathfinder's search loop, which BotPathfindingQueries dispatches to
            // ThreadedBotWorkScheduler's worker thread when it's the active scheduler. That means everything they
            // read here - and transitively, anything a future callback added here reads - executes concurrently
            // with the main thread and must be thread-safe. This is NOT covered by MainThreadDispatcher, which only
            // protects `await` continuations, not the body of the operation being awaited. See Inventory.items and
            // Storm.currentStormCircle/nextStormCircle for two real examples of what this bit already, and why.
            // If this keeps needing one-off fixes (a snapshot type here, a comment/audit there) as more state gets
            // read from these callbacks, that's a sign to stop patching case-by-case and instead have callers pass
            // the pathfinder pre-snapshotted, immutable state up front (inventory flags, storm circle, etc.) rather
            // than arbitrary callbacks closing over live, mutable Bot/World/Character state.
            pathfinder = new(IsTilePathableForPathfinding, GetPathfindingCostToTile, null, CanUseLedgeTileForPathfinding);
            dangerDetourPathfinder = new((tile, coords) => IsTilePathableForPathfinding(tile, coords) && !IsTileObstructed(tile, coords), GetDangerDetourCostToTile, null, CanUseLedgeTileForPathfinding);
            swimLinkPathfinder = new(IsTilePathableForSwimLink, GetPathfindingCostToTile, null, CanUseLedgeTileForPathfinding);
            swimLinkDangerDetourPathfinder = new((tile, coords) => IsTilePathableForSwimLink(tile, coords) && !IsTileObstructed(tile, coords), GetDangerDetourCostToTile, null, CanUseLedgeTileForPathfinding);
            hazardIgnoringPathfinder = new(IsTilePathableForPathfinding, GetStormPathfindingCostToTile, null, CanUseLedgeTileForPathfinding);
            swimLinkHazardIgnoringPathfinder = new(IsTilePathableForSwimLink, GetStormPathfindingCostToTile, null, CanUseLedgeTileForPathfinding);
            shoreSearchPathfinder = new((tile, coords) => tile.hasWaterTag || IsTilePathableForPathfinding(tile, coords), null, null);
            inventoryManager = new(this);

            battleBusBNEligibility = new(this);
            combatBNEligibility = new(this);
            dodgeBNEligibility = new(this);
            usePotionBNEligibility = new(this);
            readBookBNEligibility = new(this);
            usePortalBNEligibility = new(this);
            collectItemBNEligibility = new(this);
            moveToSquadLeadBNEligibility = new(this);
            chestBNEligibility = new(this);
            seekFairyBNEligibility = new(this);
            seekBedBNEligibility = new(this);
            evadeStormBNEligibility = new(this);
            holdPositionBNEligibility = new(this);
            getMasterSwordBNEligibility = new(this);
            farmBNEligibility = new(this);
            digSpotBNEligibility = new(this);
            itemTreeBNEligibility = new(this);
            placedFieldItemBNEligibility = new(this);
            legendaryItemBNEligibility = new(this);
            roamBNEligibility = new(this);
            moveToStormCenterBNEligibility = new(this);
            moveToMoonPearlBNEligibility = new(this);
            crystalBNEligibility = new(this);
            clearBlockingStateReflex = new ClearBlockingStateReflex(this);
            reflexes = [clearBlockingStateReflex, new CancelCrystalBreakReflex(this), new DefensiveReflex(this), new SwatBeeReflex(this), new EatHealItemReflex(this), new EatMushroomReflex(this), new TakeOffProtectionReflex(this), new BombWallReflex(this), new BombHarassReflex(this), new PotshotReflex(this), new PegasusBootsReflex(this), new RollReflex(this), new AnswerVoiceCommandReflex(this), new PickUpPassedFieldItemReflex(this)];
            debugRandomInputChangeBN = new(this, changeInputs: true);
            debugRandomInputHoldBN = new(this, changeInputs: false);
        }

        // Turns the bot off to save CPU, i.e. when bot updates run over budget. A suspended bot stands still with no inputs and costs
        // nothing per frame. Its timers are in bot time, so they pick up where they left off on resume. Safe to call every frame
        public bool isSuspended { get; private set; }

        public void SetSuspended(bool suspended)
        {
            if (suspended == isSuspended) return;
            isSuspended = suspended;
            // The BN is kept, since it checks the world as it runs and its timers paused too. It pressed nothing while suspended, so
            // nothing from before should count as last frame's press
            lastFramePresses.Clear();
        }

        // Steps in a row this bot was skipped to stay in the frame budget, see BotUpdater
        public int consecutiveSkips { get; private set; }

        // For the debug throttled icon. A skipped bot usually updates the very next step, so a skip alone would only show for a frame
        const int ShowSkippedFrames = 30;
        int? lastSkipWorldFrame;
        public bool skippedRecently => lastSkipWorldFrame is int frame && world.frameNum - frame < ShowSkippedFrames;
        // Without Bot Info on, the icon only shows for a bot skipped at least this many of the last ThrottledWindowFrames frames
        const int ThrottledWindowFrames = 60;
        const int ThrottledMinSkips = 30;
        // Bit n set = skipped n world frames before skipHistoryFrame
        ulong skipHistory;
        int skipHistoryFrame;
        public bool throttledLong
        {
            get
            {
                int elapsed = world.frameNum - skipHistoryFrame;
                if (elapsed >= ThrottledWindowFrames) return false;
                ulong window = (skipHistory << elapsed) & ((1UL << ThrottledWindowFrames) - 1);
                return BitOperations.PopCount(window) >= ThrottledMinSkips;
            }
        }

        // Instead of Update, when the frame has no time left. Keeps walking where it was headed, but makes no new presses
        public void Skip()
        {
            consecutiveSkips++;
            int elapsed = world.frameNum - skipHistoryFrame;
            skipHistory = (elapsed >= 64 ? 0 : skipHistory << elapsed) | 1;
            skipHistoryFrame = world.frameNum;
            lastSkipWorldFrame = world.frameNum;
            botInputs.ClearPressed();
            lastFramePresses.Clear();
            RecordReplayDebugData();
        }

        // Only for when the current BN can no longer be carried out. Ends it (releasing anything it reserved) and discards any pick underway
        public void DropBehaviorNode()
        {
            DiscardPausedBehaviorNode();
            behaviorNode?.OnExit();
            behaviorNode = null;
            isGetBehaviorNodeTaskStale = getBehaviorNodeTask != null;
        }

        public void Update()
        {
            consecutiveSkips = 0;
            if (isSuspended)
            {
                botInputs.Clear();
                RecordReplayDebugData();
                return;
            }

            // Entered here rather than where the fault was caught, which can be in the middle of the current BN's update
            if (faultCount >= MaxFaults)
            {
                if (behaviorNode is not ExceptionBN)
                {
                    DropBehaviorNode();
                    behaviorNode = new ExceptionBN(this);
                }
                botInputs.Clear();
                RecordReplayDebugData();
                return;
            }

            Debug? perfDebug = Debug.main;
            if (perfDebug != null && !perfDebug.showPerfMetrics)
            {
                perfDebug = null;
            }

            long updateStartTicks = perfDebug?.StartBotUpdateMeasure() ?? 0;

            updateFrame++;
            isInStormForPathfinding = world.storm.IsPosInStorm(character.pos, character.section);
            story.DrainPendingPathfinderLogs();
            UpdateCore();
            RecordReplayDebugData();

            if (perfDebug != null)
            {
                perfDebug.EndBotUpdateMeasure(updateStartTicks);
            }
        }

        void RecordReplayDebugData()
        {
            ReplayDebugRecorder? recorder = world.match.replayDebugRecorder;
            if (recorder == null) return;

            recorder.Record(character.playerId, ReplayDebugTrackNames.BehaviorNode, world.frameNum, behaviorNode?.GetType().Name ?? "");
            recorder.Record(character.playerId, ReplayDebugTrackNames.BotSmart, world.frameNum, isSmart ? 1 : 0);
            recorder.Record(character.playerId, ReplayDebugTrackNames.BotDifficulty, world.frameNum, (int)character.botDifficulty);
            recorder.Record(character.playerId, ReplayDebugTrackNames.BotSuspended, world.frameNum, isSuspended ? 1 : 0);
            recorder.Record(character.playerId, ReplayDebugTrackNames.BotSkipped, world.frameNum, throttledLong ? 2 : skippedRecently ? 1 : 0);
        }

        const int MaxFaults = 3;
        const int FaultThrottleFrames = 60;
        int faultCount;
        // In updateFrame
        int? lastFaultFrame;

        // A bot task that threw. Fatal in debug builds. In release the poll site treats it as no result, counting and logging at most one
        // fault a second, and the bot gives up for good with an ExceptionBN at MaxFaults
        public void OnTaskFaulted(Exception fault)
        {
#if DEBUG
            ExceptionDispatchInfo.Capture(fault).Throw();
#endif
            if (faultCount >= MaxFaults || (lastFaultFrame is int frame && updateFrame - frame < FaultThrottleFrames)) return;
            faultCount++;
            lastFaultFrame = updateFrame;
            Logger.LogRelease($"Bot {character.playerId} task faulted ({faultCount}/{MaxFaults}){(faultCount >= MaxFaults ? ", giving up with ExceptionBN" : "")}: {fault}");
            if (faultCount >= MaxFaults)
            {
                // HUD only, so it's fine from bot code. Only shows where the bot runs, i.e. not for online clients or in replays
                world.hud.AddKillFeedEntry(new KillFeedEntry($"{character.player.displayName} was disabled due to an error.", character));
            }
        }

        // Shared by every attack, CombatBN's and the offensive reflexes', and read with the current difficulty since it can go up mid-match
        public bool IsAttackReady()
        {
            return lastAttackFrame is not int frame || updateFrame - frame >= BotDifficulties.GetAttackCooldownFrames(character.botDifficulty);
        }

        public void MarkAttacked()
        {
            lastAttackFrame = updateFrame;
        }

        Task<BehaviorNode?>? getBehaviorNodeTask;
        bool isGetBehaviorNodeTaskStale;

        // Stands still unless driven by the numpad. CPUs only, so a takeover bot still plays while they stand still
        public bool isIdle => character.player.isBot && (Debug.main?.botUpdatesDisabled == true || world.training?.botBehavior == TrainingBotBehavior.Idle);

        void UpdateCore()
        {
            botInputs.Clear();

            if (isIdle)
            {
                nacInputs.Clear();
                world.trainingHotkeys.AddNumpadBotInputs(character, nacInputs.held, nacInputs.pressed);
                botInputs.Update(nacInputs.held, nacInputs.pressed);
                return;
            }

            if (Debug.main != null && Debug.main.forcedBotHeldInputs.Count > 0 && Debug.main.forcedBotHeldInputs.TryGetValue(character, out List<string>? forcedHeldInputs))
            {
                nacInputs.Clear();
                botInputs.Update(forcedHeldInputs, nacInputs.pressed);
                return;
            }

            // Paths planned before a bunnify can go through bushes and rocks a bunny can't lift, so the BN is dropped to replan. Ones
            // planned as a bunny are still walkable after, just maybe longer, so turning back keeps the BN
            bool isBunny = character.bunnyComponent.isBunny;
            if (isBunny && !wasBunny) DropBehaviorNode();
            wasBunny = isBunny;

            if (GetUrgentBehaviorNode() is BehaviorNode urgentBehaviorNode && urgentBehaviorNode != behaviorNode)
            {
                if (urgentBehaviorNode is DodgeBN && behaviorNode != null && behaviorNode is not DodgeBN && !behaviorNode.IsDoneOrAborted())
                {
                    PauseForDodge(urgentBehaviorNode);
                }
                else
                {
                    ChangeBehaviorNode(urgentBehaviorNode);
                }
                // A pass already underway picked from before this, so its result is dropped
                isGetBehaviorNodeTaskStale = getBehaviorNodeTask != null;
            }

            if (getBehaviorNodeTask == null)
            {
                getBehaviorNodeTask = GetBehaviorNode();
            }
            else if (getBehaviorNodeTask.IsCompleted)
            {
                // A pass from before a dodge started can't replace the dodge, and one that picked a dodge can finish after it already ended, and would
                // otherwise replace what it resumed with it. Other stale picks still count once the dodge is over, since smart passes can take long
                // enough that frequent dodges would discard every one, leaving the bot with no BN. A stale forced move can be to an old target
                if (getBehaviorNodeTask.TryGetResult(this, out BehaviorNode? newBehaviorNode) && newBehaviorNode != null && !newBehaviorNode.IsDoneOrAborted()
                    && !(isGetBehaviorNodeTaskStale && (behaviorNode is DodgeBN || newBehaviorNode is DodgeBN || Debug.main?.forceBehaviorNode == ForceBehaviorNode.MoveTo)))
                {
                    ChangeBehaviorNode(newBehaviorNode);
                }
                getBehaviorNodeTask = null;
                isGetBehaviorNodeTaskStale = false;
            }

            nacInputs.Clear();
            BehaviorInputs inputs = nacInputs;
            if (behaviorNode != null)
            {
                inputs = behaviorNode.Update();
                // Dodging while charging a spin keeps the charge, so the fight can still spin once it resumes
                if (behaviorNode is DodgeBN && pausedBehaviorNode is CombatBN pausedCombatBN && pausedCombatBN.IsChargingSpin())
                {
                    inputs.held.Add(Control.Attack);
                }
                if (behaviorNode.IsDoneOrAborted())
                {
                    BotLog($"{behaviorNode.GetType().Name} {(behaviorNode.status == BehaviorStatus.Done ? "finished" : "aborted")} after {updateFrame - behaviorNode.createdFrame} frames");
                    behaviorNode.OnExit();
                    if (!TryResumePausedBehaviorNode())
                    {
                        behaviorNode = null;
                    }
                }
            }

            // Only a fight steers a hurricane spin, so without one it's stopped rather than left draining magic
            if (character.charState is HurricaneSpinState && GetCombatBN() == null)
            {
                inputs.pressed.Add(Control.Attack);
            }

            BotReflex? firedReflex = null;
            foreach (BotReflex reflex in reflexes)
            {
                if (reflex.TryAddInputs(inputs))
                {
                    firedReflex = reflex;
                    break;
                }
            }

            DropAccidentalDashes(inputs, firedReflex);
            WakeIfNoLongerResting(inputs);
            DropRepeatedPresses(inputs.pressed);
            botInputs.Update(inputs.held, inputs.pressed);
        }

        // With nothing to do in reach, an idle Action press can only start a boots dash, which only its reflex does on purpose.
        // Others press while walking at something not yet in reach (i.e. a chest or item), so theirs is dropped, keeping the walk
        void DropAccidentalDashes(BehaviorInputs inputs, BotReflex? firedReflex)
        {
            if (firedReflex is PegasusBootsReflex || behaviorNode is BattleBusBN || character.charState is not IdleState idleState
                || !inputs.pressed.Contains(Control.Action))
            {
                return;
            }
            if (idleState.GetPotentialAction() is PotentialAction action && !action.HasError()) return;
            inputs.pressed.Remove(Control.Action);
        }

        // Sleeping bots stay in bed until healed (see BedExit), so once something more pressing replaces SeekBedBN, i.e. a fight, they hop out
        void WakeIfNoLongerResting(BehaviorInputs inputs)
        {
            if (character.charState is not SleepState || (behaviorNode is SeekBedBN seekBedBN && seekBedBN.IsInThisBed())) return;
            inputs.pressed.Add(Control.Left);
            inputs.pressed.Add(Control.Right);
        }

        // Inputs are read at the start of the next world frame, after this update, so the bot decides each frame before its last
        // frame's presses have taken effect. It still sees itself idle and would press the same thing again, which lands on what the
        // first press started: reversing a hookshot just fired, or toggling the cape or Byrna ring straight back. Nothing needs the
        // same control pressed two frames in a row, so the repeat is dropped
        void DropRepeatedPresses(List<string> pressed)
        {
            for (int i = pressed.Count - 1; i >= 0; i--)
            {
                if (lastFramePresses.Contains(pressed[i])) pressed.RemoveAt(i);
            }
            lastFramePresses.Clear();
            lastFramePresses.UnionWith(pressed);
        }

        async Task<BehaviorNode?> GetBehaviorNode()
        {
            ExpensiveEligibilityTier currentExpensiveEligibilityTier = GetCurrentExpensiveEligibilityTier();

            if (GetUrgentBehaviorNode() is BehaviorNode urgentBehaviorNode) return urgentBehaviorNode;
            else if ((world.training?.forcedBehaviorNode ?? Debug.main?.forceBehaviorNode) is ForceBehaviorNode forceBehaviorNode && forceBehaviorNode != ForceBehaviorNode.None) return await GetForcedBehaviorNodeAsync(forceBehaviorNode, currentExpensiveEligibilityTier);
            // Ahead of combat, since following a fleeing target through their portal is part of the fight
            else if (usePortalBNEligibility.IsEligible(includeAllyPortals: false, out UsePortalBN? chasePortalBN)) return chasePortalBN;
            else if (isSmart && world.IsMoonPearlMode() && BotItemInfos.IsCriticallyLowOnMoonPearl(character) && await moveToMoonPearlBNEligibility.GetEligibleBehaviorAsync() is MoveToMoonPearlBN criticalMoonPearlBN) return criticalMoonPearlBN;
            else if (isSmart && await collectItemBNEligibility.GetCombatInterruptBehaviorAsync() is BehaviorNode combatInterruptBN) return combatInterruptBN;
            else if (isSmart && await combatBNEligibility.GetEligibleBehaviorAsync() is CombatBN combatBN) return combatBN;
            // Right after combat, since an ally's portal is only open for a few seconds
            else if (usePortalBNEligibility.IsEligible(includeAllyPortals: true, out UsePortalBN? allyPortalBN)) return allyPortalBN;
            else if (PrioritizesMoonPearl() && await moveToMoonPearlBNEligibility.GetEligibleBehaviorAsync() is MoveToMoonPearlBN prioritizedMoonPearlBN) return prioritizedMoonPearlBN;
            else if (usePotionBNEligibility.IsEligible(out UsePotionBN? usePotionBN)) return usePotionBN;
            else if (readBookBNEligibility.IsEligible(out ReadBookBN? readBookBN)) return readBookBN;
            else if (isSmart && await collectItemBNEligibility.GetEligibleBehaviorAsync() is CollectItemBN collectItemBN) return collectItemBN;
            else if (currentExpensiveEligibilityTier < ExpensiveEligibilityTier.SeekFairy && await seekFairyBNEligibility.GetEligibleBehaviorAsync() is SeekFairyBN seekFairyBN) return seekFairyBN;
            else if (currentExpensiveEligibilityTier < ExpensiveEligibilityTier.SeekBed && await seekBedBNEligibility.GetEligibleBehaviorAsync() is SeekBedBN seekBedBN) return seekBedBN;
            else if (currentExpensiveEligibilityTier < ExpensiveEligibilityTier.MoveToSquadLead && await moveToSquadLeadBNEligibility.GetEligibleBehaviorAsync() is MoveToSquadLeadBN moveToSquadLeadBN) return moveToSquadLeadBN;
            else if (currentExpensiveEligibilityTier < ExpensiveEligibilityTier.GetMasterSword && await getMasterSwordBNEligibility.GetEligibleBehaviorAsync() is BehaviorNode masterSwordRushBN) return masterSwordRushBN;
            else if (currentExpensiveEligibilityTier < ExpensiveEligibilityTier.LegendaryItem && await legendaryItemBNEligibility.GetEligibleBehaviorAsync() is LegendaryItemBN legendaryItemBN) return legendaryItemBN;
            else if (currentExpensiveEligibilityTier < ExpensiveEligibilityTier.CrystalRush && await crystalBNEligibility.GetRushBehaviorAsync() is CrystalBN crystalRushBN) return crystalRushBN;
            else if (currentExpensiveEligibilityTier < ExpensiveEligibilityTier.EvadeStorm && await evadeStormBNEligibility.GetEligibleBehaviorAsync() is EvadeStormBN evadeStormBN) return evadeStormBN;
            else if (currentExpensiveEligibilityTier < ExpensiveEligibilityTier.CrystalGrab && await crystalBNEligibility.GetGrabBehaviorAsync() is CrystalBN crystalGrabBN) return crystalGrabBN;
            else if (currentExpensiveEligibilityTier < ExpensiveEligibilityTier.DigSpot && digSpotBNEligibility.GetEligibleBehavior() is DigSpotBN digSpotBN) return digSpotBN;
            else if (currentExpensiveEligibilityTier < ExpensiveEligibilityTier.ItemTree && itemTreeBNEligibility.GetEligibleBehavior() is ItemTreeBN itemTreeBN) return itemTreeBN;
            else if (currentExpensiveEligibilityTier < ExpensiveEligibilityTier.Farm && await farmBNEligibility.GetEligibleBehaviorAsync() is FarmBN farmBN) return farmBN;
            // Above roaming, which loot roams once chests run out and so would always win
            else if (currentExpensiveEligibilityTier < ExpensiveEligibilityTier.PlacedFieldItem && await placedFieldItemBNEligibility.GetEligibleBehaviorAsync() is PlacedFieldItemBN placedFieldItemBN) return placedFieldItemBN;
            else if (currentExpensiveEligibilityTier < ExpensiveEligibilityTier.Roam && await roamBNEligibility.GetEligibleBehaviorAsync() is RoamBN roamBN) return roamBN;
            else if (currentExpensiveEligibilityTier < ExpensiveEligibilityTier.Chest && await chestBNEligibility.GetEligibleBehaviorAsync() is ChestBN chestBN) return chestBN;
            // Tier gated too, otherwise it would preempt a higher priority BN whose re-check got skipped above
            else if (currentExpensiveEligibilityTier < ExpensiveEligibilityTier.Chest && holdPositionBNEligibility.IsEligible(out HoldPositionBN? holdPositionBN)) return holdPositionBN;
            else if (currentExpensiveEligibilityTier < ExpensiveEligibilityTier.MoveToStormCenter && await moveToStormCenterBNEligibility.GetEligibleBehaviorAsync() is MoveToStormCenterBN moveToStormCenterBN) return moveToStormCenterBN;
            // Its own tier too, so a smart bot can switch to a better pearl
            else if (currentExpensiveEligibilityTier <= ExpensiveEligibilityTier.MoveToMoonPearl && await moveToMoonPearlBNEligibility.GetEligibleBehaviorAsync() is MoveToMoonPearlBN moveToMoonPearlBN) return moveToMoonPearlBN;
            return null;
        }

        // Synchronous and cheap, so it also runs every frame to switch right away instead of waiting on a GetBehaviorNode pass
        BehaviorNode? GetUrgentBehaviorNode()
        {
            if (battleBusBNEligibility.IsEligible(out BattleBusBN? battleBusBN)) return battleBusBN;
            else if (dodgeBNEligibility.IsEligible(out DodgeBN? dodgeBN)) return dodgeBN;
            return null;
        }

        // Smart bots that can fight, and any bot running low, go for moon pearls right after combat. Everyone else only gets to them once
        // there's nothing else to do
        bool PrioritizesMoonPearl()
        {
            if (!world.IsMoonPearlMode()) return false;
            if (isSmart && inventoryManager.HasAttackingWeapon()) return true;
            return BotItemInfos.IsLowOnMoonPearl(character);
        }

        async ValueTask<BehaviorNode?> GetForcedBehaviorNodeAsync(ForceBehaviorNode forceBehaviorNode, ExpensiveEligibilityTier currentExpensiveEligibilityTier)
        {
            switch (forceBehaviorNode)
            {
                case ForceBehaviorNode.RandomInput:
                    return debugRandomInputChangeBN;
                case ForceBehaviorNode.RandomInputHold:
                    return debugRandomInputHoldBN;
                case ForceBehaviorNode.BattleBus:
                    if (battleBusBNEligibility.IsEligible(out BattleBusBN? battleBusBN)) return battleBusBN;
                    break;
                case ForceBehaviorNode.Combat:
                    if (isSmart && await combatBNEligibility.GetEligibleBehaviorAsync() is CombatBN combatBN) return combatBN;
                    break;
                case ForceBehaviorNode.CollectItem:
                    if (isSmart && await collectItemBNEligibility.GetEligibleBehaviorAsync() is CollectItemBN collectItemBN) return collectItemBN;
                    break;
                case ForceBehaviorNode.MoveToSquadLead:
                    if (currentExpensiveEligibilityTier < ExpensiveEligibilityTier.MoveToSquadLead && await moveToSquadLeadBNEligibility.GetEligibleBehaviorAsync() is MoveToSquadLeadBN moveToSquadLeadBN) return moveToSquadLeadBN;
                    break;
                case ForceBehaviorNode.GetMasterSword:
                    if (currentExpensiveEligibilityTier < ExpensiveEligibilityTier.GetMasterSword && await getMasterSwordBNEligibility.GetEligibleBehaviorAsync() is BehaviorNode masterSwordRushBN) return masterSwordRushBN;
                    break;
                case ForceBehaviorNode.Chest:
                    if (currentExpensiveEligibilityTier < ExpensiveEligibilityTier.Chest && await chestBNEligibility.GetEligibleBehaviorAsync() is ChestBN chestBN) return chestBN;
                    break;
                case ForceBehaviorNode.Roam:
                    if (currentExpensiveEligibilityTier < ExpensiveEligibilityTier.Roam && await roamBNEligibility.GetEligibleBehaviorAsync() is RoamBN roamBN) return roamBN;
                    break;
                case ForceBehaviorNode.EvadeStorm:
                    if (currentExpensiveEligibilityTier < ExpensiveEligibilityTier.EvadeStorm && await evadeStormBNEligibility.GetEligibleBehaviorAsync() is EvadeStormBN evadeStormBN) return evadeStormBN;
                    break;
                case ForceBehaviorNode.HoldPosition:
                    if (holdPositionBNEligibility.IsEligible(out HoldPositionBN? holdPositionBN)) return holdPositionBN;
                    break;
                case ForceBehaviorNode.MoveToStormCenter:
                    if (currentExpensiveEligibilityTier < ExpensiveEligibilityTier.MoveToStormCenter && await moveToStormCenterBNEligibility.GetEligibleBehaviorAsync() is MoveToStormCenterBN moveToStormCenterBN) return moveToStormCenterBN;
                    break;
                case ForceBehaviorNode.MoveTo:
                    return await GetForcedMoveToBNAsync();
                case ForceBehaviorNode.CrystalRush:
                    if (currentExpensiveEligibilityTier < ExpensiveEligibilityTier.CrystalRush && await crystalBNEligibility.GetRushBehaviorAsync() is CrystalBN forcedCrystalRushBN) return forcedCrystalRushBN;
                    break;
                case ForceBehaviorNode.MoveToMoonPearl:
                    if (currentExpensiveEligibilityTier < ExpensiveEligibilityTier.MoveToMoonPearl && await moveToMoonPearlBNEligibility.GetEligibleBehaviorAsync() is MoveToMoonPearlBN moveToMoonPearlBN) return moveToMoonPearlBN;
                    break;
            }
            return null;
        }

        // Keeps the running move rather than replanning it on every pick. Once it arrives it's done for that target, while an aborted
        // or interrupted one (i.e. by a dodge) starts over. Goes by the nav mesh like real moves, since only nav links to water nodes can swim
        async ValueTask<BehaviorNode?> GetForcedMoveToBNAsync()
        {
            if (Debug.main?.forceMoveToTarget is not ForceMoveToTarget target) return null;
            if (forcedMoveToBN != null && ReferenceEquals(forcedMoveToTarget, target))
            {
                if (behaviorNode == forcedMoveToBN) return forcedMoveToBN;
                if (forcedMoveToBN.status == BehaviorStatus.Done) return null;
            }

            Debug.ParseDebugSpot(target.debugSpot, out string sectionName, out IntPoint pos);
            WorldSection? section = world.sections.FirstOrDefault(s => s.name == sectionName);
            if (section == null) return null;
            GridCoords coords = new(pos.y / 8, pos.x / 8);

            List<NavMeshNode> nodePath = [];
            NavMeshNode? startNode = await FindClosestNodeToCharacterAsync();
            NavMeshNode? endNode = await section.baseLayer.FindClosestNodeAsync(this, pathfinder, "ForcedMoveTo", coords, FindClosestNodeToCharacterMaxVisitedTiles);
            if (startNode != null && endNode != null)
            {
                await new NodePathfinder(world.pathfinderNoAllocObjectPool.BorrowNodePathfinderNoAllocCache()).FindBestPathAsync(this, "ForcedMoveTo", nodePath, startNode, endNode, GetPathfindingCostToNode, isLinkPathable: IsNavMeshLinkWalkable);
            }

            forcedMoveToTarget = target;
            forcedMoveToBN = nodePath.Count > 0
                ? new MoveBN(this, nodePath, coords, section, debugReason: "forced move to")
                : new MoveBN(this, coords, section, debugReason: "forced move to");
            return forcedMoveToBN;
        }

        enum ExpensiveEligibilityTier
        {
            None,
            MoveToMoonPearl,
            MoveToStormCenter,
            Chest,
            Roam,
            PlacedFieldItem,
            Farm,
            ItemTree,
            DigSpot,
            CrystalGrab,
            EvadeStorm,
            CrystalRush,
            LegendaryItem,
            GetMasterSword,
            MoveToSquadLead,
            SeekBed,
            SeekFairy
        }

        ExpensiveEligibilityTier GetCurrentExpensiveEligibilityTier()
        {
            if (behaviorNode is SeekFairyBN) return ExpensiveEligibilityTier.SeekFairy;
            if (behaviorNode is SeekBedBN) return ExpensiveEligibilityTier.SeekBed;
            if (behaviorNode is MoveToSquadLeadBN) return ExpensiveEligibilityTier.MoveToSquadLead;
            if (behaviorNode is GetMasterSwordBN) return ExpensiveEligibilityTier.GetMasterSword;
            if (behaviorNode is LegendaryItemBN) return ExpensiveEligibilityTier.LegendaryItem;
            if (behaviorNode is CrystalBN crystalBN) return crystalBN.isRush ? ExpensiveEligibilityTier.CrystalRush : ExpensiveEligibilityTier.CrystalGrab;
            if (behaviorNode is EvadeStormBN) return ExpensiveEligibilityTier.EvadeStorm;
            if (behaviorNode is DigSpotBN) return ExpensiveEligibilityTier.DigSpot;
            if (behaviorNode is ItemTreeBN) return ExpensiveEligibilityTier.ItemTree;
            if (behaviorNode is FarmBN) return ExpensiveEligibilityTier.Farm;
            if (behaviorNode is RoamBN) return ExpensiveEligibilityTier.Roam;
            if (behaviorNode is PlacedFieldItemBN) return ExpensiveEligibilityTier.PlacedFieldItem;
            if (behaviorNode is ChestBN) return ExpensiveEligibilityTier.Chest;
            if (behaviorNode is MoveToStormCenterBN) return ExpensiveEligibilityTier.MoveToStormCenter;
            if (behaviorNode is MoveToMoonPearlBN) return ExpensiveEligibilityTier.MoveToMoonPearl;
            return ExpensiveEligibilityTier.None;
        }

        void ChangeBehaviorNode(BehaviorNode newBehaviorNode)
        {
            if (newBehaviorNode == behaviorNode)
            {
                return;
            }

            if (behaviorNode != null && IsSameBehaviorNode(behaviorNode, newBehaviorNode))
            {
                if (newBehaviorNode.TiebreakPriorityNew() < behaviorNode.TiebreakPriorityOld())
                {
                    BotLog($"Found a better BN");
                }
                else
                {
                    return;
                }
            }

            BotLog($"Changed from {behaviorNode?.GetType()} to {newBehaviorNode.GetType()}");

            DiscardPausedBehaviorNode();
            behaviorNode?.OnExit();
            behaviorNode = newBehaviorNode;
            behaviorNode.OnEnter();

            if (newBehaviorNode is MoveBN moveBN)
            {
                BotLog($"MoveBN entered: {moveBN.GetDebugDescription()}.");
            }
        }

        // Keeps the current BN as is, without OnExit, so i.e. a chest stays reserved through the dodge
        void PauseForDodge(BehaviorNode dodgeBN)
        {
            BotLog($"Paused {behaviorNode?.GetType()} to dodge");
            pausedBehaviorNode = behaviorNode;
            pausedFrame = updateFrame;
            behaviorNode = dodgeBN;
            behaviorNode.OnEnter();
        }

        // Only right after a dodge ends, since that's the only thing that pauses
        bool TryResumePausedBehaviorNode()
        {
            BehaviorNode? paused = pausedBehaviorNode;
            if (paused == null) return false;

            pausedBehaviorNode = null;
            if (updateFrame - pausedFrame > MaxPauseFrames || paused.IsDoneOrAborted() || !paused.CanResume())
            {
                paused.OnExit();
                return false;
            }

            BotLog($"Resumed {paused.GetType()} after dodging");
            behaviorNode = paused;
            return true;
        }

        void DiscardPausedBehaviorNode()
        {
            pausedBehaviorNode?.OnExit();
            pausedBehaviorNode = null;
        }

        bool IsSameBehaviorNode(BehaviorNode oldBehaviorNode, BehaviorNode newBehaviorNode)
        {
            if (oldBehaviorNode.GetType() != newBehaviorNode.GetType())
            {
                return false;
            }

            if (oldBehaviorNode is DebugRandomInputBN oldDebugRandomInputBN && newBehaviorNode is DebugRandomInputBN newDebugRandomInputBN)
            {
                return oldDebugRandomInputBN.changeInputs == newDebugRandomInputBN.changeInputs;
            }

            return true;
        }

        public FdPoint GetCurrentOrPredictedCenterPos()
        {
            FdPoint predictedPos = character.GetCenterPos();

            if (character.match is not OnlineMatch om)
            {
                return predictedPos;
            }

            OnlineWorldHost? onlineWorldHost = om.onlineWorldHost;
            if (onlineWorldHost == null)
            {
                return predictedPos;
            }

            // Both a takeover bot's and the bot input owner's CPU bots' inputs only apply after the input delay
            InputSyncer inputSyncer = onlineWorldHost.inputSyncer;
            for (int frameNum = inputSyncer.frameNum; frameNum < inputSyncer.frameNumPlusDelay; frameNum++)
            {
                if (inputSyncer.TryGetCapturedInput(character.playerId, frameNum, out FrameInput frameInput))
                {
                    predictedPos += GetPredictedMoveAmount(frameInput);
                }
            }

            return predictedPos;
        }

        FdPoint GetPredictedMoveAmount(FrameInput frameInput)
        {
            FdPoint moveAmount = FdPoint.Zero;
            SyncedInputReader input = new SyncedInputReader(frameInput);

            if (input.IsHeld(Control.Left))
            {
                moveAmount.x = -character.speed;
            }
            else if (input.IsHeld(Control.Right))
            {
                moveAmount.x = character.speed;
            }

            if (input.IsHeld(Control.Down))
            {
                moveAmount.y = character.speed;
            }
            else if (input.IsHeld(Control.Up))
            {
                moveAmount.y = -character.speed;
            }

            if (moveAmount.x != 0 && moveAmount.y != 0)
            {
                moveAmount.x = character.diagonalSpeed * moveAmount.x.sign;
                moveAmount.y = character.diagonalSpeed * moveAmount.y.sign;
            }

            return moveAmount;
        }

        const int ClosestNodeCacheFrames = 60;
        WorldSection? closestNodeCacheSection;
        GridCoords closestNodeCacheCoords;
        int closestNodeCacheFrame;
        NavMeshNode? closestNodeCache;

        public async ValueTask<NavMeshNode?> FindClosestNodeToCharacterAsync()
        {
            // Mid nav link, the node being walked to is a fine start node and skips an expensive flood fill
            if (behaviorNode?.GetCurrentPathData()?.GetTilePathDestNode() is NavMeshNode tilePathDestNode)
            {
                return tilePathDestNode;
            }

            WorldSection section = character.section;
            GridCoords coords = GetPathfindingGridCoords(character);
            if (closestNodeCacheSection == section && closestNodeCacheCoords.Equals(coords) && updateFrame - closestNodeCacheFrame < ClosestNodeCacheFrames)
            {
                return closestNodeCache;
            }

            NavMeshNode? closestNode = await character.baseLayer.FindClosestNodeAsync(
                this,
                pathfinder,
                "FindClosestNodeToCharacter",
                coords,
                Bot.FindClosestNodeToCharacterMaxVisitedTiles);

            // Walled in by deep water with no node, i.e. a shallow pocket or a small island
            if (closestNode == null && !isCutOffByWater && character.CanSwim())
            {
                cutOffByWaterUntilFrame = updateFrame + CutOffByWaterFrames;
                BotLog($"Cut off by water at {section.name} {coords}, opening water to swim out");
                closestNode = await character.baseLayer.FindClosestNodeAsync(this, pathfinder, "FindClosestNodeToCharacterCutOffByWater", coords, Bot.FindClosestNodeToCharacterMaxVisitedTiles);
            }

            closestNodeCacheSection = section;
            closestNodeCacheCoords = coords;
            closestNodeCacheFrame = updateFrame;
            closestNodeCache = closestNode;
            return closestNode;
        }

        // Checked, in order, when the character's own grid coords aren't pathable: the 8 immediately
        // surrounding coords, then the 4 coords 2 tiles up/down/left/right.
        static readonly (int iOffset, int jOffset)[] NearbyPathableCoordOffsets =
        {
            (-1, -1), (-1, 0), (-1, 1),
            (0, -1), (0, 1),
            (1, -1), (1, 0), (1, 1),
            (-2, 0), (2, 0), (0, -2), (0, 2),
        };

        // Wrapper around Character.GetGridCoords() for use as a pathfinding start/end point. If the character's
        // current tile isn't pathable (e.g. they got knocked into a wall or off the nav mesh), manually checks
        // NearbyPathableCoordOffsets for a nearby pathable tile instead of handing the pathfinder an unusable coordinate.
        // IMPORTANT: pass forCharacter rather than always using this bot's own character because callers also need this for
        // other characters, e.g. BotTargeter resolving a combat target's coords for pathfinding purposes.
        public GridCoords GetPathfindingGridCoords(Character forCharacter)
        {
            return GetPathfindingGridCoords(forCharacter.baseLayer, forCharacter.GetGridCoords());
        }

        // Same for any spot, i.e. an item lying on a tile the bot can't walk on, like a bush it can't lift
        public GridCoords GetPathfindingGridCoords(WorldSectionLayer layer, GridCoords coords)
        {
            if (pathfinder.IsWalkable(layer.tileGrid, coords))
            {
                return coords;
            }

            for (int i = 0; i < NearbyPathableCoordOffsets.Length; i++)
            {
                (int iOffset, int jOffset) = NearbyPathableCoordOffsets[i];
                GridCoords candidate = new(coords.i + iOffset, coords.j + jOffset);
                if (pathfinder.IsWalkable(layer.tileGrid, candidate))
                {
                    return candidate;
                }
            }

            BotLog($"Invalid point for pathfinding at {coords} in {layer.section.name}, could not find a nearby pathable tile.");
            return coords;
        }

        bool IsTileWalkableForPathfinding(WorldSectionLayer layer, int i, int j)
        {
            TileData[,] tileGrid = layer.tileGrid;
            if (i < 0 || i >= tileGrid.GetLength(0) || j < 0 || j >= tileGrid.GetLength(1))
            {
                return false;
            }

            TileData tile = tileGrid[i, j];
            return IsTilePathableForPathfinding(layer, tile, new GridCoords(i, j), onSwimLink: true);
        }

        bool IsNavMeshLinkDestinationWalkable(NavMeshNode to)
        {
            if (to.mapSection == null)
            {
                return false;
            }

            WorldSectionLayer layer = to.mapSection.baseLayer;
            return IsLinkDestinationTileWalkable(layer, to.coords.i, to.coords.j)
                && IsLinkDestinationTileWalkable(layer, to.coords.i, to.coords.j + 1)
                && IsLinkDestinationTileWalkable(layer, to.coords.i + 1, to.coords.j)
                && IsLinkDestinationTileWalkable(layer, to.coords.i + 1, to.coords.j + 1);
        }

        // A hole entrance's node sits on its pit tiles, which are walked into to fall through, like TilePathfinder's isDestPitEntrance
        bool IsLinkDestinationTileWalkable(WorldSectionLayer layer, int i, int j)
        {
            if (IsTileWalkableForPathfinding(layer, i, j)) return true;
            TileData[,] tileGrid = layer.tileGrid;
            return i >= 0 && i < tileGrid.GetLength(0) && j >= 0 && j < tileGrid.GetLength(1) && tileGrid[i, j].hasPitEntranceTag;
        }

        public void MarkNavLinkFailed(NavMeshNode from, NavMeshNode to)
        {
            failedNavLinkUntilFrame[NavMeshModel.GetLinkKey(from.id, to.id)] = updateFrame + FailedNavLinkSkipFrames;
            BotLog($"Skipping the nav link from {from.mapSectionName} {from.coords} to {to.mapSectionName} {to.coords} for {FailedNavLinkSkipFrames / 60}s, since no tile path was found along it");
        }

        public bool IsNavMeshLinkWalkable(NavMeshNode from, NavMeshNode to)
        {
            if (!IsNavMeshLinkDestinationWalkable(to))
            {
                return false;
            }

            int linkKey = NavMeshModel.GetLinkKey(from.id, to.id);
            if (failedNavLinkUntilFrame.TryGetValue(linkKey, out int skipUntilFrame) && updateFrame < skipUntilFrame)
            {
                return false;
            }

            if (!world.navMesh.blockingTileClumpsByLink.TryGetValue(linkKey, out List<NavMeshLinkBlockingTileClumpModel>? blockingTileClumps))
            {
                return true;
            }

            if (from.mapSection == null || from.mapSection != to.mapSection)
            {
                return true;
            }

            WorldSectionLayer layer = from.mapSection.baseLayer;
            for (int i = 0; i < blockingTileClumps.Count; i++)
            {
                NavMeshLinkBlockingTileClumpModel blockingTileClump = blockingTileClumps[i];
                if (IsBlockingTileClumpCleared(layer, blockingTileClump))
                {
                    continue;
                }

                if (!CanOvercomeBlockingTileClump(layer, blockingTileClump))
                {
                    return false;
                }
            }

            return true;
        }

        bool IsBlockingTileClumpCleared(WorldSectionLayer layer, NavMeshLinkBlockingTileClumpModel blockingTileClump)
        {
            if (!world.tileClumps.TryGetValue(blockingTileClump.tileClumpName, out TileClump? originalTileClump))
            {
                return false;
            }

            GridCoords topLeftCoords = new(blockingTileClump.topLeftCoords);

            // Some transforms leave solid tiles behind (e.g. a big rock lifted off a GroundEntrance, whose edges are walls),
            // so a clump that became one of its transform targets counts as cleared even if not every tile is walkable
            if (IsTransformedInto(layer, originalTileClump.transformClumpName, topLeftCoords)
                || IsTransformedInto(layer, originalTileClump.transformClumpName2, topLeftCoords)
                || IsTransformedInto(layer, originalTileClump.transformClumpName3, topLeftCoords)
                || IsTransformedInto(layer, originalTileClump.transformClumpName4, topLeftCoords))
            {
                return true;
            }

            for (int i = topLeftCoords.i; i < topLeftCoords.i + originalTileClump.rows; i++)
            {
                for (int j = topLeftCoords.j; j < topLeftCoords.j + originalTileClump.cols; j++)
                {
                    if (i < 0 || i >= layer.tileGrid.GetLength(0) || j < 0 || j >= layer.tileGrid.GetLength(1))
                    {
                        return false;
                    }

                    if (layer.tileGrid[i, j].hitboxMode != TileHitboxMode.None)
                    {
                        return false;
                    }
                }
            }

            return true;
        }

        bool IsTransformedInto(WorldSectionLayer layer, string transformClumpName, GridCoords topLeftCoords)
        {
            return transformClumpName != ""
                && world.tileClumps.TryGetValue(transformClumpName, out TileClump? transformTileClump)
                && transformTileClump.CheckIfClumpMatches(layer.tileGrid, topLeftCoords.i, topLeftCoords.j);
        }

        bool CanOvercomeBlockingTileClump(WorldSectionLayer layer, NavMeshLinkBlockingTileClumpModel blockingTileClump)
        {
            string tileClumpName = blockingTileClump.tileClumpName;
            /*
            // AFUTURE if hammer, comment this out, then make bot use hammer if blocked by stake
            if (tileClumpName.StartsWith("Stake", StringComparison.Ordinal))
            {
                return character.inventory.HasItem(ItemType.hammer);
            }
            */

            if (tileClumpName.StartsWith("RockPile", StringComparison.Ordinal))
            {
                return CanDashThroughRockPile();
            }

            if (tileClumpName.StartsWith("RockBlack", StringComparison.Ordinal))
            {
                return CanLift() && character.inventory.HasItem(ItemType.titansMitt);
            }

            if (tileClumpName.StartsWith("Rock", StringComparison.Ordinal))
            {
                return CanLift() && character.inventory.HasItem(ItemType.powerGlove);
            }

            if (tileClumpName.StartsWith("Bush", StringComparison.Ordinal) || tileClumpName.StartsWith("Pot", StringComparison.Ordinal))
            {
                return CanLift() && !IsLiftableTileClumpInStorm(layer, new GridCoords(blockingTileClump.topLeftCoords));
            }

            if (tileClumpName.StartsWith("CW", StringComparison.Ordinal))
            {
                return Bomb.HasAnyBombs(character.inventory) && behaviorNode is not DodgeBN;
            }

            if (tileClumpName.StartsWith("SCW", StringComparison.Ordinal))
            {
                return character.inventory.HasItem(ItemType.superBomb) && behaviorNode is not DodgeBN;
            }

            return tileClumpName.StartsWith("Door", StringComparison.Ordinal);
        }

        public bool IsPointOfInterestSafe(WorldSection section, GridCoords coords)
        {
            return !world.storm.IsPosInStorm(coords.ToNavMeshNodeFdPoint(), section);
        }

        public bool IsPointOfInterestSafe(WorldSection section, FdPoint pos)
        {
            return !world.storm.IsPosInStorm(pos, section);
        }

        public bool IsPointInStormOrRiskZone(WorldSection section, GridCoords coords, Fd extraSafetyRadius = default)
        {
            return IsPointInStormOrRiskZone(section, coords.ToNavMeshNodeFdPoint(), extraSafetyRadius);
        }

        // For ruling out targets (chests, roam spots, the master sword). A dumb bot evades the storm anywhere outside the next circle (see
        // IsInDumbBotDangerZone), even where the risk zone is off, so a target there would just pull it back and forth between the two
        public bool IsPointInStormOrRiskZone(WorldSection section, FdPoint pos, Fd extraSafetyRadius = default)
        {
            return world.storm.IsPosInStorm(pos, section)
                || world.storm.IsPosInRiskZoneNotStorm(pos, section, extraSafetyRadius)
                || (!isSmart && world.storm.IsPosOutsideNextSafeZone(pos, section, extraSafetyRadius));
        }

        // Dumb bots hold position rather than drifting toward the storm center, so they must treat anywhere outside the next
        // circle as dangerous at every phase, not just where the risk zone applies, or late fast shrinks catch them parked
        public bool IsInDumbBotDangerZone(Fd extraSafetyRadius = default)
        {
            FdPoint pos = character.GetCenterPos();
            return world.storm.IsPosInStorm(pos, character.section)
                || world.storm.IsPosOutsideNextSafeZone(pos, character.section, extraSafetyRadius);
        }

        public bool IsTilePathableForPathfinding(TileData tile, GridCoords coords)
        {
            return IsTilePathableForPathfinding(character.baseLayer, tile, coords, onSwimLink: false)
                && !character.baseLayer.IsTileOccupiedByCharacterBlockingActor(coords);
        }

        bool IsTilePathableForSwimLink(TileData tile, GridCoords coords)
        {
            return IsTilePathableForPathfinding(character.baseLayer, tile, coords, onSwimLink: true)
                && !character.baseLayer.IsTileOccupiedByCharacterBlockingActor(coords);
        }

        // Swimming is the nav mesh's call, like in the editor where only links to water nodes cross water. So water is open only on such a
        // link, or once already swimming (i.e. knocked in) to get back out, or when cut off by water, and other paths (combat, dodges, pickups) stay on land.
        // Read on pathfinding threads, where a swim state change mid-search is a benign race
        bool IsTilePathableForPathfinding(WorldSectionLayer layer, TileData tile, GridCoords coords, bool onSwimLink)
        {
            if (tile.hasPitTag) return false;
            if (tile.hasNoPathTag) return false;
            if (tile.hasWaterTag) return character.CanSwim() && (onSwimLink || isCutOffByWater || character.charState is SwimState or WhirlpoolState);

            return tile.hitboxMode == TileHitboxMode.None
                || IsTileClumpPathableForPathfinding(layer, tile.tileClumpTypeForNav, tile, coords);
        }

        bool IsTileClumpPathableForPathfinding(WorldSectionLayer layer, TileClumpTypeForNav tileClumpType, TileData tile, GridCoords coords)
        {
            return tileClumpType switch
            {
                TileClumpTypeForNav.Door => true,
                TileClumpTypeForNav.Bush => CanLift() && !IsLiftableTileClumpInStorm(layer, coords),
                TileClumpTypeForNav.Pot => CanLift() && !IsLiftableTileClumpInStorm(layer, coords),
                TileClumpTypeForNav.LightRock => CanLift() && character.inventory.HasItem(ItemType.powerGlove),
                TileClumpTypeForNav.HeavyRock => CanLift() && character.inventory.HasItem(ItemType.titansMitt),
                TileClumpTypeForNav.RockPile => CanDashThroughRockPile() && IsRockPileOpeningAt(layer, coords),
                // BombWallReflex bombs it once the bot walks into it. Not while dodging, where the reflex is off and a way out through the wall
                // just pins the bot against it. Read on pathfinding threads, where the BN changing mid-search is a benign race
                TileClumpTypeForNav.CrackedWall => Bomb.HasAnyBombs(character.inventory) && behaviorNode is not DodgeBN && IsCrackedWallOpeningAt(layer, coords, TileClumpTags.CrackedWall),
                TileClumpTypeForNav.SuperCrackedWall => character.inventory.HasItem(ItemType.superBomb) && behaviorNode is not DodgeBN && IsCrackedWallOpeningAt(layer, coords, TileClumpTags.SuperCrackedWall),
                //TileClumpTypeForNav.Stake => character.inventory.HasItem(ItemType.hammer), // AFUTURE if hammer, comment this out, then make bot use hammer if blocked by stake
                _ => false
            };
        }

        // A bunny can't lift anything, not even bushes, pots or signs. Read on pathfinding threads, where a bunnify mid-search is a benign race
        bool CanLift()
        {
            return !character.bunnyComponent.isBunny;
        }

        // PegasusBootsReflex dashes into it once the bot walks into it. Not while dodging, like cracked walls. Read on pathfinding threads,
        // where an item or BN change mid-search is a benign race
        bool CanDashThroughRockPile()
        {
            return character.CanUseItems() && character.inventory.HasItem(ItemType.pegasusBoots) && behaviorNode is not DodgeBN;
        }

        // One hiding an entrance keeps solid sides once broken, so only a path through where it opens up gets in
        static bool IsRockPileOpeningAt(WorldSectionLayer layer, GridCoords coords)
        {
            if (layer.GetTileClumpInstance(coords) is not TileClumpInstance clump || !clump.tileClump.HasTag(TileClumpTags.RockPile)) return false;

            bool[,]? walkableOnceOpened = clump.tileClump.walkableOnceOpened;
            return walkableOnceOpened == null || walkableOnceOpened[coords.i - clump.i1, coords.j - clump.j1] || !layer.TileClumpOverlapsEntrance(clump);
        }

        // Nav types come from tile ids, and cracked wall clumps reuse plain wall tiles at their edges, so plain walls built from those
        // tiles read as cracked walls too. Only a spot that's actually part of one counts, and only where it opens up once bombed:
        // a path through a cell that stays solid would pin the bot against it after the blast
        static bool IsCrackedWallOpeningAt(WorldSectionLayer layer, GridCoords coords, string tag)
        {
            if (layer.GetTileClumpInstance(coords) is not TileClumpInstance clump || !clump.tileClump.HasTag(tag)) return false;

            bool[,]? walkableOnceOpened = clump.tileClump.walkableOnceOpened;
            return walkableOnceOpened == null || walkableOnceOpened[coords.i - clump.i1, coords.j - clump.j1];
        }

        bool IsLiftableTileClumpInStorm(WorldSectionLayer layer, GridCoords coords)
        {
            TileClumpInstance? tileClumpInstance = layer.GetTileClumpInstance(coords);
            if (tileClumpInstance == null)
            {
                return world.storm.IsGridCoordsInStorm(coords, layer.section);
            }

            for (int i = tileClumpInstance.Value.i1; i <= tileClumpInstance.Value.i2; i++)
            {
                for (int j = tileClumpInstance.Value.j1; j <= tileClumpInstance.Value.j2; j++)
                {
                    if (world.storm.IsGridCoordsInStorm(new GridCoords(i, j), layer.section))
                    {
                        return true;
                    }
                }
            }

            return false;
        }

        // A cost rather than a wall, so a bot already in danger still finds the quickest way out
        double GetDangerDetourCostToTile(TileData[,] tileGrid, GridCoords coords)
        {
            return GetPathfindingCostToTile(tileGrid, coords) * (IsTileInDanger(coords, forDetour: true) ? DangerPathfindingCostMultiplier : 1);
        }

        // Main thread only. forDetour: see BotDangerZones.IsInDanger
        public bool IsTileInDanger(GridCoords coords, bool forDetour = false)
        {
            return character.section.botDangerZones.IsInDanger(character, coords.ToNavMeshNodeFdPoint(), forDetour);
        }

        public bool IsInDanger()
        {
            return character.section.botDangerZones.IsInDanger(character, character.GetCenterPos());
        }

        // Main thread only. Whether any tile under the body at a path node is obstructed, see IsTileObstructed
        public bool IsPathNodeObstructed(GridCoords coords)
        {
            TileData[,] tileGrid = character.baseLayer.tileGrid;
            for (int i = coords.i; i <= coords.i + 1; i++)
            {
                for (int j = coords.j; j <= coords.j + 1; j++)
                {
                    if (i < 0 || j < 0 || i >= tileGrid.GetLength(0) || j >= tileGrid.GetLength(1)) continue;
                    if (IsTileObstructed(tileGrid[i, j], new GridCoords(i, j))) return true;
                }
            }
            return false;
        }

        // Main thread only. Paths go through bushes, pots and rocks to lift them, and don't know about somaria blocks. Walking into one
        // stalls the bot, so the path's look-ahead detours around a resting block, and around liftables while the bot can't lift
        bool IsTileObstructed(TileData tile, GridCoords coords)
        {
            if (tile.hitboxMode != TileHitboxMode.None && IsLiftableNavType(tile.tileClumpTypeForNav) && !CanLiftNow()) return true;
            return IsTileUnderCaneBlock(coords);
        }

        static bool IsLiftableNavType(TileClumpTypeForNav type)
        {
            return type is TileClumpTypeForNav.Bush or TileClumpTypeForNav.Pot or TileClumpTypeForNav.LightRock or TileClumpTypeForNav.HeavyRock;
        }

        // Carrying something, or holding a spin charge that lifting would lose
        bool CanLiftNow()
        {
            return character.charState is not LiftState and not SpinAttackChargeState;
        }

        bool IsTileUnderCaneBlock(GridCoords coords)
        {
            List<CaneBlock> caneBlocks = character.section.caneBlocks;
            if (caneBlocks.Count == 0) return false;

            IntRect tileRect = IntRect.CreateWH(coords.j * 8, coords.i * 8, 8, 8);
            for (int i = 0; i < caneBlocks.Count; i++)
            {
                CaneBlock block = caneBlocks[i];
                if (block.liftableComponent.CanBeLifted() && block.colliderComponent.GetWallColliderBoundingRect().Overlaps(tileRect)) return true;
            }
            return false;
        }

        // Written on the main thread each update, since pathfinding callbacks on the worker thread can't read the character's position
        volatile bool isInStormForPathfinding;

        public double GetPathfindingCostToTile(TileData[,] tileGrid, GridCoords coords)
        {
            double cost = GetStormPathfindingCostToTile(tileGrid, coords);
            return BotTileHazards.IsNearHazard(tileGrid, coords) ? cost * BotTileHazards.PathfindingCostMultiplier : cost;
        }

        // A bot in the storm crosses storm tiles on any way out, and at the full multiplier each one gives A* that much more slack to search
        // around the path, so a few of them ran it past its visited tile cap. Every move then aborted and the bot stood still in the storm
        // until it died. A smaller multiplier still prefers getting out early
        double GetStormPathfindingCostToTile(TileData[,] tileGrid, GridCoords coords)
        {
            WorldSection section = world.sectionsByBaseTileGrid.GetValueOrDefault(tileGrid) ?? character.section;
            if (!world.storm.IsGridCoordsInStorm(coords, section)) return 1;
            return isInStormForPathfinding ? InStormPathfindingCostMultiplier : StormPathfindingCostMultiplier;
        }

        public bool IsWaterTile(GridCoords coords)
        {
            return IsWaterTile(character.baseLayer.tileGrid, coords.i, coords.j);
        }

        static bool IsWaterTile(TileData[,] tileGrid, int i, int j)
        {
            return i >= 0 && i < tileGrid.GetLength(0) && j >= 0 && j < tileGrid.GetLength(1) && tileGrid[i, j].hasWaterTag;
        }

        // Nodes stand on the 2x2 tiles from their coords. Same rule as the editor's NavNodeTouchesWater
        public static bool IsNavNodeInWater(NavMeshNode? node)
        {
            if (node?.mapSection == null) return false;
            TileData[,] tileGrid = node.mapSection.baseLayer.tileGrid;
            GridCoords c = node.coords;
            return IsWaterTile(tileGrid, c.i, c.j) || IsWaterTile(tileGrid, c.i, c.j + 1) || IsWaterTile(tileGrid, c.i + 1, c.j) || IsWaterTile(tileGrid, c.i + 1, c.j + 1);
        }

        bool CanUseLedgeTileForPathfinding(GridCoords coords)
        {
            return !character.section.IsLedgeTainted(coords);
        }

        public double GetPathfindingCostToNode(NavMeshNode node)
        {
            return node.mapSection != null && world.storm.IsGridCoordsInStorm(node.coords, node.mapSection)
                ? StormPathfindingCostMultiplier
                : 1;
        }

        public void MarkFieldItemUnpickupable(FieldItem fieldItem)
        {
            unpickupableFieldItems.Add(fieldItem);
        }

        // Moon pearls the bot couldn't path to, skipped for a while rather than for good, since the failure can be temporary (i.e. a nav link
        // skipped after a failed tile path) and writing off the only pearl in reach kills the bot in the storm
        readonly Dictionary<FieldItem, int> skippedMoonPearlUntilFrame = new();
        const int SkippedMoonPearlFrames = 5 * 60;

        public void SkipMoonPearl(FieldItem pearl)
        {
            skippedMoonPearlUntilFrame[pearl] = updateFrame + SkippedMoonPearlFrames;
        }

        public bool IsMoonPearlSkipped(FieldItem pearl)
        {
            if (!skippedMoonPearlUntilFrame.TryGetValue(pearl, out int untilFrame)) return false;
            if (updateFrame < untilFrame) return true;
            skippedMoonPearlUntilFrame.Remove(pearl);
            return false;
        }

        // Collectables (rupees, hearts, etc) the bot walked up to but couldn't touch, i.e. one that landed in a bush with no closer
        // spot to stand, so it doesn't keep going back for them
        public HashSet<Actor> unreachableCollectables = [];

        // Main thread only
        public void BotLog([InterpolatedStringHandlerArgument("")] BotStory.Message message)
        {
            if (!message.enabled) return;
            story.EndEntry();
            Debug.main?.BreakOnBotLogIfNeeded(character);
        }
    }
}
