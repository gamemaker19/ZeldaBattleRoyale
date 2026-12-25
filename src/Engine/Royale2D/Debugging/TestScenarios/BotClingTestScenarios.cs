namespace Royale2D
{
    // End-to-end scenarios for bots cut off from the next circle by terrain (a "great divide"). See TestScenarioRunner for how to run them.
    // The twilight sits on circle 4 around a spot across a one-way ledge line from the takeover bot, which is inside circle 4 but outside
    // circle 5. Every way around the ledges runs through the twilight for longer than the bot could survive, so it should cling to dry
    // ground until the shrink to circle 5 covers it, instead of dying on the detour.
    // The spots were picked for the light world's Default storm preset when this was written (circle 4 is 192px, circle 5 96px, with a 20s
    // wait and 20s shrink). If the preset's radii or timings change, the bot may no longer be between the two circles or cut off, and these
    // can fail or pass without testing anything. Same if the map's tiles around the spots change. The setup check catches some of it, not all
    public class BotClingTestScenarios : TestScenarioSuite
    {
        const string StormCenterSpot = "271,381,main";
        const string BotStartSpot = "270,361,main";
        // Just past circle 4's edge, a tile from dry ground on the bot's side of the ledges
        const string BotStartInStormSpot = "271,356,main";
        // The circle the twilight waits on (1-based, as the map editor's ssr script labels them). The bot is cut off from the next one
        const int StormCircle = 4;
        // A clinging bot dies once the shrink covers its spot, which can be a little before the shrink ends. Dying here is being one twilight hit away
        const int DeathLeewaySeconds = 8;
        const int TimeoutSeconds = 60;

        public override string name => "botcling";

        public override List<Func<TestScenario>> GetScenarios() =>
        [
            TestSmartBotClings,
            TestDumbBotClings,
            TestBotStepsOutOfStormToCling,
        ];

        public override void ConfigureMatch(Debug debug)
        {
            debug.quickStartType = QuickStartType.Offline;
            debug.cpuCount = 0;
            debug.autoBotTakeover = false;
            debug.botUpdatesDisabled = false;
            debug.forceMoonPearlMode = false;
            // Pathfinding runs synchronously, so a path takes the same number of world frames at any frame rate, i.e. while auto run fast forwards
            debug.singleThreadedPathfinding = true;
            debug.SetQuickStartFromCsv(BotStartSpot, "lightworld");
        }

        // Expect: a smart bot (MoveToStormCenterBN) clings instead of walking around the ledges
        public TestScenario TestSmartBotClings() => ClingScenario(isSmart: true);

        // Expect: a dumb bot (EvadeStormBN) clings instead of walking around the ledges
        public TestScenario TestDumbBotClings() => ClingScenario(isSmart: false);

        // Expect: a smart bot starting just inside the twilight steps back out to its side and clings, instead of taking the detour from there
        public TestScenario TestBotStepsOutOfStormToCling() => ClingScenario(isSmart: true, BotStartInStormSpot, startsInStorm: true);

        TestScenario ClingScenario(bool isSmart, string startSpot = BotStartSpot, bool startsInStorm = false)
        {
            return new TestScenario(
                setup: ctx =>
                {
                    Character character = ctx.mainCharacter;
                    ctx.Teleport(character, startSpot);
                    ctx.ResetCharacter(character);
                    ctx.SetInventory(character, []);
                    character.health.value = character.health.maxValue;
                    ctx.debug.forceDumbBots = !isSmart;

                    Storm storm = ctx.world.storm;
                    if (storm.isBattleBusPhase) storm.EndBattleBusPhase();
                    Debug.ParseDebugSpot(StormCenterSpot, out _, out IntPoint centerPos);
                    storm.CenterScheduleOn(centerPos.ToFdPoint());
                    // JumpToCircle takes the circle shrunk to, so this waits on StormCircle and then shrinks to the one after
                    storm.JumpToCircle(StormCircle + 1);
                },
                check: ctx =>
                {
                    Character character = ctx.mainCharacter;
                    Storm storm = ctx.world.storm;
                    string where = $"{character.pos.y.intVal / 8},{character.pos.x.intVal / 8},{character.section.name}";

                    if (ctx.elapsedFrames == 0)
                    {
                        if (storm.IsPosInStorm(character.pos, character.section) != startsInStorm) return TestScenarioStatus.Fail(startsInStorm ? "Setup: the bot starts out of the twilight" : "Setup: the bot starts in the twilight");
                        if (!storm.IsPosOutsideNextSafeZone(character.pos, character.section, 0)) return TestScenarioStatus.Fail("Setup: the bot starts inside the next circle");
                    }

                    bool shrinkDone = storm.stormPhase > StormCircle + 1;
                    // One twilight hit from dying counts as dead, so the main character survives for the next scenario's reset
                    if (character.health.value <= Damagers.damagers[DamagerType.storm].damage)
                    {
                        bool nearShrinkEnd = shrinkDone || (!storm.isStormWait && storm.stormTimeInFrames <= DeathLeewaySeconds * 60);
                        if (nearShrinkEnd) return TestScenarioStatus.Pass;
                        string timing = storm.isStormWait ? $"{storm.stormTimeInFrames / 60}s before the shrink" : $"{storm.stormTimeInFrames / 60}s before the shrink ended";
                        return TestScenarioStatus.Fail($"Died at {where}, {timing}");
                    }

                    if (shrinkDone) return TestScenarioStatus.Pass;
                    return ctx.timedOut ? TestScenarioStatus.Fail($"The shrink never finished, ended at {where}") : TestScenarioStatus.Pending;
                },
                timeoutSeconds: TimeoutSeconds);
        }
    }
}
