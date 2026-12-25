using Shared;
using System.Diagnostics;
using System.Text;
using Color = SFML.Graphics.Color;

namespace Royale2D
{
    public enum ForceBehaviorNode
    {
        None,
        RandomInput,
        RandomInputHold,
        BattleBus,
        Combat,
        CollectItem,
        MoveToSquadLead,
        GetMasterSword,
        EvadeStorm,
        Roam,
        Chest,
        HoldPosition,
        MoveToStormCenter,
        MoveToMoonPearl,
        // Walks to Debug.forceMoveToTarget
        MoveTo,
        CrystalRush
    }

    // A new one per run, so a reset retries a move the bot already finished. Bots tell runs apart by reference
    public class ForceMoveToTarget
    {
        public readonly string debugSpot;

        public ForceMoveToTarget(string debugSpot)
        {
            this.debugSpot = debugSpot;
        }
    }

    public enum BotDebugTextMode
    {
        None,
        Spectated,
        All
    }

    public partial class Debug
    {
        public int cpuCount;
        public bool cpuAttack;
        public bool botUpdatesDisabled;
        // Bots always get their full update, ignoring the frame budget (see BotUpdater). Always on for tests and fast forward, so they
        // don't depend on the machine's speed
        public bool unbudgetedBots;
        // Pins the smart bot count instead of letting BotGovernor size it, for reproducible perf comparisons
        public int? forcedSmartBotCount;
        public bool botsUnbudgeted => unbudgetedBots || isFastForwarding || testScenarioRunner != null || botStuckRunner != null || botDeathRunner != null;
        // Every bot, including the F10 bot takeover one, is dumb
        public bool forceDumbBots;
        // Every bot is smart, ignoring the smart bot cap. forceDumbBots wins if both are set
        public bool forceSmartBots;
        // Every bot starts at this difficulty instead of the match setting's
        public Shared.BotDifficulty? forceBotDifficulty;
        // Every bot notices this share of other characters' attacks to dodge, instead of its difficulty's
        public int? forceBotDodgeChancePercent;
        // Every bot rolls this chance to charge a spin attack while closing in, instead of its difficulty's
        public int? forceBotSpinChargeChancePercent;
        // Every bot rolls this chance to dash at a lined up enemy with the pegasus boots, instead of its difficulty's
        public int? forceBotDashAttackChancePercent;
        // This share of bots spams rolls in fights, instead of their difficulty's. 100 shows what fighting roll-happy humans would be like
        public int? forceBotCombatRollSpamChancePercent;
        // How many bots rush the master sword, instead of the random roll
        public int? forceMasterSwordRushers;
        public bool botRandomInputMode;
        public bool botRandomInputMode2;
        public bool showBotGridCoordsPath;
        bool warnedShowBotGridCoordsPathRequiresNonThreadedPathfinding;
        public bool showNavMesh;
        public bool singleThreadedPathfinding;
        public int? pathfindingThreadCount;
        // Outside replays only. Options.showBotDebugText shows it everywhere, and this narrows it to the spectated bot when Spectated
        public BotDebugTextMode botDebugTextMode;
        // Draws where the spectated bot's preferred weapon would hit, as the positions a target has to be at
        public bool showBotHitZones;
        // Draws each bot's selected item above its head
        public bool showBotSelectedItem;
        readonly List<BotWeaponSlot> botHitZoneWeaponSlots = [];
        public bool breakOnBotLogEnabled;
        public int breakOnBotLogPlayerId = -1;
        // Pixel position bots path toward as the storm center, in place of the real one
        public IntPoint? mockStormCenterPos;
        public ForceBehaviorNode forceBehaviorNode;
        public ForceMoveToTarget? forceMoveToTarget;
        // Bots for these characters skip their behavior and just hold these inputs
        public readonly Dictionary<Character, List<string>> forcedBotHeldInputs = [];
        static readonly (string sectionName, int i, int j)[] openAllChestNodeCoordExceptions = [("main", 398, 228), ("main", 396, 232), ("main", 394, 236)];
        public ItemType? nextChestItemType;
        public bool botSpecialBehaviorAlways;
        // Every sword swing by any character. For e2e test scenarios that check a swing lands the first time, reset at the start of each one
        public int swordSwingCount;

