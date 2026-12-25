namespace Royale2D
{
    // End-to-end scenarios for bots pathing through deep water with flippers. See TestScenarioRunner for how to run them.
    // The takeover bot is forced to move to a spot, so these test the nav mesh's water links and swimming, not deciding to go there.
    // Needs the light world exported with its water nav nodes
    public class BotSwimTestScenarios : TestScenarioSuite
    {
        const int DefaultTimeoutSeconds = 45;
        // A node is 2x2 tiles and paths end at its center, so arriving is anywhere this close to the target
        const int ArriveRadius = 16;

        public override string name => "botswim";

        public override List<Func<TestScenario>> GetScenarios() =>
        [
            TestSwimsToFarShore,
            TestTakesWhirlpool,
        ];

        public override void ConfigureMatch(Debug debug)
        {
            debug.quickStartType = QuickStartType.Offline;
            debug.cpuCount = 0;
            debug.autoBotTakeover = false;
            debug.botUpdatesDisabled = false;
            debug.freezeStorm = true;
            // Pathfinding runs synchronously, so a path takes the same number of world frames at any frame rate, i.e. while auto run fast forwards
            debug.singleThreadedPathfinding = true;
            debug.forceBehaviorNode = ForceBehaviorNode.MoveTo;
            debug.SetQuickStartFromCsv("397,371,main");
        }

        // Expect: with flippers, makes it from the shore to the far spot, swimming the stretch of water between them
        public TestScenario TestSwimsToFarShore()
        {
            return SwimScenario("397,371,main", "447,415,main", [ItemType.flippers]);
        }

        // Expect: from the middle of Lake Hylia, takes the whirlpool there to the pond it comes out of, and climbs out onto the pond's shore.
        // Needs the whirlpool nav nodes (agn1 and agn2) exported
        public TestScenario TestTakesWhirlpool()
        {
            return SwimScenario("470,398,main", "101,476,main", [ItemType.flippers], viaWhirlpool: true);
        }

        // Passes on arriving only after swimming, so a route that walks around doesn't count
        TestScenario SwimScenario(string startSpot, string targetSpot, List<ItemType?> items, bool viaWhirlpool = false)
        {
            bool swam = false;
            bool tookWhirlpool = false;
            Debug.ParseDebugSpot(targetSpot, out string targetSectionName, out IntPoint targetPos);
            return new TestScenario(
                setup: ctx =>
                {
                    Character character = ctx.mainCharacter;
                    ctx.Teleport(character, startSpot);
                    ctx.ResetCharacter(character);
                    ctx.SetInventory(character, items);
                    // Reset leaves it idle, and pathing only treats water as open once already swimming
                    if (viaWhirlpool) character.ChangeState(new SwimState(character, splash: false));
                    ctx.debug.forceMoveToTarget = new ForceMoveToTarget(targetSpot);
                    swam = false;
                    tookWhirlpool = false;
                },
                check: ctx =>
                {
                    Character character = ctx.mainCharacter;
                    if (!character.IsAlive()) return TestScenarioStatus.Fail("Died");
                    swam |= character.charState is SwimState;
                    tookWhirlpool |= character.charState is WhirlpoolState;

                    bool arrived = character.section.name == targetSectionName
                        && character.pos.DistanceTo(targetPos.ToFdPoint()) <= ArriveRadius;
                    if (arrived && viaWhirlpool && !tookWhirlpool) return TestScenarioStatus.Fail("Arrived without taking the whirlpool");
                    if (arrived) return swam ? TestScenarioStatus.Pass : TestScenarioStatus.Fail("Arrived without swimming, so the route isn't testing water links");

                    string where = $"{character.pos.y.intVal / 8},{character.pos.x.intVal / 8},{character.section.name}";
                    return ctx.timedOut ? TestScenarioStatus.Fail($"Didn't reach {targetSpot}, ended at {where}, swam: {swam}") : TestScenarioStatus.Pending;
                },
                timeoutSeconds: DefaultTimeoutSeconds);
        }
    }
}
