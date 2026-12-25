namespace Royale2D
{
    // End-to-end scenarios for bots rushing crystal drops (CrystalBN). See TestScenarioRunner for how to run them. Each scenario announces
    // one crystal near the takeover bot, which gets recruited as its closest rusher. The one CPU stays frozen and parked far away
    public class BotCrystalTestScenarios : TestScenarioSuite
    {
        const int DefaultTimeoutSeconds = 30;
        const string CpuParkSpot = "251,25,main";

        public override string name => "botcrystal";

        public override List<Func<TestScenario>> GetScenarios() =>
        [
            TestRushesIncomingCrystal,
            TestActivatesLandedCrystal,
        ];

        public override void ConfigureMatch(Debug debug)
        {
            debug.quickStartType = QuickStartType.Offline;
            debug.cpuCount = 1;
            debug.autoBotTakeover = false;
            debug.botUpdatesDisabled = false;
            debug.freezeStorm = true;
            // Pathfinding runs synchronously, so a path takes the same number of world frames at any frame rate, i.e. while auto run fast forwards
            debug.singleThreadedPathfinding = true;
            debug.forceBehaviorNode = ForceBehaviorNode.CrystalRush;
            debug.SetQuickStartFromCsv(Debug.DebugSpot.OpenArea);
        }

        public override void ResetWorld(TestScenarioContext ctx)
        {
            ctx.debug.forcedBotHeldInputs.Clear();
            ctx.DestroyFieldItems();
            if (ctx.world.crystalDropSpawner is CrystalDropSpawner spawner)
            {
                foreach (CrystalDropSite site in spawner.sites)
                {
                    site.crystal?.DestroySelf();
                }
                spawner.sites.Clear();
            }
            ctx.world.botCrystalMemory.Clear();
            if (ctx.GetOtherLivingCharacters().FirstOrDefault() is not Character cpu) return;
            ctx.ResetCharacter(cpu);
            ctx.Teleport(cpu, CpuParkSpot);
            ctx.debug.forcedBotHeldInputs[cpu] = [];
        }

        // Expect: heads for the landing spot while the crystal is still incoming, waits for it to drop, and breaks it open
        public TestScenario TestRushesIncomingCrystal()
        {
            return CrystalScenario(offsetX: 120, offsetY: 40, framesUntilDrop: 5 * 60);
        }

        // Expect: walks up to a crystal that's already down and breaks it open
        public TestScenario TestActivatesLandedCrystal()
        {
            return CrystalScenario(offsetX: -80, offsetY: 24, framesUntilDrop: 1);
        }

        TestScenario CrystalScenario(int offsetX, int offsetY, int framesUntilDrop)
        {
            CrystalDropSite? site = null;
            bool broke = false;
            return new TestScenario(
                setup: ctx =>
                {
                    broke = false;
                    Character character = ctx.mainCharacter;
                    ctx.Teleport(character, Debug.DebugSpot.OpenArea);
                    ctx.ResetCharacter(character);
                    ctx.SetInventory(character, [ItemType.sword1]);
                    site = ctx.world.crystalDropSpawner!.AddSite(character.section, character.pos.AddXY(offsetX, offsetY), framesUntilDrop);
                },
                check: ctx =>
                {
                    Character character = ctx.mainCharacter;
                    if (!character.IsAlive()) return TestScenarioStatus.Fail("Died");
                    broke |= character.charState is CrystalBreakState;
                    if (site!.isGone) return broke ? TestScenarioStatus.Pass : TestScenarioStatus.Fail("Crystal burst, but not by the bot");
                    if (!ctx.timedOut) return TestScenarioStatus.Pending;
                    return TestScenarioStatus.Fail(broke ? "Started breaking it, but it never burst" : site.isIncoming ? "Crystal never dropped" : "Never activated the crystal");
                },
                timeoutSeconds: DefaultTimeoutSeconds);
        }
    }
}