        public readonly StringBuilder enactedInputsSb = new();
        static readonly NoAllocList<(string name, FrameInput input)> recordedInputs = new();
        public void RecordEnactedInputs(int frameNum, Dictionary<int, SyncedInputReader> playerIdToInputsThisFrame, List<Character> characters)
        {
            using var recordedInputsContext = recordedInputs.Use();
            List<(string name, FrameInput input)> recordedInputsResults = recordedInputsContext.list;
            recordedInputsResults.Clear();
            foreach (Character character in characters)
            {
                if (playerIdToInputsThisFrame.TryGetValue(character.playerId, out SyncedInputReader inputReader))
                {
                    recordedInputsResults.Add((character.player.name, inputReader.current));
                }
            }
            recordedInputsResults.Sort((a, b) => string.CompareOrdinal(a.name, b.name));

            foreach ((string name, FrameInput input) in recordedInputsResults)
            {
                enactedInputsSb.Append($"Frame {frameNum}, {name}: {input}\n");
            }
        }

        public void OpenEveryChestNodeExceptHardCoded(World world)
        {
            int openedCount = 0;
            int skippedCount = 0;

            for (int i = 0; i < world.navMesh.nodes.Count; i++)
            {
                NavMeshNode node = world.navMesh.nodes[i];
                if (node.type != NavMeshNodeType.Chest)
                {
                    continue;
                }

                if (IsOpenAllChestNodeException(node) || !TryOpenChestNode(node))
                {
                    skippedCount++;
                    continue;
                }

                openedCount++;
            }

            Console.WriteLine($"Opened {openedCount} chest nodes and skipped {skippedCount} chest nodes.");
        }

        bool IsOpenAllChestNodeException(NavMeshNode node)
        {
            for (int i = 0; i < openAllChestNodeCoordExceptions.Length; i++)
            {
                (string sectionName, int nodeI, int nodeJ) = openAllChestNodeCoordExceptions[i];
                if (node.mapSectionName == sectionName && node.coords.i == nodeI && node.coords.j == nodeJ)
                {
                    return true;
                }
            }

            return false;
        }

        bool TryOpenChestNode(NavMeshNode node)
        {
            if (node.mapSection == null || node.chestCoords == null)
            {
                return false;
            }

            WorldSectionLayer layer = node.mapSection.baseLayer;
            TileClumpInstance? tileClumpInstance = layer.GetTileClumpInstance(node.chestCoords.Value);
            if (tileClumpInstance == null || tileClumpInstance.Value.tileClump.name.EndsWith("Open"))
            {
                return false;
            }

            layer.TransformTileClump(tileClumpInstance.Value);
            return true;
        }

        public void BreakOnBotLogIfNeeded(Character character)
        {
            if (breakOnBotLogEnabled && character.playerId == breakOnBotLogPlayerId)
            {
                breakOnBotLogEnabled = false;
                breakOnBotLogPlayerId = -1;
                Debugger.Break();
            }
        }

        public void ToggleBreakOnBotLog(World world)
        {
            if (breakOnBotLogEnabled)
            {
                breakOnBotLogEnabled = false;
                breakOnBotLogPlayerId = -1;
                return;
            }

            Character? bot = GetSelectedDebugBot(world);
            if (bot == null)
            {
                return;
            }

            breakOnBotLogEnabled = true;
            breakOnBotLogPlayerId = bot.playerId;
        }

        Character? GetSelectedDebugBot(World world)
        {
            Character specCharacter = world.specCharacter;
            if (IsSelectableDebugBot(specCharacter))
            {
                return specCharacter;
            }

            Character? mainCharacter = world.mainCharacter;
            if (mainCharacter == null || !mainCharacter.IsAlive())
            {
                return null;
            }

            Character? closestBot = null;
            FdPoint mainCharacterPos = mainCharacter.GetOverworldPos();
            long closestDistance = long.MaxValue;
            for (int i = 0; i < world.characters.Count; i++)
            {
                Character character = world.characters[i];
                if (!IsSelectableDebugBot(character))
                {
                    continue;
                }

                long distance = character.GetOverworldPos().SqeuDistanceTo(mainCharacterPos).internalVal;
                if (distance < closestDistance)
                {
                    closestBot = character;
                    closestDistance = distance;
                }
            }

            return closestBot;
        }

        bool IsSelectableDebugBot(Character character)
        {
            return character.IsBotOrTakeover() && !character.isDestroyed && character.IsAlive();
        }

