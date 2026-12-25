namespace Royale2D
{
    // End-to-end scenarios for low health bots healing at fairy fountains (SeekFairyBN) and in beds (SeekBedBN). See TestScenarioRunner for
    // how to run them. The takeover bot starts hurt. Each fountain scenario uses up its fountain, so they use different caves. The bed
    // scenarios use the light world's your_house, whose bed is only open on its right side, and put the bed back each time since sleeping
    // uses it up. The one CPU stays frozen and parked outside until a scenario needs it
    public class BotFairyTestScenarios : TestScenarioSuite
    {
        const int DefaultTimeoutSeconds = 20;
        const int StartHealth = 4;
        const string CpuParkSpot = "251,25,main";
        const string HouseSectionName = "house/your_house";
        const string BedStartSpot = "20,15," + HouseSectionName;
        const int BedI = 8;
        const int BedJ = 7;

        public override string name => "botfairy";

        public override List<Func<TestScenario>> GetScenarios() =>
        [
            TestSeeksBigFairy,
            TestSeeksSmallFairies,
            TestSleepsUntilHealed,
            TestWakesForThreatWhenUnarmed,
            TestHopsOutAfterHit,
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
            debug.SetQuickStartFromCsv("24,16,cave/big_fairy_fountain2");
        }

        public override void ResetWorld(TestScenarioContext ctx)
        {
            ctx.debug.forcedBotHeldInputs.Clear();
            if (GetCpu(ctx) is not Character cpu) return;
            ctx.ResetCharacter(cpu);
            ctx.Teleport(cpu, CpuParkSpot);
            ctx.SetInventory(cpu, []);
            ctx.debug.forcedBotHeldInputs[cpu] = [];
        }

        static Character? GetCpu(TestScenarioContext ctx)
        {
            return ctx.GetOtherLivingCharacters().FirstOrDefault();
        }

        // Expect: walks up to the big fairy and touches it, which heals to full
        public TestScenario TestSeeksBigFairy()
        {
            return FairyScenario("24,16,cave/big_fairy_fountain2", ctx => ctx.mainCharacter.health.value >= ctx.mainCharacter.health.maxValue);
        }

        // Expect: walks up to the small fairies and picks one up
        public TestScenario TestSeeksSmallFairies()
        {
            return FairyScenario("25,16,cave/fairy_fountain1", ctx => ctx.mainCharacter.health.value > StartHealth);
        }

        TestScenario FairyScenario(string startSpot, Func<TestScenarioContext, bool> isHealed)
        {
            return new TestScenario(
                setup: ctx => SetUpHurtBot(ctx, startSpot, []),
                check: ctx =>
                {
                    if (!ctx.mainCharacter.IsAlive()) return TestScenarioStatus.Fail("Died");
                    if (isHealed(ctx)) return TestScenarioStatus.Pass;
                    return ctx.timedOut ? TestScenarioStatus.Fail($"Not healed, health {ctx.mainCharacter.health.value}/{ctx.mainCharacter.health.maxValue}") : TestScenarioStatus.Pending;
                },
                timeoutSeconds: DefaultTimeoutSeconds);
        }

        // Expect: walks around to the bed's open side, sleeps until healed to full, then hops back out. With the pegasus boots, so an action
        // press before reaching the bed would start a dash instead
        public TestScenario TestSleepsUntilHealed()
        {
            bool slept = false;
            return new TestScenario(
                setup: ctx =>
                {
                    slept = false;
                    SetUpBedScenario(ctx, [ItemType.pegasusBoots]);
                },
                check: ctx =>
                {
                    Character character = ctx.mainCharacter;
                    if (!character.IsAlive()) return TestScenarioStatus.Fail("Died");
                    slept |= character.charState is SleepState;
                    if (slept && character.charState is IdleState)
                    {
                        return character.health.value >= character.health.maxValue
                            ? TestScenarioStatus.Pass
                            : TestScenarioStatus.Fail($"Got up before healing, health {character.health.value}/{character.health.maxValue}");
                    }
                    if (!ctx.timedOut) return TestScenarioStatus.Pending;
                    return TestScenarioStatus.Fail(slept ? "Still in bed" : $"Never slept, health {character.health.value}/{character.health.maxValue}");
                },
                timeoutSeconds: DefaultTimeoutSeconds);
        }

        // Expect: with no weapon to fight with, still hops out of bed once the CPU walks into the house, before being hit
        public TestScenario TestWakesForThreatWhenUnarmed()
        {
            bool cpuArrived = false;
            return new TestScenario(
                setup: ctx =>
                {
                    cpuArrived = false;
                    SetUpBedScenario(ctx, []);
                },
                check: ctx =>
                {
                    Character character = ctx.mainCharacter;
                    if (GetCpu(ctx) is not Character cpu) return TestScenarioStatus.Fail("no CPU to wake the bot, the match needs a cpuCount of at least 1");
                    if (!character.IsAlive()) return TestScenarioStatus.Fail("Died");
                    if (!cpuArrived)
                    {
                        if (character.charState is SleepState)
                        {
                            cpuArrived = true;
                            ctx.Teleport(cpu, BedStartSpot);
                        }
                        return ctx.timedOut ? TestScenarioStatus.Fail("Never slept") : TestScenarioStatus.Pending;
                    }
                    if (character.charState is not SleepState) return TestScenarioStatus.Pass;
                    return ctx.timedOut ? TestScenarioStatus.Fail("Slept on with the CPU in the house") : TestScenarioStatus.Pending;
                },
                timeoutSeconds: DefaultTimeoutSeconds);
        }

        // Expect: knocked out of sleep by a sword hit, left standing in the used bed, then hops out of it once the hurt ends. The CPU is the
        // attacker but stays parked outside, so being close doesn't wake the bot first. The recoil pushes down into the bed's walled off side
        public TestScenario TestHopsOutAfterHit()
        {
            // Hits resolve later in the frame, so this gives it a few
            const int KnockOutFrames = 5;
            int? hitFrame = null;
            bool hoppedOut = false;
            return new TestScenario(
                setup: ctx =>
                {
                    hitFrame = null;
                    hoppedOut = false;
                    SetUpBedScenario(ctx, []);
                },
                check: ctx =>
                {
                    Character character = ctx.mainCharacter;
                    if (GetCpu(ctx) is not Character cpu) return TestScenarioStatus.Fail("no CPU to attack with, the match needs a cpuCount of at least 1");
                    if (!character.IsAlive()) return TestScenarioStatus.Fail("Died");
                    if (hitFrame is not int frame)
                    {
                        if (character.charState is SleepState)
                        {
                            hitFrame = ctx.elapsedFrames;
                            character.damagableComponent.ApplyDamage(Damagers.damagers[DamagerType.sword1], cpu, null, FdPoint.FromXY(0, 1));
                        }
                        return ctx.timedOut ? TestScenarioStatus.Fail("Never slept") : TestScenarioStatus.Pending;
                    }
                    if (character.charState is SleepState && ctx.elapsedFrames - frame > KnockOutFrames) return TestScenarioStatus.Fail("the hit didn't knock it out of sleep");
                    hoppedOut |= character.charState is BedHopState { hopIn: false };
                    if (character.charState is IdleState && character.GetBed() == null && !IsInBedRect(character))
                    {
                        return hoppedOut ? TestScenarioStatus.Pass : TestScenarioStatus.Fail($"Left the bed without hopping out, at {character.pos.x.intVal},{character.pos.y.intVal}");
                    }
                    return ctx.timedOut
                        ? TestScenarioStatus.Fail($"Still in or on the bed, {character.charState.GetType().Name} at {character.pos.x.intVal},{character.pos.y.intVal}")
                        : TestScenarioStatus.Pending;
                },
                timeoutSeconds: DefaultTimeoutSeconds);
        }

        static bool IsInBedRect(Character character)
        {
            int x = character.pos.x.intVal;
            int y = character.pos.y.intVal;
            return x >= BedJ * 8 && x < (BedJ + 4) * 8 && y >= BedI * 8 && y < (BedI + 3) * 8;
        }

        static void SetUpBedScenario(TestScenarioContext ctx, List<ItemType?> items)
        {
            WorldSection house = ctx.world.sections.First(section => section.name == HouseSectionName);
            ctx.PlaceTileClump(house, "Bed", BedI, BedJ);
            SetUpHurtBot(ctx, BedStartSpot, items);
            // Bots only seek a bed with no fairy fountain in reach, and one is from the house
            foreach (NavMeshNode fountainNode in ctx.world.navMesh.fairyNodes)
            {
                ctx.mainCharacter.bot!.seekFairyBNEligibility.MarkFailed(fountainNode);
            }
        }

        static void SetUpHurtBot(TestScenarioContext ctx, string startSpot, List<ItemType?> items)
        {
            Character character = ctx.mainCharacter;
            ctx.Teleport(character, startSpot);
            ctx.ResetCharacter(character);
            ctx.SetInventory(character, items);
            // A heal from the last scenario, i.e. a fairy's, can still be adding over time
            character.health.StopAddingOverTime();
            character.health.value = StartHealth;
        }
    }
}
