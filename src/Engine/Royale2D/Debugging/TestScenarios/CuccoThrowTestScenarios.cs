namespace Royale2D
{
    // End-to-end scenarios for thrown cuccos and walls, bushes and ledges, covering past collision bugs. See TestScenarioRunner for how to run them.
    // No bot AI runs: each scenario lifts a fresh cucco and throws it by driving LiftState directly. Every scenario checks that the cucco never jumps
    // more than a few pixels in a frame (teleports), and that once landed it gets out of whatever it landed in and never moves into a wall again.
    // Flat ground scenarios place walls and bushes around the thrower in the open desert. Ledge scenarios use real light world cliffs: one facing
    // south (ledge row 163 over cols 187-197, main), one facing east (ledge col 331 over rows 377-390, main) and one facing north (ledge row 376
    // over cols 296-327, main), with spots picked so a throw (about 100px) comes down on the cliff face or the ground below. If those tiles change,
    // the "Setup:" checks catch a throw no longer landing where intended
    public class CuccoThrowTestScenarios : TestScenarioSuite
    {
        const int TimeoutSeconds = 10;
        // After landing, for it to panic its way out of whatever it landed in
        const int SettleFrames = 120;
        // A landing snaps back out of a wall by a few frames of flight at most. More than this in one frame is a teleport
        const int MaxStepPx = 32;
        // Landed in a cliff face or bush, it drifts out at panic speed. Longer than this is stuck, or drifting along through walls
        const int MaxInWallFrames = 90;
        const int WallTileId = 3327;
        // From the cucco's lane to what's placed ahead, well short of a throw's length
        const int AheadGap = 40;

        const int DownLedgeRow = 163;
        const int DownLedgeGroundRow = 168;
        const int DownLedgeCol = 192;
        const int RightLedgeCol = 331;
        const int RightLedgeGroundCol = 336;
        const int RightLedgeRow = 383;
        const int UpLedgeRow = 376;
        // The ground below a north facing ledge is above it, so this is its row nearest the cliff
        const int UpLedgeGroundRow = 373;
        const int UpLedgeCol = 302;

        readonly List<Cucco> spawnedCuccos = [];

        public override string name => "cuccothrow";

        public override List<Func<TestScenario>> GetScenarios() =>
        [
            TestSideThrowPassesInFrontOfWall,
            TestRightThrowBouncesOffWall,
            TestLeftThrowBouncesOffWall,
            TestDownThrowAtThinWall,
            TestUpThrowAtThinWall,
            TestRightThrowAtThinWall,
            TestSideThrowAlongWallAbove,
            TestSideThrowAlongWallBelow,
            TestSideThrowAtBush,
            TestDownThrowOffLedge,
            TestUpThrowOffLedge,
            TestDownThrowOffLedgeOntoCliffFace,
            TestSideThrowOffLedgeOntoCliffFace,
            TestUpThrowOffLedgeOntoCliffFace,
            TestCliffFaceDriftAvoidsWalls,
            TestLandedCuccoStaysOnLedge,
            TestDownThrowOffLedgeOntoBushAtCliffBase,
            TestSideThrowOffLedgeOntoBushAtCliffBase,
            TestDownThrowOffLedgeOntoBushPastCliffBase,
            TestSideThrowOffLedgeOntoBushPastCliffBase,
            TestUpThrowOffLedgeOntoBushPastCliffBase,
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
            ctx.debug.forcedBotHeldInputs.Clear();
            // Out of the lift state first, so a held cucco is dropped before it's destroyed
            ctx.ResetCharacter(ctx.mainCharacter);
            foreach (Cucco cucco in spawnedCuccos)
            {
                if (!cucco.isDestroyed) cucco.DestroySelf();
            }
            spawnedCuccos.Clear();
        }

        // Expect: thrown sideways, it collides with walls at its shadow, so it flies on past a wall that only its raised sprite overlaps
        public TestScenario TestSideThrowPassesInFrontOfWall()
        {
            return ThrowScenario(Debug.DebugSpot.OpenArea, Direction.Right, s =>
            {
                TileArea ahead = s.Ahead(3, 2);
                // Moved up to end right where the lane starts, so only the raised sprite overlaps it
                int bottomRow = s.lane.y1 / 8;
                TileArea wall = ahead with { i = bottomRow - 2 };
                s.PlaceWall(wall);
                s.ExpectLanding(s.LandsPast(wall));
            });
        }

        // Expect: bounces off a wall across its lane and lands on the thrower's side of it
        public TestScenario TestRightThrowBouncesOffWall() => BounceOffWallScenario(Direction.Right, 2);
        public TestScenario TestLeftThrowBouncesOffWall() => BounceOffWallScenario(Direction.Left, 2);

        // Expect: a one tile wall bounces it back too, even when its ground leads its sprite (thrown down) and passes into the wall before it bounces.
        // It lands back out of the wall on the thrower's side, not in or past it
        public TestScenario TestDownThrowAtThinWall() => BounceOffWallScenario(Direction.Down, 1);
        public TestScenario TestUpThrowAtThinWall() => BounceOffWallScenario(Direction.Up, 1);
        public TestScenario TestRightThrowAtThinWall() => BounceOffWallScenario(Direction.Right, 1);

        TestScenario BounceOffWallScenario(Direction dir, int thickness)
        {
            return ThrowScenario(Debug.DebugSpot.OpenArea, dir, s =>
            {
                TileArea wall = s.Ahead(thickness, 7);
                s.PlaceWall(wall);
                s.ExpectLanding(s.LandsBefore(wall));
            });
        }

        // Expect: thrown sideways by someone pressed against a wall, it doesn't start overlapping that wall and pass through the walls ahead.
        // It bounces off the wall ahead and lands on the thrower's side of it
        public TestScenario TestSideThrowAlongWallAbove() => AlongWallScenario(Direction.Up);
        public TestScenario TestSideThrowAlongWallBelow() => AlongWallScenario(Direction.Down);

        TestScenario AlongWallScenario(Direction side)
        {
            return ThrowScenario(Debug.DebugSpot.OpenArea, Direction.Right, s =>
            {
                int boundaryRow = s.FlushAgainst(side) / 8;
                TileArea ahead = s.Ahead(2, 9);
                int stripJ = (s.lane.x1 / 8) - 3;
                s.PlaceWall(new TileArea(side == Direction.Up ? boundaryRow - 2 : boundaryRow, stripJ, 2, ahead.j - stripJ));
                s.PlaceWall(ahead);
                s.ExpectLanding(s.LandsBefore(ahead));
            });
        }

        // Expect: cuccos don't fly over projflyover tiles like bushes, so it bounces off the bush and lands on the thrower's side of it
        public TestScenario TestSideThrowAtBush()
        {
            return ThrowScenario(Debug.DebugSpot.OpenArea, Direction.Right, s =>
            {
                TileArea bush = s.Ahead(2, 2);
                s.PlaceBush(bush.i, bush.j);
                s.ExpectLanding(s.LandsBefore(bush));
            });
        }

        // Expect: flies off the ledge and lands on the ground below
        public TestScenario TestDownThrowOffLedge() => OffLedgeScenario(Direction.Down, Spot(160, DownLedgeCol));
        public TestScenario TestUpThrowOffLedge() => OffLedgeScenario(Direction.Up, Spot(380, UpLedgeCol));

        TestScenario OffLedgeScenario(Direction dir, string spot)
        {
            return ThrowScenario(spot, dir, s =>
            {
                s.ExpectComingDownOn(rect => IsOnGroundBelowLedge(rect, dir), "the ground below the ledge");
                s.ExpectLanding(PastLedge(dir));
                s.ExpectSettled(OnGroundBelowLedge(dir));
            });
        }

        // Expect: comes down on the cliff face under the ledge and stays there instead of snapping back to the top, then panics down from there
        public TestScenario TestDownThrowOffLedgeOntoCliffFace() => CliffFaceScenario(Direction.Down, null);
        public TestScenario TestSideThrowOffLedgeOntoCliffFace() => CliffFaceScenario(Direction.Right, null);
        public TestScenario TestUpThrowOffLedgeOntoCliffFace() => CliffFaceScenario(Direction.Up, null);

        // Expect: drifting down off the cliff face, it goes around a wall at the cliff's base instead of drifting through it
        public TestScenario TestCliffFaceDriftAvoidsWalls()
        {
            return CliffFaceScenario(Direction.Down, s =>
            {
                TileArea wall = new(DownLedgeGroundRow, DownLedgeCol - 2, 2, 5);
                s.PlaceWall(wall);
                s.ExpectAfterLanding(cucco => GetRect(cucco).Overlaps(wall.pixelRect) ? "drifted into the wall at the cliff's base" : null);
            });
        }

        TestScenario CliffFaceScenario(Direction dir, Action<Stage>? placeMore)
        {
            string spot = dir switch
            {
                Direction.Down => Spot(153, DownLedgeCol),
                Direction.Up => Spot(387, UpLedgeCol),
                _ => Spot(RightLedgeRow, 321),
            };
            return ThrowScenario(spot, dir, s =>
            {
                s.ExpectComingDownOn(rect => IsOnCliffFace(rect, dir), "the cliff face");
                s.ExpectLanding(PastLedge(dir));
                s.ExpectSettled(OnGroundBelowLedge(dir));
                placeMore?.Invoke(s);
            });
        }

        // Expect: once landed it moves like a normal cucco, so panicking toward a ledge it can't walk off it, or through the walls past it
        public TestScenario TestLandedCuccoStaysOnLedge()
        {
            return ThrowScenario(Spot(RightLedgeRow, 314), Direction.Right, s =>
            {
                s.ExpectComingDownOn(rect => rect.x2 <= RightLedgeCol * 8, "the ground before the ledge");
                s.ExpectAfterLanding(cucco => GetRect(cucco).x2 > RightLedgeCol * 8 ? "went past the ledge" : null);
                s.ExpectSettled(cucco => cucco.colliderComponent.projMoveStrategy != null ? "still moves like a thrown cucco" : null);
            });
        }

        // Expect: thrown off a ledge onto a bush, it doesn't teleport (i.e. back up to the top of the ledge), and ends up on the ground below.
        // Bushes right at the cliff's base, and ones past open ground below it, where it's no longer over the drop when it comes down
        public TestScenario TestDownThrowOffLedgeOntoBushAtCliffBase()
        {
            return LedgeBushScenario(Direction.Down, Spot(158, DownLedgeCol), new TileArea(DownLedgeGroundRow, DownLedgeCol - 2, 8, 4));
        }

        public TestScenario TestSideThrowOffLedgeOntoBushAtCliffBase()
        {
            return LedgeBushScenario(Direction.Right, Spot(RightLedgeRow, 326), new TileArea(RightLedgeRow - 1, RightLedgeGroundCol, 4, 6));
        }

        public TestScenario TestDownThrowOffLedgeOntoBushPastCliffBase()
        {
            return LedgeBushScenario(Direction.Down, Spot(159, DownLedgeCol), new TileArea(DownLedgeGroundRow + 2, DownLedgeCol - 2, 4, 4));
        }

        public TestScenario TestSideThrowOffLedgeOntoBushPastCliffBase()
        {
            return LedgeBushScenario(Direction.Right, Spot(RightLedgeRow, 326), new TileArea(RightLedgeRow - 1, RightLedgeGroundCol + 2, 4, 4));
        }

        // Thrown up, its sprite leads its ground, so it's clear of the one row cliff face while its ground is still crossing it
        public TestScenario TestUpThrowOffLedgeOntoBushPastCliffBase()
        {
            return LedgeBushScenario(Direction.Up, Spot(383, UpLedgeCol), new TileArea(UpLedgeGroundRow - 5, UpLedgeCol - 1, 4, 4));
        }

        TestScenario LedgeBushScenario(Direction dir, string spot, TileArea bushes)
        {
            return ThrowScenario(spot, dir, s =>
            {
                PlaceBushes(s, bushes);
                // Bouncing off them counts too, as long as it came down right by them
                IntRect bushesRect = bushes.pixelRect;
                IntRect nearBushes = new(bushesRect.x1 - 8, bushesRect.y1 - 8, bushesRect.x2 + 8, bushesRect.y2 + 8);
                s.ExpectComingDownOn(rect => rect.Overlaps(nearBushes), "or right by the bushes");
                s.ExpectLanding(PastLedge(dir));
                s.ExpectSettled(OnGroundBelowLedge(dir));
            });
        }

        static void PlaceBushes(Stage s, TileArea area)
        {
            for (int i = area.i; i < area.i + area.rows; i += 2)
            {
                for (int j = area.j; j < area.j + area.cols; j += 2)
                {
                    s.PlaceBush(i, j);
                }
            }
        }

        static string Spot(int i, int j) => $"{i},{j},main";

        static bool IsOnCliffFace(IntRect rect, Direction dir)
        {
            IntPoint center = rect.GetCenter();
            return dir switch
            {
                Direction.Down => center.y >= (DownLedgeRow + 1) * 8 && center.y < DownLedgeGroundRow * 8,
                Direction.Up => center.y >= (UpLedgeGroundRow + 1) * 8 && center.y < UpLedgeRow * 8,
                _ => center.x >= (RightLedgeCol + 1) * 8 && center.x < RightLedgeGroundCol * 8,
            };
        }

        // Fully past the ledge's line, i.e. not snapped back up on top
        static bool IsPastLedge(IntRect rect, Direction dir)
        {
            return dir switch
            {
                Direction.Down => rect.y1 >= (DownLedgeRow + 1) * 8,
                Direction.Up => rect.y2 <= UpLedgeRow * 8,
                _ => rect.x1 >= (RightLedgeCol + 1) * 8,
            };
        }

        static bool IsOnGroundBelowLedge(IntRect rect, Direction dir)
        {
            return dir switch
            {
                Direction.Down => rect.y1 >= DownLedgeGroundRow * 8,
                Direction.Up => rect.y2 <= (UpLedgeGroundRow + 1) * 8,
                _ => rect.x1 >= RightLedgeGroundCol * 8,
            };
        }

        static Func<Cucco, string?> PastLedge(Direction dir)
        {
            return cucco => IsPastLedge(GetRect(cucco), dir) ? null : "not past the ledge it was thrown off";
        }

        static Func<Cucco, string?> OnGroundBelowLedge(Direction dir)
        {
            return cucco => IsOnGroundBelowLedge(GetRect(cucco), dir) ? null : "not on the ground below the ledge";
        }

        TestScenario ThrowScenario(string spot, Direction dir, Action<Stage> place)
        {
            Stage? stage = null;
            Cucco? cucco = null;
            LiftState? liftState = null;
            bool thrown = false;
            FdPoint lastPos = FdPoint.Zero;
            IntRect lastFlightRect = default;
            int? landFrame = null;
            int inWallFrames = 0;
            bool clearedWalls = false;
            List<TileCollision> tileCollisions = [];

            return new TestScenario(
                setup: ctx =>
                {
                    Character character = ctx.mainCharacter;
                    ctx.Teleport(character, spot);
                    ctx.ResetCharacter(character);
                    ctx.SetInventory(character, []);
                    character.directionComponent.Change(dir);
                    ctx.debug.forcedBotHeldInputs[character] = [];

                    cucco = new Cucco(character.section, character.pos);
                    spawnedCuccos.Add(cucco);
                    stage = new Stage(ctx, dir, cucco);
                    place(stage);
                },
                check: ctx =>
                {
                    Character character = ctx.mainCharacter;
                    Cucco c = cucco!;
                    Stage s = stage!;
                    if (c.isDestroyed) return TestScenarioStatus.Fail("The cucco was destroyed");

                    if (liftState == null)
                    {
                        liftState = new LiftState(character, c.liftableComponent);
                        character.ChangeState(liftState);
                        if (character.charState != liftState) return TestScenarioStatus.Fail("Setup: couldn't lift the cucco");
                        return TestScenarioStatus.Pending;
                    }

                    if (!thrown)
                    {
                        if (c.liftableComponent.isThrown)
                        {
                            thrown = true;
                            lastPos = c.pos;
                            lastFlightRect = GetRect(c);
                            return TestScenarioStatus.Pending;
                        }
                        if (character.charState != liftState) return TestScenarioStatus.Fail($"Setup: the lift ended without a throw, at {GetWhere(character)}");
                        // What pressing Action while carrying does
                        if (liftState.isCarrying) liftState.baseSpriteName = "char_throw";
                        return TestScenarioStatus.Pending;
                    }

                    IntPoint step = c.pos.ToIntPoint() - lastPos.ToIntPoint();
                    lastPos = c.pos;
                    if (Math.Max(Math.Abs(step.x), Math.Abs(step.y)) > MaxStepPx)
                    {
                        return TestScenarioStatus.Fail($"Teleported {step.x},{step.y} in one frame {(landFrame == null ? "while landing or in flight" : "after landing")}, to {GetWhere(c)}");
                    }

                    if (landFrame == null)
                    {
                        if (c.liftableComponent.isThrown)
                        {
                            lastFlightRect = GetRect(c);
                            return TestScenarioStatus.Pending;
                        }
                        landFrame = ctx.elapsedFrames;
                        foreach ((Func<IntRect, bool> isOn, string label) in s.comingDownOn)
                        {
                            if (!isOn(lastFlightRect)) return TestScenarioStatus.Fail($"Setup: came down outside {label}, landing at {GetWhere(c)}");
                        }
                        if (GetFirstFailure(s.landingChecks, c) is string landingFailure) return TestScenarioStatus.Fail($"Landed at {GetWhere(c)}: {landingFailure}");
                    }

                    tileCollisions.Clear();
                    c.colliderComponent.GetMainTileCollisions(tileCollisions, FdPoint.Zero);
                    bool inWall = tileCollisions.Count > 0;
                    if (!clearedWalls)
                    {
                        if (!inWall) clearedWalls = true;
                        else if (++inWallFrames > MaxInWallFrames) return TestScenarioStatus.Fail($"Still in a wall {MaxInWallFrames} frames after landing, at {GetWhere(c)}");
                    }
                    else if (inWall)
                    {
                        return TestScenarioStatus.Fail($"Moved into a wall after getting out of walls, at {GetWhere(c)}");
                    }

                    if (GetFirstFailure(s.afterLandingChecks, c) is string afterLandingFailure) return TestScenarioStatus.Fail($"At {GetWhere(c)}: {afterLandingFailure}");
                    if (ctx.elapsedFrames - landFrame.Value < SettleFrames) return TestScenarioStatus.Pending;

                    List<string> failures = [];
                    foreach (Func<Cucco, string?> settledCheck in s.settledChecks)
                    {
                        if (settledCheck(c) is string failure) failures.Add($"{failure}, at {GetWhere(c)}");
                    }
                    return TestScenarioStatus.FromFailures(failures);
                },
                timeoutSeconds: TimeoutSeconds);
        }

        static string? GetFirstFailure(List<Func<Cucco, string?>> checks, Cucco cucco)
        {
            foreach (Func<Cucco, string?> check in checks)
            {
                if (check(cucco) is string failure) return failure;
            }
            return null;
        }

        static IntRect GetRect(Cucco cucco) => cucco.colliderComponent.GetWallColliderBoundingRect();

        static string GetWhere(Actor actor)
        {
            return $"{actor.pos.y.intVal / 8},{actor.pos.x.intVal / 8},{actor.section.name}";
        }

        // A block of tiles on the grid
        readonly record struct TileArea(int i, int j, int rows, int cols)
        {
            public IntRect pixelRect => new(j * 8, i * 8, (j + cols) * 8, (i + rows) * 8);
        }

        // Lays out a scenario relative to the thrower and the way it throws, and holds what the scenario expects
        class Stage
        {
            readonly TestScenarioContext ctx;
            readonly Direction dir;
            // The cucco's collider relative to its position. A throw puts the cucco's ground position at the thrower's
            readonly IntRect cuccoRectFromPos;
            public readonly List<(Func<IntRect, bool> isOn, string label)> comingDownOn = [];
            public readonly List<Func<Cucco, string?>> landingChecks = [];
            public readonly List<Func<Cucco, string?>> afterLandingChecks = [];
            public readonly List<Func<Cucco, string?>> settledChecks = [];

            Character character => ctx.mainCharacter;
            WorldSection section => character.section;
            bool isHorizontal => dir is Direction.Left or Direction.Right;

            // Where the cucco's collider starts its throw, along the ground
            public IntRect lane
            {
                get
                {
                    IntPoint pos = character.pos.ToIntPoint();
                    return new IntRect(cuccoRectFromPos.x1 + pos.x, cuccoRectFromPos.y1 + pos.y, cuccoRectFromPos.x2 + pos.x, cuccoRectFromPos.y2 + pos.y);
                }
            }

            public Stage(TestScenarioContext ctx, Direction dir, Cucco cucco)
            {
                this.ctx = ctx;
                this.dir = dir;
                IntRect rect = GetRect(cucco);
                IntPoint pos = cucco.pos.ToIntPoint();
                cuccoRectFromPos = new IntRect(rect.x1 - pos.x, rect.y1 - pos.y, rect.x2 - pos.x, rect.y2 - pos.y);
            }

            // Checked on where it was the last frame of its flight, before anything a landing does to it, to catch a throw that no longer lands on what the scenario is about
            public void ExpectComingDownOn(Func<IntRect, bool> isOn, string label) => comingDownOn.Add((isOn, label));
            public void ExpectLanding(Func<Cucco, string?> check) => landingChecks.Add(check);
            public void ExpectAfterLanding(Func<Cucco, string?> check) => afterLandingChecks.Add(check);
            public void ExpectSettled(Func<Cucco, string?> check) => settledChecks.Add(check);

            // Landed short of area, on the thrower's side
            public Func<Cucco, string?> LandsBefore(TileArea area)
            {
                return cucco =>
                {
                    IntRect rect = GetRect(cucco);
                    IntRect areaRect = area.pixelRect;
                    bool before = dir switch
                    {
                        Direction.Right => rect.x2 <= areaRect.x1,
                        Direction.Left => rect.x1 >= areaRect.x2,
                        Direction.Down => rect.y2 <= areaRect.y1,
                        _ => rect.y1 >= areaRect.y2,
                    };
                    return before ? null : $"expected it short of the wall at {area.i},{area.j}";
                };
            }

            // Landed beyond area's far side
            public Func<Cucco, string?> LandsPast(TileArea area)
            {
                return cucco =>
                {
                    IntRect rect = GetRect(cucco);
                    IntRect areaRect = area.pixelRect;
                    bool past = dir switch
                    {
                        Direction.Right => rect.x1 >= areaRect.x2,
                        Direction.Left => rect.x2 <= areaRect.x1,
                        Direction.Down => rect.y1 >= areaRect.y2,
                        _ => rect.y2 <= areaRect.y1,
                    };
                    return past ? null : $"expected it past the wall at {area.i},{area.j}";
                };
            }

            public void PlaceWall(TileArea area)
            {
                for (int i = area.i; i < area.i + area.rows; i++)
                {
                    for (int j = area.j; j < area.j + area.cols; j++)
                    {
                        ctx.PlaceTile(section, WallTileId, i, j);
                    }
                }
            }

            public void PlaceBush(int i, int j) => ctx.PlaceTileClump(section, "Bush", i, j);

            // Moves the thrower so the side of its body is on a tile line, for a wall placed there to be flush against it. Returns that line in pixels
            public int FlushAgainst(Direction side)
            {
                IntRect body = character.colliderComponent.GetWallColliderBoundingRect();
                (int line, int shift) = side switch
                {
                    Direction.Up => (FloorTo8(body.y1), FloorTo8(body.y1) - body.y1),
                    Direction.Down => (CeilTo8(body.y2), CeilTo8(body.y2) - body.y2),
                    Direction.Left => (FloorTo8(body.x1), FloorTo8(body.x1) - body.x1),
                    _ => (CeilTo8(body.x2), CeilTo8(body.x2) - body.x2),
                };
                character.pos += side is Direction.Up or Direction.Down ? new FdPoint(0, shift) : new FdPoint(shift, 0);
                return line;
            }

            // AheadGap pixels ahead of the lane, centered across it. thickness is along the throw, span across it
            public TileArea Ahead(int thickness, int span)
            {
                IntRect rect = lane;
                IntPoint center = rect.GetCenter();
                int rows = isHorizontal ? span : thickness;
                int cols = isHorizontal ? thickness : span;
                int centeredI = (center.y / 8) - (rows / 2);
                int centeredJ = (center.x / 8) - (cols / 2);
                return dir switch
                {
                    Direction.Right => new TileArea(centeredI, CeilTo8(rect.x2 + AheadGap) / 8, rows, cols),
                    Direction.Left => new TileArea(centeredI, ((rect.x1 - AheadGap) / 8) - cols, rows, cols),
                    Direction.Down => new TileArea(CeilTo8(rect.y2 + AheadGap) / 8, centeredJ, rows, cols),
                    _ => new TileArea(((rect.y1 - AheadGap) / 8) - rows, centeredJ, rows, cols),
                };
            }

            static int FloorTo8(int pixels) => pixels / 8 * 8;
            static int CeilTo8(int pixels) => (pixels + 7) / 8 * 8;
        }
    }
}