        void DebugKillAllBotsExceptOne(World world)
        {
            Character? botToKeepAlive = null;
            for (int i = 0; i < world.characters.Count; i++)
            {
                Character character = world.characters[i];
                if (character.player.isBot && character.IsAlive())
                {
                    botToKeepAlive = character;
                    break;
                }
            }

            if (botToKeepAlive == null)
            {
                return;
            }

            for (int i = 0; i < world.characters.Count; i++)
            {
                Character character = world.characters[i];
                if (character.player.isBot && character != botToKeepAlive)
                {
                    DebugKillCharacter(world, character);
                }
            }
        }


        #region toggle bot max visited tiles

        int originalFindClosestNodeToCharacterMaxVisitedTiles;
        int originalTryCreateDirectMoveBNToNearestChestMaxVisitedTiles;
        int originalTryFindTilePathToPickupMaxVisitedTiles;
        int originalTryFindTilePathToTargetMaxVisitedTiles;
        int originalTryFindNodePathToTargetMaxVisitedTiles;
        int originalUpdatePathToNodeMaxVisitedTiles;
        int originalUpdatePathToGridCoordsMaxVisitedTiles;
        int originalTryFindNodePathToMasterSwordMaxVisitedTiles;
        int originalMeasureNodeSkipPathLengthMaxVisitedTiles;
        int originalTryShortcutToDirectDestinationPathMaxVisitedTiles;
        bool botMaxVisitedTilesForcedUnlimited;
        void SaveOriginalBotMaxVisitedTiles()
        {
            originalFindClosestNodeToCharacterMaxVisitedTiles = Bot.FindClosestNodeToCharacterMaxVisitedTiles;
            originalTryCreateDirectMoveBNToNearestChestMaxVisitedTiles = Bot.TryCreateDirectMoveBNToNearestChestMaxVisitedTiles;
            originalTryFindTilePathToPickupMaxVisitedTiles = Bot.TryFindTilePathToPickupMaxVisitedTiles;
            originalTryFindTilePathToTargetMaxVisitedTiles = Bot.TryFindTilePathToTargetMaxVisitedTiles;
            originalTryFindNodePathToTargetMaxVisitedTiles = Bot.TryFindNodePathToTargetMaxVisitedTiles;
            originalUpdatePathToNodeMaxVisitedTiles = Bot.UpdatePathToNodeMaxVisitedTiles;
            originalUpdatePathToGridCoordsMaxVisitedTiles = Bot.UpdatePathToGridCoordsMaxVisitedTiles;
            originalTryFindNodePathToMasterSwordMaxVisitedTiles = Bot.TryFindNodePathToMasterSwordMaxVisitedTiles;
            originalMeasureNodeSkipPathLengthMaxVisitedTiles = Bot.MeasureNodeSkipPathLengthMaxVisitedTiles;
            originalTryShortcutToDirectDestinationPathMaxVisitedTiles = Bot.TryShortcutToDirectDestinationPathMaxVisitedTiles;
        }

        void ToggleBotMaxVisitedTiles()
        {
            if (botMaxVisitedTilesForcedUnlimited)
            {
                RestoreOriginalBotMaxVisitedTiles();
            }
            else
            {
                SetBotMaxVisitedTiles(int.MaxValue);
            }

            botMaxVisitedTilesForcedUnlimited = !botMaxVisitedTilesForcedUnlimited;
        }

        void RestoreOriginalBotMaxVisitedTiles()
        {
            Bot.FindClosestNodeToCharacterMaxVisitedTiles = originalFindClosestNodeToCharacterMaxVisitedTiles;
            Bot.TryCreateDirectMoveBNToNearestChestMaxVisitedTiles = originalTryCreateDirectMoveBNToNearestChestMaxVisitedTiles;
            Bot.TryFindTilePathToPickupMaxVisitedTiles = originalTryFindTilePathToPickupMaxVisitedTiles;
            Bot.TryFindTilePathToTargetMaxVisitedTiles = originalTryFindTilePathToTargetMaxVisitedTiles;
            Bot.TryFindNodePathToTargetMaxVisitedTiles = originalTryFindNodePathToTargetMaxVisitedTiles;
            Bot.UpdatePathToNodeMaxVisitedTiles = originalUpdatePathToNodeMaxVisitedTiles;
            Bot.UpdatePathToGridCoordsMaxVisitedTiles = originalUpdatePathToGridCoordsMaxVisitedTiles;
            Bot.TryFindNodePathToMasterSwordMaxVisitedTiles = originalTryFindNodePathToMasterSwordMaxVisitedTiles;
            Bot.MeasureNodeSkipPathLengthMaxVisitedTiles = originalMeasureNodeSkipPathLengthMaxVisitedTiles;
            Bot.TryShortcutToDirectDestinationPathMaxVisitedTiles = originalTryShortcutToDirectDestinationPathMaxVisitedTiles;
        }

