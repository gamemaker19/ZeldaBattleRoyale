using Shared;

namespace Royale2D
{
    // Humans change this very frequently when they move onto the next thing to test. AI agents write to AdHocDebugTemp.cs instead,
    // which replaces RunDebugScenario while it exists.
    // It's designed to be freeform, custom, ad-hoc code to quickly jump into any highly custom/specific scenario you can dream of.
    public partial class Debug
    {
        void RunDebugScenario()
        {
            // Leave uncommented if you don't want to quick-start. Comment it out if you do.
            ignoreDebugInDebug = true;

            disableMusic = false;
            disableSkins = false;

            debugWorldHotkeys = true;
            pauseOnReplayDesyncReached = true;
            botDebugTextMode = BotDebugTextMode.None;

            AdHocTestOffline();
            //AdHocTestReplay();
            //AdHocTestOfflineBots();
            //AdHocTestOnline();
            //AdHocTestScenario();
            //AdHocMatchTest();
            //AdHocBotStuck();
        }

        // DebugSpot.YourHouse
        public void AdHocTestOffline()
        {
            quickStartTraining = true;
            quickStartType = QuickStartType.Offline;
            showBotSelectedItem = true;
            //forceCameraZoom = 1.5f;
            //forceWidescreen = true;

            SetQuickStartFromCsv(DebugSpot.YourHouse);

            //disableRoll = true;
            debugItems = [ItemType.sword1, ItemType.shield1];
            unkillable = true;
            startRupees = 220;
            cpuCount = 1;
            startArrows = 99;
            botUpdatesDisabled = true;
        }

        // Training on a gladiator map, where everyone starts with the default gladiator gear. Set Bot Behavior in the Training Menu
        public void AdHocTestTraining()
        {
            TemplateTestTraining("towertop");
        }

        public void AdHocTestOfflineBots()
        {
            //forceSmartBots = true;
            //skipBattleBus = true;
            //TemplateMidBotVisibility();
            TemplateTestOfflineWithBots(99);
        }

        // Host and one client waiting in the match lobby, without auto starting
        public void AdHocTestLobby()
        {
            TemplateTestOnline(6, 0, false, false);
        }

        public void AdHocTestOnline()
        {
            TemplateTestOnline(2, 0, true, false);
            //TemplateTestOnlineLag(SimulatedLag.Moderate);
            debugItems = [ItemType.sword1, ItemType.quake, ItemType.shield1];
            SetQuickStartFromCsv(DebugSpot.OpenArea);
        }

        // Drops into one test scenario in manual mode. Press F10 to start it, Home to reset, PageDown / PageUp to move between scenarios
        public void AdHocTestScenario()
        {
            TemplateRunTestScenarios(new BotCombatTestScenarios(), startScenarioName: nameof(BotCombatTestScenarios.TestNotStuckInCombat));
        }

        // Plays out one online match test in real time across its windows. Ad-hoc debug code goes after the template call
        public void AdHocMatchTest()
        {
            //TemplateRunMatchTest(nameof(OnlineMatchTests.TestTwoPlayerMatchEnds));
            //TemplateRunMatchTest(nameof(OnlineMatchTests.TestSlowConnectionMatchEnds));
            //TemplateRunMatchTest(nameof(OnlineMatchTests.TestDesyncDetected));
            //TemplateRunMatchTest(nameof(OnlineMatchTests.TestClientLeaves));
            //TemplateRunMatchTest(nameof(OnlineMatchTests.TestFourPlayerBandwidth));
        }

        public void AdHocTestReplay()
        {
        }
    }
}
