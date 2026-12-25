namespace Royale2D
{
    // End-to-end scenarios for bots dashing through rock piles on their way somewhere (PegasusBootsReflex). See TestScenarioRunner for how
    // to run them. The takeover bot is forced to move to a spot only reachable through a rock pile, with the pegasus boots. Runs in the
    // dark world, which has rock piles a path turns at and ones right beside chests, so the bot also needs a moon pearl
    public class BotRockPileTestScenarios : TestScenarioSuite
    {
        const int DefaultTimeoutSeconds = 30;
        // A node is 2x2 tiles and paths end at its center, so arriving is anywhere this close to the target
        const int ArriveRadius = 16;

        public override string name => "botrockpile";

        public override List<Func<TestScenario>> GetScenarios() =>
        [
            TestDashesThroughRockPileToChest,
            TestDashesThroughTwoRockPilesBesideChests,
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
            debug.quickStartMapName = "darkworld";
            debug.SetQuickStartFromCsv("167,81,main");
        }

        // Expect: dashes the rock pile in front of a chest open and stops where it stood
        public TestScenario TestDashesThroughRockPileToChest()
        {
            return RockPileScenario("167,81,main", "160,81,main", new GridCoords(160, 80));
        }

        // Expect: dashes through one rock pile its path turns diagonally into, then another with a chest right beside the way in
        public TestScenario TestDashesThroughTwoRockPilesBesideChests()
        {
            return RockPileScenario("150,476,main", "168,470,main", new GridCoords(168, 468));
        }

        TestScenario RockPileScenario(string startSpot, string targetSpot, GridCoords rockPileTopLeft)
        {
            bool dashed = false;
            WorldSection? startSection = null;
            Debug.ParseDebugSpot(targetSpot, out string targetSectionName, out IntPoint targetPos);
            return new TestScenario(
                setup: ctx =>
                {
                    Character character = ctx.mainCharacter;
                    ctx.Teleport(character, startSpot);
                    ctx.ResetCharacter(character);
                    ctx.SetInventory(character, [ItemType.pegasusBoots, ItemType.moonPearl]);
                    startSection = character.section;
                    // Already there on the map, but an earlier run of the scenario leaves it broken
                    ctx.PlaceTileClump(startSection, "RockPile", rockPileTopLeft.i, rockPileTopLeft.j);
                    ctx.debug.forceMoveToTarget = new ForceMoveToTarget(targetSpot);
                    dashed = false;
                },
                check: ctx =>
                {
                    Character character = ctx.mainCharacter;
                    if (!character.IsAlive()) return TestScenarioStatus.Fail("Died");
                    dashed |= character.charState is DashState;
                    bool broken = startSection!.baseLayer.GetTileInstance(rockPileTopLeft.i, rockPileTopLeft.j)?.GetTileClumpInstanceFromTag(TileClumpTags.RockPile) == null;

                    bool arrived = character.section.name == targetSectionName
                        && character.pos.DistanceTo(targetPos.ToFdPoint()) <= ArriveRadius;
                    if (arrived && dashed && broken) return TestScenarioStatus.Pass;

                    string where = $"{character.pos.y.intVal / 8},{character.pos.x.intVal / 8},{character.section.name}";
                    return ctx.timedOut ? TestScenarioStatus.Fail($"Didn't reach {targetSpot} through the rock pile, ended at {where}, dashed: {dashed}, rock pile broken: {broken}, state: {character.charState.GetType().Name}") : TestScenarioStatus.Pending;
                },
                timeoutSeconds: DefaultTimeoutSeconds);
        }
    }
}
