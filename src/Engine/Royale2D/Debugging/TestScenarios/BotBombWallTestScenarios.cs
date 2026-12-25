namespace Royale2D
{
    // End-to-end scenarios for bots bombing cracked walls open on their way somewhere (BombWallReflex). See TestScenarioRunner for how to
    // run them. The takeover bot is forced to move to a spot behind a cracked wall, holding only bombs
    public class BotBombWallTestScenarios : TestScenarioSuite
    {
        const int DefaultTimeoutSeconds = 60;
        // A node is 2x2 tiles and paths end at its center, so arriving is anywhere this close to the target
        const int ArriveRadius = 16;

        public override string name => "botbombwall";

        public override List<Func<TestScenario>> GetScenarios() =>
        [
            TestBombsWallWithoutGettingHurt,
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
            debug.SetQuickStartFromCsv("405,305,main");
        }

        // Expect: plants a bomb against the cracked wall in the way, gets clear of the blast, then goes through into the cave
        public TestScenario TestBombsWallWithoutGettingHurt()
        {
            return BombWallScenario("405,305,main", "16,15,cave/fairy_fountain1");
        }

        // Passes on arriving after planting a bomb, so a route that walks around the wall doesn't count. Fails on any damage, i.e. its own blast
        TestScenario BombWallScenario(string startSpot, string targetSpot)
        {
            bool plantedBomb = false;
            int startHealth = 0;
            Debug.ParseDebugSpot(targetSpot, out string targetSectionName, out IntPoint targetPos);
            return new TestScenario(
                setup: ctx =>
                {
                    Character character = ctx.mainCharacter;
                    ctx.Teleport(character, startSpot);
                    ctx.ResetCharacter(character);
                    ctx.SetInventory(character, [ItemType.bombs]);
                    character.health.value = character.health.maxValue;
                    startHealth = character.health.value;
                    ctx.debug.forceMoveToTarget = new ForceMoveToTarget(targetSpot);
                    plantedBomb = false;
                },
                check: ctx =>
                {
                    Character character = ctx.mainCharacter;
                    string where = $"{character.pos.y.intVal / 8},{character.pos.x.intVal / 8},{character.section.name}";
                    if (!character.IsAlive()) return TestScenarioStatus.Fail($"Died at {where}");
                    if (character.health.value < startHealth) return TestScenarioStatus.Fail($"Got hurt at {where}, planted a bomb: {plantedBomb}");
                    plantedBomb |= Bomb.HasUnexplodedBomb(character);

                    bool arrived = character.section.name == targetSectionName
                        && character.pos.DistanceTo(targetPos.ToFdPoint()) <= ArriveRadius;
                    if (arrived) return plantedBomb ? TestScenarioStatus.Pass : TestScenarioStatus.Fail("Arrived without planting a bomb, so the route isn't testing the wall");

                    return ctx.timedOut ? TestScenarioStatus.Fail($"Didn't reach {targetSpot}, ended at {where}, planted a bomb: {plantedBomb}") : TestScenarioStatus.Pending;
                },
                timeoutSeconds: DefaultTimeoutSeconds);
        }
    }
}
