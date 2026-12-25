namespace Royale2D
{
    // Debug setups for a specific feature or area that are worth keeping around to revisit, but too narrow to be templates.
    // Sits between AdHocDebugScenarios.cs (throwaway, changed constantly) and TemplateDebugScenarios.cs (broad, rarely changed)
    // These can be "promoted" into actual TestScenarios run by the TestRunner if they regress often
    public partial class Debug
    {
        // Offline 1v1 against a frozen bot spawned on top of you, where every hit is fatal. Good for death, kill and match-end flows,
        // i.e. same-frame death tiebreaks: a bomb blast catching you both is a tie your self-inflicted death should lose.
        // Numpad 8/5/4/6 walks the bot. Set botUpdatesDisabled = false afterwards to let it fight back
        public void SpecificTestOneShotDuel()
        {
            TemplateTestWithFrozenBot(DebugSpot.OpenArea);
            oneShotKill = true;
            debugItems = [ItemType.bombs, ItemType.sword1, ItemType.bow, ItemType.firerod, ItemType.pegasusBoots];
        }

        // Quickest path to the end of a match: offline vs frozen bots, all dropped straight onto the map with one-hit kills.
        // Kill the bots to check the victory screen, or use 2+ bots and die to check placement, spectating and leaving
        public void SpecificTestMatchEnd(int botCount)
        {
            quickStartType = QuickStartType.Offline;
            botUpdatesDisabled = true;
            cpuCount = botCount;
            oneShotKill = true;
            debugItems = [ItemType.sword1, ItemType.bow, ItemType.bombs, ItemType.firerod];
            startArrows = 20;
            SetQuickStartFromCsv(DebugSpot.OpenArea);
        }

        // Dialog corner cases (i.e. getting hit, bunnified, or interrupted mid-dialog, two characters talking to the same NPC).
        // Spawns at the bottle salesman with a frozen bot, which the numpad drives: 8/5/4/6 walk, 7 action (talk),
        // 9 sword, 1 use item, 0 drop item, 2/3 cycle item left/right. DebugSpot.FortuneTeller is another dialog NPC worth trying
        public void SpecificTestDialog()
        {
            TemplateTestWithFrozenBot(DebugSpot.BottleSalesman);
            debugItems = [ItemType.sword1, ItemType.bombs, ItemType.powder, ItemType.bow, ItemType.firerod];
        }

        // A crowded online match: two windows plus 28 bots, everyone with a sword, all dropped together in the open. Good for stress testing
        // netcode, bot input syncing and performance with lots of characters fighting on screen at once
        public void SpecificTestOnlineCrowdedMatch()
        {
            TemplateTestOnline(2, 28, true, false);
            SetQuickStartFromCsv(DebugSpot.OpenArea);
            debugItems = [ItemType.sword1];
        }

        // A crowded offline brawl: you plus the max bots (100 characters), all dropped together in the open with swords and shields and the
        // storm frozen. Good for stress testing collision, melee clash/block and bot performance with lots of characters in sword range at once
        public void SpecificTestOfflineCrowdedFight(int aCpuCount)
        {
            quickStartType = QuickStartType.Offline;
            cpuCount = aCpuCount;
            forceSmartBots = true;
            freezeStorm = true;
            SetQuickStartFromCsv(DebugSpot.OpenArea);
            debugItems = [ItemType.sword1, ItemType.shield1];
        }

        // Storm shrinking, solo offline. The storm starts on a late phase's circle around you and shrinks on late game timings a few seconds in,
        // down to nothing, after which it stops. Hold ~ to speed up its timer
        public void SpecificTestStormShrink()
        {
            SetQuickStartFromCsv(DebugSpot.OpenArea);
            debugStorm = true;
        }

        // Master sword upgrading and its minimap icon. Spawns at the pedestal with 10 idle bots and one-hit kills: pull the sword, then
        // kill bots with it (level 2 at 2 kills, level 3 at 6 with 11 players). Toss it around, or into water/pits, to check the icon flashes on the ground and disappears when lost
        public void SpecificTestMasterSwordUpgrade()
        {
            quickStartType = QuickStartType.Offline;
            cpuCount = 10;
            botUpdatesDisabled = true;
            freezeStorm = true;
            oneShotKill = true;
            SetQuickStartFromCsv(DebugSpot.MasterSword);
        }
    }
}
