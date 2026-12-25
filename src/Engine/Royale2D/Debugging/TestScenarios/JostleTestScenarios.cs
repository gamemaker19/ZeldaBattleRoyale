namespace Royale2D
{
    // End-to-end scenarios for knocking items stuck in chests, rocks and walls loose by rolling or dashing into them (FieldItem.JostleStuckItems).
    // See TestScenarioRunner for how to run them. No bot AI runs: the takeover bot only holds forced inputs, and each scenario starts its own
    // roll, dash or walk at whatever is placed ahead of the character in the open desert. Each item's outcome is checked once every hop has landed
    public class JostleTestScenarios : TestScenarioSuite
    {
        const int TimeoutSeconds = 10;
        // After the bonk, for every hop to land
        const int SettleFrames = 60;
        // How long the walk scenarios push into what's ahead
        const int WalkFrames = 90;
        // Open ground between the character and what it runs into. A roll needs to get past the frames a wall just stops it in
        const int RollGap = 16;
        const int DashGap = 24;
        const int WallTileId = 3327;
        // Rows of wall past each side of what it backs, so the hop can't go around it
        const int WallOverhang = 2;
        // Far enough to the side of the bonk to be outside the area it jostles
        const int OffToTheSideTiles = 7;

        public override string name => "jostle";

        public override List<Func<TestScenario>> GetScenarios() =>
        [
            TestRollRightSmallChest,
            TestRollLeftSmallChest,
            TestRollUpSmallChest,
            TestRollDownSmallChest,
            TestRollRightBigChest,
            TestRollUpBigChest,
            TestDashRightSmallChest,
            TestDashDownBigChest,
            TestSmallRockBehindSmallChest,
            TestBigRockBehindSmallChest,
            TestBigRockBehindBigChest,
            TestWallBehindSmallChest,
            TestWallBehindBigChest,
            TestBushBehindSmallChest,
            TestItemInWall,
            TestTwoItemsInBigChest,
            TestItemPartlyInChest,
            TestChestOffToTheSide,
            TestWalkIntoChest,
            TestTwoSmallRocksBehindBigChest,
            TestWallBehindTwoSmallRocksBehindBigChest,
        ];

        public override void ConfigureMatch(Debug debug)
        {
            debug.quickStartType = QuickStartType.Offline;
            debug.cpuCount = 0;
            debug.autoBotTakeover = false;
            debug.freezeStorm = true;
            debug.SetQuickStartFromCsv(Debug.DebugSpot.OpenArea);
        }

        public override void ResetWorld(TestScenarioContext ctx)
        {
            ctx.DestroyFieldItems();
            ctx.debug.forcedBotHeldInputs.Clear();
        }

        // Expect: the item hops out the far side of the chest
        public TestScenario TestRollRightSmallChest() => ChestScenario(Direction.Right, Bonk.Roll, "ChestSmall");
        public TestScenario TestRollLeftSmallChest() => ChestScenario(Direction.Left, Bonk.Roll, "ChestSmall");
        public TestScenario TestRollUpSmallChest() => ChestScenario(Direction.Up, Bonk.Roll, "ChestSmall");
        public TestScenario TestRollDownSmallChest() => ChestScenario(Direction.Down, Bonk.Roll, "ChestSmall");
        public TestScenario TestRollRightBigChest() => ChestScenario(Direction.Right, Bonk.Roll, "ChestBig");
        public TestScenario TestRollUpBigChest() => ChestScenario(Direction.Up, Bonk.Roll, "ChestBig");
        public TestScenario TestDashRightSmallChest() => ChestScenario(Direction.Right, Bonk.Dash, "ChestSmall");
        public TestScenario TestDashDownBigChest() => ChestScenario(Direction.Down, Bonk.Dash, "ChestBig");

        // Expect: a normal hop would land in the rock, which needs a glove to lift, so it hops further to clear it
        public TestScenario TestSmallRockBehindSmallChest()
        {
            return JostleScenario(Direction.Left, Bonk.Roll, p =>
            {
                TileArea chest = p.PlaceAhead("ChestSmall");
                p.PlaceBehind(chest, "RockGraySmall");
                p.AddItem(chest.center, Outcome.Freed, 1, "item in chest");
            });
        }

        public TestScenario TestBigRockBehindSmallChest()
        {
            return JostleScenario(Direction.Down, Bonk.Roll, p =>
            {
                TileArea chest = p.PlaceAhead("ChestSmall");
                p.PlaceBehind(chest, "RockGrayBig");
                p.AddItem(chest.center, Outcome.Freed, 1, "item in chest");
            });
        }

        // Expect: clearing a big chest and a big rock takes a longer hop than the max, so the item hops back out toward the character instead
        public TestScenario TestBigRockBehindBigChest()
        {
            return JostleScenario(Direction.Right, Bonk.Roll, p =>
            {
                TileArea chest = p.PlaceAhead("ChestBig");
                p.PlaceBehind(chest, "RockGrayBig");
                p.AddItem(chest.center, Outcome.Freed, -1, "item in chest");
            });
        }

        // Expect: rolling up into the chest's front, the hop goes long enough to clear the two rocks lined up behind it
        public TestScenario TestTwoSmallRocksBehindBigChest()
        {
            return JostleScenario(Direction.Up, Bonk.Roll, p =>
            {
                TileArea chest = p.PlaceAhead("ChestBig");
                PlaceTwoSmallRocksBehind(p, chest);
                p.AddItem(chest.center, Outcome.Freed, 1, "item in chest");
            });
        }

        // Expect: every hop forward lands in the chest or rocks or bounces off the wall back into them, so the item hops back out toward the character
        public TestScenario TestWallBehindTwoSmallRocksBehindBigChest()
        {
            return JostleScenario(Direction.Up, Bonk.Roll, p =>
            {
                TileArea chest = p.PlaceAhead("ChestBig");
                TileArea rocks = PlaceTwoSmallRocksBehind(p, chest);
                p.PlaceWallBehind(rocks, 2);
                p.AddItem(chest.center, Outcome.Freed, -1, "item in chest");
            });
        }

        // Above a big chest, for scenarios that bump it from the front (below). Returns the area both rocks cover
        static TileArea PlaceTwoSmallRocksBehind(Placer p, TileArea chest)
        {
            TileArea rocks = new(chest.i - 2, chest.j, 2, 4);
            p.Place("RockGraySmall", rocks with { cols = 2 });
            p.Place("RockGraySmall", new TileArea(rocks.i, rocks.j + 2, 2, 2));
            return rocks;
        }

        // Expect: the hop bounces off the wall and lands back out the side the character hit
        public TestScenario TestWallBehindSmallChest()
        {
            return JostleScenario(Direction.Right, Bonk.Roll, p =>
            {
                TileArea chest = p.PlaceAhead("ChestSmall");
                p.PlaceWallBehind(chest, 2);
                p.AddItem(chest.center, Outcome.Freed, -1, "item in chest");
            });
        }

        public TestScenario TestWallBehindBigChest()
        {
            return JostleScenario(Direction.Down, Bonk.Roll, p =>
            {
                TileArea chest = p.PlaceAhead("ChestBig");
                p.PlaceWallBehind(chest, 2);
                p.AddItem(chest.center, Outcome.Freed, -1, "item in chest");
            });
        }

        // Expect: anyone can lift a bush, so a normal length hop lands in it
        public TestScenario TestBushBehindSmallChest()
        {
            return JostleScenario(Direction.Up, Bonk.Roll, p =>
            {
                TileArea chest = p.PlaceAhead("ChestSmall");
                p.PlaceBehind(chest, "Bush");
                p.AddItem(chest.center, Outcome.NormalHop, 1, "item in chest");
            });
        }

        // Expect: an item in a solid wall hops back out toward the character, since it can't go through
        public TestScenario TestItemInWall()
        {
            return JostleScenario(Direction.Left, Bonk.Roll, p =>
            {
                TileArea wall = p.PlaceWallAhead(3, 7);
                p.AddItem(wall.center, Outcome.Freed, -1, "item in wall");
            });
        }

        public TestScenario TestTwoItemsInBigChest()
        {
            return JostleScenario(Direction.Right, Bonk.Roll, p =>
            {
                TileArea chest = p.PlaceAhead("ChestBig");
                p.AddItem(chest.center.AddXY(0, -6), Outcome.Freed, 1, "upper item");
                p.AddItem(chest.center.AddXY(0, 6), Outcome.Freed, 1, "lower item");
            });
        }

        // Expect: an item only a quarter in the chest (over its top edge) is left alone. Alone in the chest, since resting items push apart from ones they overlap
        public TestScenario TestItemPartlyInChest()
        {
            return JostleScenario(Direction.Right, Bonk.Roll, p =>
            {
                TileArea chest = p.PlaceAhead("ChestSmall");
                IntRect chestRect = chest.pixelRect;
                p.AddItem(new IntPoint(chest.center.x, chestRect.y1 - (p.itemSize.y / 4)), Outcome.Untouched, 0, "item partly in chest");
            });
        }

        // Expect: only the chest that was hit gives up its item
        public TestScenario TestChestOffToTheSide()
        {
            return JostleScenario(Direction.Right, Bonk.Roll, p =>
            {
                TileArea chest = p.PlaceAhead("ChestSmall");
                TileArea otherChest = chest with { i = chest.i - OffToTheSideTiles };
                p.Place("ChestSmall", otherChest);
                p.AddItem(chest.center, Outcome.Freed, 1, "item in hit chest");
                p.AddItem(otherChest.center, Outcome.Untouched, 0, "item in other chest");
            });
        }

        // Expect: walking into a chest doesn't jostle
        public TestScenario TestWalkIntoChest()
        {
            return JostleScenario(Direction.Right, Bonk.Walk, p =>
            {
                TileArea chest = p.PlaceAhead("ChestSmall");
                p.AddItem(chest.center, Outcome.Untouched, 0, "item in chest");
            });
        }

        TestScenario ChestScenario(Direction dir, Bonk bonk, string chestName)
        {
            return JostleScenario(dir, bonk, p =>
            {
                TileArea chest = p.PlaceAhead(chestName);
                p.AddItem(chest.center, Outcome.Freed, 1, "item in chest");
            });
        }

        enum Bonk
        {
            Roll,
            Dash,
            // Pushes into what's ahead without rolling or dashing, so nothing should bonk
            Walk,
        }

        enum Outcome
        {
            // Moved (forward or back, by sign) and out of the walls
            Freed,
            // Moved forward exactly a normal hop, i.e. into something anyone can lift
            NormalHop,
            Untouched,
        }

        record Expectation(FieldItem item, FdPoint startPos, Outcome outcome, int sign, string label);

        TestScenario JostleScenario(Direction dir, Bonk bonk, Action<Placer> place)
        {
            List<Expectation> expectations = [];
            bool started = false;
            int? bonkFrame = null;
            return new TestScenario(
                setup: ctx =>
                {
                    Character character = ctx.mainCharacter;
                    ctx.Teleport(character, Debug.DebugSpot.OpenArea);
                    ctx.ResetCharacter(character);
                    ctx.SetInventory(character, bonk == Bonk.Dash ? [ItemType.pegasusBoots] : []);
                    character.directionComponent.Change(dir);
                    // The dash charge cancels the first frame Action isn't held, and inputs are read before the check starts it
                    ctx.debug.forcedBotHeldInputs[character] = bonk == Bonk.Dash ? [Control.Action] : [];
                    started = false;
                    bonkFrame = null;
                    place(new Placer(ctx, dir, bonk == Bonk.Dash ? DashGap : RollGap, expectations));
                },
                check: ctx =>
                {
                    Character character = ctx.mainCharacter;
                    if (!started)
                    {
                        started = true;
                        Start(ctx, character, dir, bonk);
                        return TestScenarioStatus.Pending;
                    }

                    if (bonkFrame == null)
                    {
                        bool bonked = character.charState is BonkState;
                        if (bonk == Bonk.Walk)
                        {
                            if (bonked) return TestScenarioStatus.Fail("Walking into it bonked");
                            if (ctx.elapsedFrames < WalkFrames) return TestScenarioStatus.Pending;
                        }
                        else if (!bonked)
                        {
                            if (character.charState is IdleState) return TestScenarioStatus.Fail($"The {bonk.ToString().ToLower()} ended without a bonk at {GetWhere(character)}");
                            return TestScenarioStatus.Pending;
                        }
                        bonkFrame = ctx.elapsedFrames;
                        ctx.debug.forcedBotHeldInputs[character] = [];
                    }

                    if (ctx.elapsedFrames - bonkFrame.Value < SettleFrames) return TestScenarioStatus.Pending;
                    List<string> failures = [];
                    foreach (Expectation expectation in expectations)
                    {
                        if (GetFailure(expectation, dir) is string failure) failures.Add(failure);
                    }
                    return TestScenarioStatus.FromFailures(failures);
                },
                timeoutSeconds: TimeoutSeconds);
        }

        static void Start(TestScenarioContext ctx, Character character, Direction dir, Bonk bonk)
        {
            switch (bonk)
            {
                case Bonk.Roll:
                    character.ChangeState(new RollState(character));
                    break;
                case Bonk.Dash:
                    character.ChangeState(new DashChargeState(character));
                    break;
                case Bonk.Walk:
                    ctx.debug.forcedBotHeldInputs[character] = [Control.FromDirection(dir)];
                    break;
            }
        }

        static string? GetFailure(Expectation expectation, Direction dir)
        {
            FieldItem item = expectation.item;
            string label = expectation.label;
            if (item.isDestroyed) return $"{label}: destroyed";

            IntPoint moved = item.pos.ToIntPoint() - expectation.startPos.ToIntPoint();
            bool didMove = moved.x != 0 || moved.y != 0;
            IntPoint dirVec = Helpers.DirToVec(dir);
            int along = (moved.x * dirVec.x) + (moved.y * dirVec.y);
            string where = GetWhere(item);

            if (expectation.outcome == Outcome.Untouched)
            {
                return didMove ? $"{label}: moved {moved.x},{moved.y} to {where}" : null;
            }

            if (!didMove) return $"{label}: not jostled, at {where}";
            if (item.isJostling) return $"{label}: still mid hop at {where}";
            if (Math.Sign(along) != expectation.sign) return $"{label}: hopped {along}px along the bonk, expected {(expectation.sign > 0 ? "forward" : "back")}, at {where}";

            if (expectation.outcome == Outcome.NormalHop)
            {
                return Math.Abs(along - FieldItem.JostleDist) <= 1 ? null : $"{label}: hopped {along}px, expected a normal {FieldItem.JostleDist}px hop, at {where}";
            }

            int overlapPercent = item.GetWallOverlapPercent();
            return overlapPercent < FieldItem.JostleMinOverlapPercent ? null : $"{label}: still {overlapPercent}% in walls at {where}";
        }

        static string GetWhere(Actor actor)
        {
            return $"{actor.pos.y.intVal / 8},{actor.pos.x.intVal / 8},{actor.section.name}";
        }

        // A block of tiles on the grid
        readonly record struct TileArea(int i, int j, int rows, int cols)
        {
            public IntRect pixelRect => new(j * 8, i * 8, (j + cols) * 8, (i + rows) * 8);
            public IntPoint center => pixelRect.GetCenter();
        }

        // Lays out a scenario relative to the character and the way it's about to go
        class Placer
        {
            readonly TestScenarioContext ctx;
            readonly Direction dir;
            readonly int gap;
            readonly List<Expectation> expectations;
            // Field items' pos isn't their collider's center, so items are placed by where their collider goes
            readonly IntPoint itemCenterOffset;
            public readonly IntPoint itemSize;

            WorldSection section => ctx.mainCharacter.section;
            bool isHorizontal => dir is Direction.Left or Direction.Right;

            public Placer(TestScenarioContext ctx, Direction dir, int gap, List<Expectation> expectations)
            {
                this.ctx = ctx;
                this.dir = dir;
                this.gap = gap;
                this.expectations = expectations;
                expectations.Clear();

                FieldItem probe = new(section, FdPoint.Zero, new InventoryItem(ItemType.bow), FdPoint.Zero, false);
                IntRect probeRect = probe.colliderComponent.GetWallColliderBoundingRect();
                itemCenterOffset = probeRect.GetCenter() - probe.pos.ToIntPoint();
                itemSize = new IntPoint(probeRect.w, probeRect.h);
                probe.DestroySelf();
            }

            public void AddItem(IntPoint colliderCenter, Outcome outcome, int sign, string label)
            {
                FieldItem item = new(section, (colliderCenter - itemCenterOffset).ToFdPoint(), new InventoryItem(ItemType.bow), FdPoint.Zero, false);
                expectations.Add(new Expectation(item, item.pos, outcome, sign, label));
            }

            public void Place(string clumpName, TileArea area)
            {
                ctx.PlaceTileClump(section, clumpName, area.i, area.j);
            }

            public TileArea PlaceAhead(string clumpName)
            {
                TileArea area = GetAhead(GetClumpSize(clumpName));
                Place(clumpName, area);
                return area;
            }

            public TileArea PlaceBehind(TileArea front, string clumpName)
            {
                TileArea area = GetBehind(front, GetClumpSize(clumpName));
                Place(clumpName, area);
                return area;
            }

            // thickness is along the way the character goes, span across it
            public TileArea PlaceWallAhead(int thickness, int span)
            {
                TileArea area = GetAhead(isHorizontal ? new IntPoint(thickness, span) : new IntPoint(span, thickness));
                PlaceWall(area);
                return area;
            }

            public TileArea PlaceWallBehind(TileArea front, int thickness)
            {
                int span = (isHorizontal ? front.rows : front.cols) + (WallOverhang * 2);
                TileArea area = GetBehind(front, isHorizontal ? new IntPoint(thickness, span) : new IntPoint(span, thickness));
                PlaceWall(area);
                return area;
            }

            void PlaceWall(TileArea area)
            {
                for (int i = area.i; i < area.i + area.rows; i++)
                {
                    for (int j = area.j; j < area.j + area.cols; j++)
                    {
                        ctx.PlaceTile(section, WallTileId, i, j);
                    }
                }
            }

            // In tiles, x as cols and y as rows
            IntPoint GetClumpSize(string clumpName)
            {
                TileClump clump = section.baseLayer.tileClumps[clumpName];
                return new IntPoint(clump.cols, clump.rows);
            }

            // gap pixels ahead of the character's body, centered on it
            TileArea GetAhead(IntPoint size)
            {
                IntRect body = ctx.mainCharacter.colliderComponent.GetWallColliderBoundingRect();
                IntPoint center = body.GetCenter();
                int rows = size.y;
                int cols = size.x;
                int centeredI = (center.y / 8) - (rows / 2);
                int centeredJ = (center.x / 8) - (cols / 2);
                return dir switch
                {
                    Direction.Right => new TileArea(centeredI, CeilDiv8(body.x2 + gap), rows, cols),
                    Direction.Left => new TileArea(centeredI, ((body.x1 - gap) / 8) - cols, rows, cols),
                    Direction.Down => new TileArea(CeilDiv8(body.y2 + gap), centeredJ, rows, cols),
                    _ => new TileArea(((body.y1 - gap) / 8) - rows, centeredJ, rows, cols),
                };
            }

            // Right up against the far side of front, centered on it
            TileArea GetBehind(TileArea front, IntPoint size)
            {
                int rows = size.y;
                int cols = size.x;
                int centeredI = front.i + ((front.rows - rows) / 2);
                int centeredJ = front.j + ((front.cols - cols) / 2);
                return dir switch
                {
                    Direction.Right => new TileArea(centeredI, front.j + front.cols, rows, cols),
                    Direction.Left => new TileArea(centeredI, front.j - cols, rows, cols),
                    Direction.Down => new TileArea(front.i + front.rows, centeredJ, rows, cols),
                    _ => new TileArea(front.i - rows, centeredJ, rows, cols),
                };
            }

            static int CeilDiv8(int pixels) => (pixels + 7) / 8;
        }
    }
}