        void SetBotMaxVisitedTiles(int maxVisitedTiles)
        {
            Bot.FindClosestNodeToCharacterMaxVisitedTiles = maxVisitedTiles;
            Bot.TryCreateDirectMoveBNToNearestChestMaxVisitedTiles = maxVisitedTiles;
            Bot.TryFindTilePathToPickupMaxVisitedTiles = maxVisitedTiles;
            Bot.TryFindTilePathToTargetMaxVisitedTiles = maxVisitedTiles;
            Bot.TryFindNodePathToTargetMaxVisitedTiles = maxVisitedTiles;
            Bot.UpdatePathToNodeMaxVisitedTiles = maxVisitedTiles;
            Bot.UpdatePathToGridCoordsMaxVisitedTiles = maxVisitedTiles;
            Bot.TryFindNodePathToMasterSwordMaxVisitedTiles = maxVisitedTiles;
            Bot.MeasureNodeSkipPathLengthMaxVisitedTiles = maxVisitedTiles;
            Bot.TryShortcutToDirectDestinationPathMaxVisitedTiles = maxVisitedTiles;
        }
        #endregion

        // Circle zones are drawn as their circle, the rest as their rect. Yellow green for the spectated character's own and their allies', pinkish red for the rest
        void RenderBotDangerZones(Drawer drawer, WorldSection section)
        {
            Character? viewer = section.world.specCharacter;
            foreach (BotDangerZones.Zone zone in section.botDangerZones.GetPublished())
            {
                bool isAlly = viewer != null && zone.attacker != null && (zone.attacker == viewer || zone.attacker.IsAlliedWith(viewer));
                Color fill = isAlly ? Colors.DebugAllyDanger : Colors.DebugEnemyDanger;
                Color outline = isAlly ? Colors.DebugAllyDangerOutline : Colors.DebugEnemyDangerOutline;
                if (zone.radius > 0)
                {
                    IntPoint center = zone.rect.GetCenter();
                    drawer.DrawCircle(center.x, center.y, zone.radius, true, fill, 1, outline, zIndex: ZIndex.UIGlobal);
                }
                else
                {
                    // Melee threat boxes are always up, so just outlined to not hide everything else
                    drawer.DrawRect(zone.rect.x1, zone.rect.y1, zone.rect.x2, zone.rect.y2, zone.meleeThreatTier == 0, fill, 1, outline, ZIndex.UIGlobal);
                }
            }
        }

        void RenderBotHitZones(Drawer drawer, WorldSection section)
        {
            Character? character = section.world.specCharacter;
            if (character == null || !character.IsBotOrTakeover() || character.section != section)
            {
                return;
            }

            character.bot.inventoryManager.FillUsableWeapons(botHitZoneWeaponSlots);
            if (botHitZoneWeaponSlots.Count == 0)
            {
                return;
            }

            FdPoint origin = character.pos;
            Span<IntPoint> corners = stackalloc IntPoint[4];
            foreach (BotHitZone zone in botHitZoneWeaponSlots[0].weapon.GetZones(character).zones)
            {
                zone.GetCorners(corners);
                for (int i = 0; i < 4; i++)
                {
                    IntPoint from = corners[i];
                    IntPoint to = corners[(i + 1) % 4];
                    drawer.DrawLine(origin.x.floatVal + from.x, origin.y.floatVal + from.y, origin.x.floatVal + to.x, origin.y.floatVal + to.y, Color.Yellow, 1, ZIndex.UIGlobal);
                }
            }
        }

