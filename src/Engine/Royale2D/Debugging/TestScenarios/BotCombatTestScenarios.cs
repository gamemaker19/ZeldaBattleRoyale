namespace Royale2D
{
    // End-to-end scenarios for bot combat and weapon aiming. See TestScenarioRunner for how to run them.
    // The main character's takeover bot fights the match's one CPU, both forced into CombatBN only. A scenario passes as soon as the
    // target takes damage (or dies), and fails if that doesn't happen before the timeout.
    // Most scenarios give the CPU no weapon, so it never becomes eligible for combat and just stands there as a target. It's placed off
    // axis from the attacker, so hitting it also tests that the attacker lines up with each weapon's hit zones (see BotAimer).
    public class BotCombatTestScenarios : TestScenarioSuite
    {
        const int DefaultTimeoutSeconds = 20;
        // Enough health that a hit registers well before anyone dies. A death ends a 1v1 match, which would break the scenarios after it
        const int CombatantHealth = 20 * 4;
        const int CombatantArrows = 20;

        public override string name => "botcombat";

        public override List<Func<TestScenario>> GetScenarios() =>
        [
            TestSwordHitsTarget,
            TestHammerHitsTarget,
            TestLampHitsTarget,
            TestBowHitsTarget,
            TestFireRodHitsTarget,
            TestBoomerangThenSwordHitsTarget,
            TestSwordDuel,
            TestBowAroundWall,
            TestBoomerangAroundWall,
            TestBoomerangNextToChest,
            TestBoomerangDiagonalLaneCorner,
            TestChaseIntoBuilding,
            TestNotStuckInCombat,
            TestSwordAcrossThinWall,
            TestDodgesArrows,
            TestPotshotWhileBusy,
            TestBowHitsSwimmer,
            TestBreaksOffFightForCloserItem,
            TestKeepsFightingForContestedItem,
            TestDashesThroughRockPileWhileSpinCharging,
            TestEatsFishBeforeFight,
            TestHitInterruptsEating,
            TestFightsCloseEnemyInsteadOfEating,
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
            debug.forceBehaviorNode = ForceBehaviorNode.Combat;
            debug.SetQuickStartFromCsv(Debug.DebugSpot.OpenArea);
        }

        #region scenarios

        // Expect: walks up to the target, lines up and hits it with the first swing
        public TestScenario TestSwordHitsTarget()
        {
            return CombatScenario([ItemType.sword1], [], targetOffsetX: 40, targetOffsetY: 14, failIfFirstSwordSwingMisses: true);
        }

        // Expect: lines up with the hammer's small off center hit area before swinging, rather than whiffing next to the target
        public TestScenario TestHammerHitsTarget()
        {
            return CombatScenario([ItemType.hammer], [], targetOffsetX: 40, targetOffsetY: 14);
        }

        public TestScenario TestLampHitsTarget()
        {
            return CombatScenario([ItemType.lamp], [], targetOffsetX: 40, targetOffsetY: 14);
        }

        // Expect: sidesteps into the arrow's lane from range and shoots, rather than walking up to it
        public TestScenario TestBowHitsTarget()
        {
            return CombatScenario([ItemType.bow], [], targetOffsetX: 70, targetOffsetY: 12);
        }

        // Expect: lines up with the fire rod's off center shot lane and hits
        public TestScenario TestFireRodHitsTarget()
        {
            return CombatScenario([ItemType.firerod], [], targetOffsetX: 70, targetOffsetY: 12);
        }

        // Expect: stuns the target with the boomerang, then closes in with the sword. The boomerang deals no damage, so the pass comes from a follow up
        public TestScenario TestBoomerangThenSwordHitsTarget()
        {
            return CombatScenario([ItemType.sword1, ItemType.boomerang], [], targetOffsetX: 45, targetOffsetY: 0);
        }

        // Expect: both fight back, and one lands a hit
        public TestScenario TestSwordDuel()
        {
            return CombatScenario([ItemType.sword1], [ItemType.sword1], targetOffsetX: 40, targetOffsetY: 14, passIfAttackerHit: true);
        }

        // Expect: moves around the wall to get a clear shot rather than firing into it
        public TestScenario TestBowAroundWall()
        {
            return CombatScenario([ItemType.bow], [], targetOffsetX: 70, targetOffsetY: 12, wallTileId: AroundWallTileId, wallTileOffsets: GetAroundWallTileOffsets());
        }

        // Expect: moves around the wall to get a clear throw rather than throwing into it. The boomerang deals no damage, so a stun passes,
        // as does a sword hit
        public TestScenario TestBoomerangAroundWall()
        {
            return CombatScenario([ItemType.sword1, ItemType.boomerang], [], targetOffsetX: 70, targetOffsetY: 12, wallTileId: AroundWallTileId, wallTileOffsets: GetAroundWallTileOffsets(),
                passIfTargetStunned: true);
        }

        // Expect: throws the boomerang and follows up with the sword without getting stuck lining up against the opened chest right on its left
        public TestScenario TestBoomerangNextToChest()
        {
            return CombatScenario([ItemType.sword1, ItemType.boomerang], [], targetOffsetX: 16, targetOffsetY: 32,
                tileClumpName: "ChestSmallOpen", tileClumpOffset: new IntPoint(-3, 0));
        }

        // Expect: the target stands still just past the far corner of the down-left diagonal boomerang lane, where a one pixel step left
        // brings it into reach but pushes it out of the lane's side, and stepping back does the opposite. The bot takes the step down
        // into the lane and throws, rather than stepping left and right forever
        public TestScenario TestBoomerangDiagonalLaneCorner()
        {
            return CombatScenario([ItemType.sword1, ItemType.boomerang], [], targetOffsetX: -40, targetOffsetY: 51, passIfTargetStunned: true, targetStandsStill: true);
        }

        // Expect: kept out of CombatBN, the bot still turns from facing down and shoots the target lined up to its right (PotshotReflex).
        // The target stands still, since a dodge would leave it off the lane and a pot shot never steps to line up
        public TestScenario TestPotshotWhileBusy()
        {
            return CombatScenario([ItemType.bow], [], targetOffsetX: 70, targetOffsetY: 0, forceBehaviorNode: ForceBehaviorNode.HoldPosition, targetStandsStill: true);
        }

        // Expect: the target treads water in the light world, straight up from the attacker on the shore, and the attacker shoots it from
        // land. The target has flippers and holds no inputs, so it stays put in the water
        public TestScenario TestBowHitsSwimmer()
        {
            Character? target = null;

            return new TestScenario(
                setup: ctx =>
                {
                    Character attacker = ctx.mainCharacter;
                    ctx.Teleport(attacker, "427,256,main");
                    PrepareCombatant(ctx, attacker, [ItemType.bow]);

                    target = ctx.GetOtherLivingCharacters().FirstOrDefault();
                    if (target == null) return;
                    ctx.ResetCharacter(target);
                    ctx.Teleport(target, "420,256,main");
                    PrepareCombatant(ctx, target, [ItemType.flippers]);
                    // Teleporting in doesn't start a swim on its own, since that happens on moving into water
                    target.ChangeState(new SwimState(target));
                    ctx.debug.forcedBotHeldInputs[target] = [];
                },
                check: ctx =>
                {
                    if (target == null) return TestScenarioStatus.Fail("no CPU to fight, the match needs a cpuCount of at least 1");
                    if (WasHurt(target)) return TestScenarioStatus.Pass;
                    if (target.charState is not SwimState) return TestScenarioStatus.Fail($"target stopped swimming ({target.charState.GetType().Name}) without being hit");
                    return TestScenarioStatus.Pending;
                },
                timeoutSeconds: DefaultTimeoutSeconds);
        }

        const int AroundWallTileId = 3327;

        // Tile offsets (cols, rows) from the attacker's tile, forming a vertical wall between it and the target
        static List<IntPoint> GetAroundWallTileOffsets()
        {
            List<IntPoint> wallTiles = [];
            for (int row = -3; row <= 4; row++)
            {
                wallTiles.Add(new IntPoint(4, row));
            }
            return wallTiles;
        }

        // Expect: the target walks up into a building, and the attacker follows it in and hits it there
        public TestScenario TestChaseIntoBuilding()
        {
            const string BuildingSectionName = "house/house10";
            Character? target = null;
            bool attackerEnteredBuilding = false;
            bool targetEnteredBuilding = false;

            return new TestScenario(
                setup: ctx =>
                {
                    Character attacker = ctx.mainCharacter;
                    ctx.Teleport(attacker, "251,25,main");
                    PrepareCombatant(ctx, attacker, [ItemType.sword1]);

                    target = ctx.GetOtherLivingCharacters().FirstOrDefault();
                    if (target == null) return;
                    ctx.ResetCharacter(target);
                    ctx.Teleport(target, "243,25,main");
                    PrepareCombatant(ctx, target, []);
                    ctx.debug.forcedBotHeldInputs[target] = [Control.Up];
                    // Like a real match, so other behaviors can take over if combat drops the target
                    ctx.debug.forceBehaviorNode = ForceBehaviorNode.None;
                },
                check: ctx =>
                {
                    if (target == null) return TestScenarioStatus.Fail("no CPU to fight, the match needs a cpuCount of at least 1");
                    attackerEnteredBuilding |= ctx.mainCharacter.section.name == BuildingSectionName;
                    targetEnteredBuilding |= target.section.name == BuildingSectionName;
                    if (!WasHurt(target)) return TestScenarioStatus.Pending;
                    if (!targetEnteredBuilding || !attackerEnteredBuilding)
                    {
                        return TestScenarioStatus.Fail($"target was hit before both entered {BuildingSectionName} (target entered: {targetEnteredBuilding}, attacker entered: {attackerEnteredBuilding})");
                    }
                    return TestScenarioStatus.Pass;
                },
                timeoutSeconds: 10);
        }

        // Expect: fights the target in ordinary combat without getting stuck.
        public TestScenario TestNotStuckInCombat()
        {
            return CombatScenario([ItemType.sword1, ItemType.boomerang], [], targetOffsetX: 45, targetOffsetY: 0);
        }

        // Expect: the target stands just out of sword reach on the far side of a thin wall. The attacker goes around the wall and hits it,
        // rather than flip flopping between lining up into the wall and pathing away from it
        public TestScenario TestSwordAcrossThinWall()
        {
            return CombatScenario([ItemType.sword1], [], targetOffsetX: 8, targetOffsetY: -52, wallTileId: AroundWallTileId, wallTileOffsets: GetThinWallTileOffsets());
        }

        // Expect: the CPU fires arrows straight at the bot every so often, and the bot steps out of each one's way without getting hit.
        // The bot has no weapon, so no behavior moves it and only dodging can
        public TestScenario TestDodgesArrows()
        {
            const int ShotIntervalFrames = 40;
            const int ShooterOffsetX = 80;
            Character? shooter = null;

            return new TestScenario(
                setup: ctx =>
                {
                    // Tests that the bot can dodge, not its difficulty's chance of noticing each arrow
                    ctx.debug.forceBotDodgeChancePercent = 100;
                    Character bot = ctx.mainCharacter;
                    ctx.Teleport(bot, Debug.DebugSpot.OpenArea);
                    PrepareCombatant(ctx, bot, []);

                    shooter = ctx.GetOtherLivingCharacters().FirstOrDefault();
                    if (shooter == null) return;
                    ctx.ResetCharacter(shooter);
                    shooter.ChangeSectionDebug(bot.section.name, bot.pos.AddXY(ShooterOffsetX, 0));
                    PrepareCombatant(ctx, shooter, []);
                },
                check: ctx =>
                {
                    if (shooter == null) return TestScenarioStatus.Fail("no CPU to shoot, the match needs a cpuCount of at least 1");
                    if (WasHurt(ctx.mainCharacter)) return TestScenarioStatus.Fail("got hit by an arrow");
                    if (ctx.timedOut) return TestScenarioStatus.Pass;

                    // Aimed at wherever the bot is now, so a dodge only buys time until the next shot
                    if (ctx.elapsedFrames % ShotIntervalFrames == 0)
                    {
                        FdPoint botPos = ctx.mainCharacter.pos;
                        FdPoint shotPos = new(shooter.pos.x - 12, botPos.y);
                        new Projectile(shooter, "arrow", "", "", speed: 3, range: Projectiles.DefaultRange, DamagerType.arrow, directional: true,
                            overridePos: shotPos, overrideDir: Direction.Left);
                    }
                    return TestScenarioStatus.Pending;
                },
                timeoutSeconds: 6);
        }

        // Expect: a heart container lies behind the attacker, much closer to it than to the target, so the attacker breaks off the fight
        // and picks it up before hitting the target
        public TestScenario TestBreaksOffFightForCloserItem()
        {
            return FightOrItemScenario(targetOffsetX: 100, itemOffsetX: -24, expectItemFirst: true);
        }

        // Expect: a heart container lies just past the target, closer to it than to the attacker, so the attacker keeps fighting and hits
        // the target first rather than racing it for the item
        public TestScenario TestKeepsFightingForContestedItem()
        {
            return FightOrItemScenario(targetOffsetX: 60, itemOffsetX: 90, expectItemFirst: false);
        }

        // Runs the bot's real priority list rather than forcing CombatBN, since the item interrupt ranks above combat in it. The target
        // stands still, so it can't pick up the item itself
        TestScenario FightOrItemScenario(int targetOffsetX, int itemOffsetX, bool expectItemFirst)
        {
            Character? target = null;
            FieldItem? item = null;

            return new TestScenario(
                setup: ctx =>
                {
                    ctx.debug.forceBehaviorNode = ForceBehaviorNode.None;
                    Character attacker = ctx.mainCharacter;
                    ctx.Teleport(attacker, Debug.DebugSpot.OpenArea);
                    PrepareCombatant(ctx, attacker, [ItemType.sword1]);
                    item = new FieldItem(attacker.section, attacker.pos.AddXY(itemOffsetX, 0), new InventoryItem(ItemType.heartContainer), FdPoint.Zero, false);

                    target = ctx.GetOtherLivingCharacters().FirstOrDefault();
                    if (target == null) return;
                    ctx.ResetCharacter(target);
                    target.ChangeSectionDebug(attacker.section.name, attacker.pos.AddXY(targetOffsetX, 0));
                    PrepareCombatant(ctx, target, []);
                    ctx.debug.forcedBotHeldInputs[target] = [];
                },
                check: ctx =>
                {
                    if (target == null || item == null) return TestScenarioStatus.Fail("no CPU to fight, the match needs a cpuCount of at least 1");
                    bool itemTaken = item.isDestroyed;
                    bool targetHurt = WasHurt(target);
                    if (expectItemFirst)
                    {
                        if (targetHurt && !itemTaken) return TestScenarioStatus.Fail("hit the target before picking up the closer heart container");
                        if (itemTaken) return TestScenarioStatus.Pass;
                    }
                    else
                    {
                        if (itemTaken && !targetHurt) return TestScenarioStatus.Fail("went for the contested heart container before hitting the target");
                        if (targetHurt) return TestScenarioStatus.Pass;
                    }
                    return TestScenarioStatus.Pending;
                },
                timeoutSeconds: DefaultTimeoutSeconds);
        }

        const int RockPileTargetOffsetX = 80;
        const int RockPileSize = 4;

        // Expect: the attacker starts a spin charge toward the target, then a wall whose only gap is a rock pile goes up between them, like
        // a target slipping behind one. The attacker lets go of the charge at the rock pile, dashes through it with the pegasus boots, then
        // hits the target. A charge only starts with a straight way in, which is why the wall goes up after it
        public TestScenario TestDashesThroughRockPileWhileSpinCharging()
        {
            Character? target = null;
            bool wallPlaced = false;
            bool dashed = false;

            return new TestScenario(
                setup: ctx =>
                {
                    ctx.debug.forceBotSpinChargeChancePercent = 100;
                    // The target is lined up in dash attack range, and a dash attack there would start before the spin charge
                    ctx.debug.forceBotDashAttackChancePercent = 0;
                    Character attacker = ctx.mainCharacter;
                    ctx.Teleport(attacker, Debug.DebugSpot.OpenArea);
                    PrepareCombatant(ctx, attacker, [ItemType.sword1, ItemType.pegasusBoots]);

                    target = ctx.GetOtherLivingCharacters().FirstOrDefault();
                    if (target == null) return;
                    ctx.ResetCharacter(target);
                    target.ChangeSectionDebug(attacker.section.name, attacker.pos.AddXY(RockPileTargetOffsetX, 0));
                    PrepareCombatant(ctx, target, []);
                    ctx.debug.forcedBotHeldInputs[target] = [];
                    wallPlaced = false;
                    dashed = false;
                },
                check: ctx =>
                {
                    if (target == null) return TestScenarioStatus.Fail("no CPU to fight, the match needs a cpuCount of at least 1");
                    Character attacker = ctx.mainCharacter;
                    CharState state = attacker.charState;
                    if (!wallPlaced && state is SpinAttackChargeState)
                    {
                        int attackerJ = attacker.pos.x.intVal / 8;
                        int targetJ = target.pos.x.intVal / 8;
                        if (targetJ - attackerJ < RockPileSize + 4) return TestScenarioStatus.Fail($"started the spin charge too close to the target to fit the wall ({targetJ - attackerJ} tiles)");
                        PlaceRockPileWall(ctx, attacker.section, target.pos.y.intVal / 8, (attackerJ + targetJ) / 2 - (RockPileSize / 2));
                        wallPlaced = true;
                    }
                    if (state is DashState && !wallPlaced) return TestScenarioStatus.Fail("dashed before starting a spin charge, so the scenario isn't testing letting go of one");
                    dashed |= state is DashState;
                    if (WasHurt(target))
                    {
                        if (!wallPlaced) return TestScenarioStatus.Fail("hit the target without starting a spin charge first");
                        return dashed ? TestScenarioStatus.Pass : TestScenarioStatus.Fail("hit the target without dashing, so the route isn't testing the rock pile");
                    }
                    return ctx.timedOut ? TestScenarioStatus.Fail($"didn't hit the target (wall placed: {wallPlaced}, dashed: {dashed}, state: {state.GetType().Name})") : TestScenarioStatus.Pending;
                },
                timeoutSeconds: DefaultTimeoutSeconds);
        }

        // A vertical wall RockPileSize tiles thick, centered on row centerI, with a rock pile filling its only gap
        static void PlaceRockPileWall(TestScenarioContext ctx, WorldSection section, int centerI, int leftJ)
        {
            int gapTopI = centerI - (RockPileSize / 2);
            ctx.PlaceTileClump(section, "RockPile", gapTopI, leftJ);
            for (int i = centerI - 16; i <= centerI + 16; i++)
            {
                if (i >= gapTopI && i < gapTopI + RockPileSize) continue;
                for (int j = leftJ; j < leftJ + RockPileSize; j++)
                {
                    ctx.PlaceTile(section, AroundWallTileId, i, j);
                }
            }
        }
        // Tile offsets (cols, rows) from the attacker's tile, forming a one tile thick horizontal wall between it and the target
        static List<IntPoint> GetThinWallTileOffsets()
        {
            List<IntPoint> wallTiles = [];
            for (int col = -6; col <= 6; col++)
            {
                wallTiles.Add(new IntPoint(col, -3));
            }
            return wallTiles;
        }

        const int LowHealth = CombatantHealth / 4;

        // Expect: low on health with a fight on but the target still far off, the bot holds the item key long enough to eat its fish before hitting it
        public TestScenario TestEatsFishBeforeFight()
        {
            Character? target = null;
            return new TestScenario(
                setup: ctx => target = SetUpEater(ctx, [ItemType.sword1, ItemType.bottledFish], targetOffsetX: 120),
                check: ctx =>
                {
                    if (target == null) return TestScenarioStatus.Fail("no CPU to fight, the match needs a cpuCount of at least 1");
                    if (HasEatenFish(ctx))
                    {
                        return ctx.elapsedFrames >= PlaytestFlags.ConsumeFrames ? TestScenarioStatus.Pass : TestScenarioStatus.Fail($"ate in {ctx.elapsedFrames} frames, without a full hold");
                    }
                    return WasHurt(target) ? TestScenarioStatus.Fail("hit the target without eating first") : TestScenarioStatus.Pending;
                },
                timeoutSeconds: DefaultTimeoutSeconds);
        }

        // Expect: a hit halfway through the hold, one that doesn't flinch so the bot stays idle, keeps the fish from being eaten. The bot then starts over
        // and eats it
        public TestScenario TestHitInterruptsEating()
        {
            Character? target = null;
            int heldFrames = 0;
            int? hitFrame = null;
            return new TestScenario(
                setup: ctx =>
                {
                    heldFrames = 0;
                    hitFrame = null;
                    target = SetUpEater(ctx, [ItemType.bottledFish], targetOffsetX: 120);
                    ctx.debug.forceBehaviorNode = ForceBehaviorNode.HoldPosition;
                },
                check: ctx =>
                {
                    if (target == null) return TestScenarioStatus.Fail("no CPU, the match needs a cpuCount of at least 1");
                    Character eater = ctx.mainCharacter;
                    if (HasEatenFish(ctx))
                    {
                        if (hitFrame is not int frame) return TestScenarioStatus.Fail("ate before the hit");
                        int framesSinceHit = ctx.elapsedFrames - frame;
                        return framesSinceHit >= PlaytestFlags.ConsumeFrames ? TestScenarioStatus.Pass : TestScenarioStatus.Fail($"ate {framesSinceHit} frames after the hit, which didn't interrupt it");
                    }
                    if (hitFrame == null && eater.input.IsHeld(Control.Item) && ++heldFrames == PlaytestFlags.ConsumeFrames / 2)
                    {
                        if (!eater.damagableComponent.ApplyDamage(Damagers.damagers[DamagerType.cactus], null, null)) return TestScenarioStatus.Fail("the hit didn't land");
                        hitFrame = ctx.elapsedFrames;
                    }
                    if (!ctx.timedOut) return TestScenarioStatus.Pending;
                    return TestScenarioStatus.Fail(hitFrame == null ? "never started eating" : "never ate after the hit");
                },
                timeoutSeconds: DefaultTimeoutSeconds);
        }

        // Expect: low on health with the target right next to it, the bot hits it rather than starting to eat
        public TestScenario TestFightsCloseEnemyInsteadOfEating()
        {
            Character? target = null;
            return new TestScenario(
                setup: ctx => target = SetUpEater(ctx, [ItemType.sword1, ItemType.bottledFish], targetOffsetX: 24),
                check: ctx =>
                {
                    if (target == null) return TestScenarioStatus.Fail("no CPU to fight, the match needs a cpuCount of at least 1");
                    if (HasEatenFish(ctx) || ctx.mainCharacter.input.IsHeld(Control.Item)) return TestScenarioStatus.Fail("started eating next to the target");
                    return WasHurt(target) ? TestScenarioStatus.Pass : TestScenarioStatus.Pending;
                },
                timeoutSeconds: DefaultTimeoutSeconds);
        }

        // Low on health, to the left of a target that stands still. Returns the target
        static Character? SetUpEater(TestScenarioContext ctx, List<ItemType?> items, int targetOffsetX)
        {
            Character eater = ctx.mainCharacter;
            ctx.Teleport(eater, Debug.DebugSpot.OpenArea);
            PrepareCombatant(ctx, eater, items);
            // A heal from the last scenario can still be adding over time
            eater.health.StopAddingOverTime();
            eater.health.value = LowHealth;

            Character? target = ctx.GetOtherLivingCharacters().FirstOrDefault();
            if (target == null) return null;
            ctx.ResetCharacter(target);
            target.ChangeSectionDebug(eater.section.name, eater.pos.AddXY(targetOffsetX, 0));
            PrepareCombatant(ctx, target, []);
            ctx.debug.forcedBotHeldInputs[target] = [];
            return target;
        }

        static bool HasEatenFish(TestScenarioContext ctx) => !ctx.mainCharacter.inventory.HasItem(ItemType.bottledFish);

        #endregion

        public override void ResetWorld(TestScenarioContext ctx)
        {
            ctx.debug.forcedBotHeldInputs.Clear();
            ctx.debug.forceBehaviorNode = ForceBehaviorNode.Combat;
            ctx.debug.forceBotDodgeChancePercent = null;
            ctx.debug.forceBotSpinChargeChancePercent = null;
            ctx.debug.forceBotDashAttackChancePercent = null;
            ctx.DestroyFieldItems();
        }

        // attackerItems and targetItems are inventory slots, null is an empty slot. The target is placed at the given offset from the attacker.
        // wallTileOffsets are tile offsets (x = cols, y = rows) from the attacker's tile, each set to wallTileId. tileClumpOffset is likewise where
        // tileClumpName's top left tile goes
        TestScenario CombatScenario(List<ItemType?> attackerItems, List<ItemType?> targetItems, int targetOffsetX, int targetOffsetY, bool passIfAttackerHit = false,
            int wallTileId = 0, List<IntPoint>? wallTileOffsets = null, bool passIfTargetStunned = false, bool failIfFirstSwordSwingMisses = false,
            string? tileClumpName = null, IntPoint tileClumpOffset = default, ForceBehaviorNode forceBehaviorNode = ForceBehaviorNode.Combat, bool targetStandsStill = false)
        {
            Character? target = null;

            return new TestScenario(
                setup: ctx =>
                {
                    ctx.debug.forceBehaviorNode = forceBehaviorNode;
                    Character attacker = ctx.mainCharacter;
                    ctx.Teleport(attacker, Debug.DebugSpot.OpenArea);
                    PrepareCombatant(ctx, attacker, attackerItems);

                    int attackerI = attacker.pos.y.intVal / 8;
                    int attackerJ = attacker.pos.x.intVal / 8;
                    if (tileClumpName != null)
                    {
                        ctx.PlaceTileClump(attacker.section, tileClumpName, attackerI + tileClumpOffset.y, attackerJ + tileClumpOffset.x);
                    }
                    if (wallTileOffsets != null)
                    {
                        foreach (IntPoint offset in wallTileOffsets)
                        {
                            ctx.PlaceTile(attacker.section, wallTileId, attackerI + offset.y, attackerJ + offset.x);
                        }
                    }

                    target = ctx.GetOtherLivingCharacters().FirstOrDefault();
                    if (target == null) return;
                    ctx.ResetCharacter(target);
                    target.ChangeSectionDebug(attacker.section.name, attacker.pos.AddXY(targetOffsetX, targetOffsetY));
                    PrepareCombatant(ctx, target, targetItems);
                    // No inputs at all, so it doesn't dodge
                    if (targetStandsStill) ctx.debug.forcedBotHeldInputs[target] = [];
                    ctx.debug.swordSwingCount = 0;
                },
                check: ctx =>
                {
                    if (target == null) return TestScenarioStatus.Fail("no CPU to fight, the match needs a cpuCount of at least 1");
                    if (WasHurt(target)) return TestScenarioStatus.Pass;
                    // A first swing that lands hurts the target during that swing, before a second one can start
                    if (failIfFirstSwordSwingMisses && ctx.debug.swordSwingCount > 1) return TestScenarioStatus.Fail("the first sword swing missed");
                    if (passIfAttackerHit && WasHurt(ctx.mainCharacter)) return TestScenarioStatus.Pass;
                    // Checked every frame and a stun lasts 60 frames, so it can't be missed
                    if (passIfTargetStunned && target.charState is StunState) return TestScenarioStatus.Pass;
                    return TestScenarioStatus.Pending;
                },
                timeoutSeconds: DefaultTimeoutSeconds);
        }

        static void PrepareCombatant(TestScenarioContext ctx, Character character, List<ItemType?> items)
        {
            ctx.SetInventory(character, items);
            character.health.maxValue = CombatantHealth;
            character.health.value = CombatantHealth;
            character.magic.value = character.magic.maxValue;
            character.arrows.value = CombatantArrows;
        }

        static bool WasHurt(Character character)
        {
            return !character.IsAlive() || character.health.value < CombatantHealth;
        }
    }
}
