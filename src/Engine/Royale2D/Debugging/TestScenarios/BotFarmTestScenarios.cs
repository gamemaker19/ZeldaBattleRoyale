namespace Royale2D
{
    // End-to-end scenarios for bots farming tile clumps for drops (FarmBN). See TestScenarioRunner for how to run them.
    // A clump is placed a few tiles from the takeover bot in the open desert, and every drop is forced, so one harvest is enough
    public class BotFarmTestScenarios : TestScenarioSuite
    {
        const int DefaultTimeoutSeconds = 15;
        const int StartHealth = 4;
        static readonly IntPoint ClumpOffset = new(4, 0);

        public override string name => "botfarm";

        public override List<Func<TestScenario>> GetScenarios() =>
        [
            TestCutsBushForHeart,
            TestLiftsBushForHeart,
            TestCutsGrassForArrows,
            TestDigsForArrows,
            TestDigsUpDigSpot,
            TestDigsUpDigSpotFromOtherSide,
            TestGivesUpOnUnreachableDigSpot,
        ];

        // Light world plain grass, which the shovel can dig. The open desert can't be dug, so the dig scenarios lay a patch of it around the bot
        const int DiggableGrassTileId = 3245;
        const int GrassPatchRadius = 10;
        readonly List<GridCoords> placedDigSpots = [];

        public override void ConfigureMatch(Debug debug)
        {
            debug.quickStartType = QuickStartType.Offline;
            debug.cpuCount = 0;
            debug.autoBotTakeover = false;
            debug.botUpdatesDisabled = false;
            debug.freezeStorm = true;
            // Pathfinding runs synchronously, so a path takes the same number of world frames at any frame rate, i.e. while auto run fast forwards
            debug.singleThreadedPathfinding = true;
            debug.SetQuickStartFromCsv(Debug.DebugSpot.OpenArea);
        }

        // Expect: walks up to the bush, cuts it and picks up the heart
        public TestScenario TestCutsBushForHeart()
        {
            return FarmScenario("Bush", [ItemType.sword1], PickupType.heart, lowOnArrows: false, ctx => ctx.mainCharacter.health.value > StartHealth);
        }

        // Expect: with no sword, lifts the bush instead
        public TestScenario TestLiftsBushForHeart()
        {
            return FarmScenario("Bush", [], PickupType.heart, lowOnArrows: false, ctx => ctx.mainCharacter.health.value > StartHealth);
        }

        // Expect: at full health but out of arrows with a bow, cuts the grass and picks up the arrows
        public TestScenario TestCutsGrassForArrows()
        {
            return FarmScenario("Grass", [ItemType.sword1, ItemType.bow], PickupType.arrows, lowOnArrows: true, ctx => ctx.mainCharacter.arrows.value > 0);
        }

        // Expect: out of arrows with a bow and a shovel, and nothing to break nearby, digs the grass and picks up the arrows. Out of arrows
        // rather than low on health, which would send it to a fairy fountain instead
        public TestScenario TestDigsForArrows()
        {
            return DigScenario(farmArrows: true, place: (ctx, i, j) => { }, isDone: ctx => ctx.mainCharacter.arrows.value > 0);
        }

        // Expect: walks to the dig spot a few tiles away and digs it up
        public TestScenario TestDigsUpDigSpot()
        {
            GridCoords spot = default;
            return DigScenario(farmArrows: false, place: (ctx, i, j) => spot = PlaceDigSpot(ctx, i, j + 6), isDone: ctx => !ctx.mainCharacter.section.digSpots.Contains(spot));
        }

        // Expect: with rocks walling off the spot's left side, stands on its right and digs it facing left. Starts below the right side, so
        // it walks up to it facing up, which digs to the right, and has to turn first
        public TestScenario TestDigsUpDigSpotFromOtherSide()
        {
            GridCoords spot = default;
            return DigScenario(farmArrows: false, place: (ctx, i, j) =>
            {
                spot = PlaceDigSpot(ctx, i - 8, j + 1);
                ctx.PlaceTileClump(ctx.mainCharacter.section, "RockGraySmall", spot.i - 1, spot.j - 2);
                ctx.PlaceTileClump(ctx.mainCharacter.section, "RockGraySmall", spot.i + 1, spot.j - 2);
            }, isDone: ctx => !ctx.mainCharacter.section.digSpots.Contains(spot));
        }

        // Expect: the closer spot is walled in by rocks it can't lift, so it gives up on that one and digs up the further one
        public TestScenario TestGivesUpOnUnreachableDigSpot()
        {
            GridCoords enclosed = default;
            GridCoords open = default;
            return DigScenario(farmArrows: false, place: (ctx, i, j) =>
            {
                enclosed = PlaceDigSpot(ctx, i, j + 5);
                open = PlaceDigSpot(ctx, i - 4, j + 13);
                // A ring of rocks around the spot and the spots beside it to stand on
                WorldSection section = ctx.mainCharacter.section;
                for (int rj = enclosed.j - 3; rj <= enclosed.j + 3; rj += 2)
                {
                    ctx.PlaceTileClump(section, "RockGraySmall", enclosed.i - 3, rj);
                    ctx.PlaceTileClump(section, "RockGraySmall", enclosed.i + 2, rj);
                }
                for (int ri = enclosed.i - 1; ri <= enclosed.i + 1; ri += 2)
                {
                    ctx.PlaceTileClump(section, "RockGraySmall", ri, enclosed.j - 3);
                    ctx.PlaceTileClump(section, "RockGraySmall", ri, enclosed.j + 3);
                }
            }, isDone: ctx => !ctx.mainCharacter.section.digSpots.Contains(open), failIf: ctx => !ctx.mainCharacter.section.digSpots.Contains(enclosed) ? "Dug up the walled in spot" : null);
        }

        // Top left coords of the dig block containing i, j
        GridCoords PlaceDigSpot(TestScenarioContext ctx, int i, int j)
        {
            GridCoords spot = new(i / ShovelState.DigBlockTiles * ShovelState.DigBlockTiles, j / ShovelState.DigBlockTiles * ShovelState.DigBlockTiles);
            ctx.mainCharacter.section.digSpots.Add(spot);
            placedDigSpots.Add(spot);
            return spot;
        }

        TestScenario DigScenario(bool farmArrows, Action<TestScenarioContext, int, int> place, Func<TestScenarioContext, bool> isDone, Func<TestScenarioContext, string?>? failIf = null)
        {
            return new TestScenario(
                setup: ctx =>
                {
                    Character character = ctx.mainCharacter;
                    ctx.Teleport(character, Debug.DebugSpot.OpenArea);
                    // After the teleport, since the last scenario can end in another section
                    WorldSection section = character.section;
                    foreach (GridCoords spot in placedDigSpots) section.digSpots.Remove(spot);
                    placedDigSpots.Clear();
                    ctx.DestroyFieldItems();

                    ctx.ResetCharacter(character);
                    ctx.SetInventory(character, farmArrows ? [ItemType.shovel, ItemType.bow] : [ItemType.shovel]);
                    ctx.debug.forcePickupType = farmArrows ? PickupType.arrows : null;
                    character.health.value = character.health.maxValue;
                    if (farmArrows) character.arrows.value = 0;

                    int i = character.pos.y.intVal / 8;
                    int j = character.pos.x.intVal / 8;
                    for (int pi = i - GrassPatchRadius; pi <= i + GrassPatchRadius; pi++)
                    {
                        for (int pj = j - GrassPatchRadius; pj <= j + (2 * GrassPatchRadius); pj++)
                        {
                            ctx.PlaceTile(section, DiggableGrassTileId, pi, pj);
                        }
                    }
                    place(ctx, i, j);
                },
                check: ctx =>
                {
                    if (!ctx.mainCharacter.IsAlive()) return TestScenarioStatus.Fail("Died");
                    if (failIf?.Invoke(ctx) is string reason) return TestScenarioStatus.Fail(reason);
                    if (isDone(ctx)) return TestScenarioStatus.Pass;
                    return ctx.timedOut
                        ? TestScenarioStatus.Fail($"Didn't finish digging, ended at {ctx.mainCharacter.GetGridCoords()} in {ctx.mainCharacter.charState.GetType().Name}, health {ctx.mainCharacter.health.value}/{ctx.mainCharacter.health.maxValue}")
                        : TestScenarioStatus.Pending;
                },
                timeoutSeconds: DefaultTimeoutSeconds);
        }

        TestScenario FarmScenario(string clumpName, List<ItemType?> items, PickupType forcedPickupType, bool lowOnArrows, Func<TestScenarioContext, bool> isDone)
        {
            return new TestScenario(
                setup: ctx =>
                {
                    Character character = ctx.mainCharacter;
                    ctx.Teleport(character, Debug.DebugSpot.OpenArea);
                    ctx.ResetCharacter(character);
                    ctx.SetInventory(character, items);
                    ctx.debug.forcePickupType = forcedPickupType;
                    if (lowOnArrows)
                    {
                        character.health.value = character.health.maxValue;
                        character.arrows.value = 0;
                    }
                    else
                    {
                        character.health.value = StartHealth;
                    }

                    int i = character.pos.y.intVal / 8;
                    int j = character.pos.x.intVal / 8;
                    ctx.PlaceTileClump(character.section, clumpName, i + ClumpOffset.y, j + ClumpOffset.x);
                },
                check: ctx =>
                {
                    if (!ctx.mainCharacter.IsAlive()) return TestScenarioStatus.Fail("Died");
                    if (isDone(ctx)) return TestScenarioStatus.Pass;
                    return ctx.timedOut
                        ? TestScenarioStatus.Fail($"No drop collected, health {ctx.mainCharacter.health.value}/{ctx.mainCharacter.health.maxValue}, arrows {ctx.mainCharacter.arrows.value}")
                        : TestScenarioStatus.Pending;
                },
                timeoutSeconds: DefaultTimeoutSeconds);
        }
    }
}