        private void RenderNavMesh(Drawer drawer, WorldSection section)
        {
            List<NavMeshNode> navMeshNodes = section.world.navMesh.nodes
                .Where(node => node.mapSection == section)
                .ToList();
            Dictionary<NavMeshNode, int> nodeToId = [];

            for (int i = 0; i < navMeshNodes.Count; i++)
            {
                nodeToId[navMeshNodes[i]] = i;
            }

            foreach (NavMeshNode node in navMeshNodes)
            {
                Point start = GetNavMeshNodeAnchor(node);

                foreach (NavMeshNode neighbor in node.neighbors)
                {
                    if (!nodeToId.TryGetValue(neighbor, out int neighborId)) continue;

                    bool isOneWay = !neighbor.neighbors.Contains(node);
                    if (!isOneWay && nodeToId[node] > neighborId) continue;

                    Point end = GetNavMeshNodeAnchor(neighbor);
                    Color color = GetNavMeshConnectionColor(node, neighbor);
                    DrawNavMeshLine(drawer, start, end, color);
                    if (isOneWay)
                    {
                        DrawNavMeshArrowHead(drawer, start, end, color);
                    }
                }
            }

            foreach (NavMeshNode node in navMeshNodes)
            {
                Point center = GetNavMeshNodeCenter(node);
                Point anchor = GetNavMeshNodeAnchor(node);
                Color color = GetNavMeshNodeColor(node);

                drawer.DrawCircle(center.x, center.y, 6, false, color, 1, zIndex: ZIndex.UIGlobal);
                drawer.DrawCircle(anchor.x, anchor.y, 3, true, color, zIndex: ZIndex.UIGlobal);
            }
        }

        private static void DrawNavMeshLine(Drawer drawer, Point start, Point end, Color color)
        {
            if (start.x == end.x && start.y == end.y) return;

            drawer.DrawLine(start.x, start.y, end.x, end.y, color, 2, ZIndex.UIGlobal);
        }

        private static Color GetNavMeshNodeColor(NavMeshNode node)
        {
            return node.type == NavMeshNodeType.Default ? Colors.DebugYellow : Colors.DebugOrange;
        }

        private static Color GetNavMeshConnectionColor(NavMeshNode node1, NavMeshNode node2)
        {
            return node1.type == NavMeshNodeType.Default && node2.type == NavMeshNodeType.Default
                ? Colors.DebugYellow
                : Colors.DebugOrange;
        }

        private static void DrawNavMeshArrowHead(Drawer drawer, Point start, Point end, Color color)
        {
            double angle = Math.Atan2(end.y - start.y, end.x - start.x);
            double arrowAngle = Math.PI / 6;
            float arrowLength = 10;

            DrawNavMeshArrowHeadLine(drawer, end, angle + Math.PI - arrowAngle, arrowLength, color);
            DrawNavMeshArrowHeadLine(drawer, end, angle + Math.PI + arrowAngle, arrowLength, color);
        }

        private static void DrawNavMeshArrowHeadLine(Drawer drawer, Point end, double angle, float arrowLength, Color color)
        {
            Point arrowEnd = end.AddXY((float)Math.Cos(angle) * arrowLength, (float)Math.Sin(angle) * arrowLength);
            DrawNavMeshLine(drawer, end, arrowEnd, color);
        }

        private static Point GetNavMeshNodeCenter(NavMeshNode node)
        {
            return node.coords.ToFloatPoint();
        }

        private static Point GetNavMeshNodeAnchor(NavMeshNode node)
        {
            return node.coords.ToNavMeshNodeFdPoint().ToFloatPoint();
        }

        private void RenderBotGridCoordsPath(Drawer drawer, WorldSection section)
        {
            foreach (Character character in section.world.characters)
            {
                if (character.section != section) continue;

                GridCoordsPathData? pathData = character.bot.behaviorNode?.GetCurrentPathData();
                if (pathData == null) continue;
                if (pathData.sectionName != section.name) continue;

                foreach (GridCoords coords in pathData.path)
                {
                    drawer.DrawRectWH(coords.j * 8, coords.i * 8, 8, 8, true, Colors.DebugPurple, 0, zIndex: ZIndex.UIGlobal);
                }
            }
        }

        public bool TryConsumeNextChestItemType(out ItemType itemType)
        {
            if (nextChestItemType == null)
            {
                itemType = default;
                return false;
            }

            itemType = nextChestItemType.Value;
            nextChestItemType = null;
            return true;
        }
    }
}
