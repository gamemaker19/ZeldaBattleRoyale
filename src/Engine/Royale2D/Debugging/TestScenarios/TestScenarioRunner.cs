using SFML.Window;
using Shared;

namespace Royale2D
{
    // SPEC OVERVIEW
    // Goal of this class is to run automated end-to-end tests of bots & emergent behavior that are agentic-friendly. Most of them test bots because unlike a "regular" bug,
    // bot bugs can't be verified by a human manully with inputs AND because bot behavior by nature is very sensitive to changes in code/config stemming from constant bot improvements.
    // The rest test other emergent behavior: things that come out of many systems interacting, so they regress easily and are hard to reason about without playing them.
    //
    // TECHNICAL DETAILS
    // It runs a TestScenarioSuite end to end inside a single match, resetting the world in place between scenarios instead of restarting, so they run faster.
    // Scenarios are driven by the main character's bot takeover: press F10 to turn it on, which starts the run. In match, Home resets the
    // current scenario and Delete / Insert reset into the next / previous one. Each run logs a line starting with [TestScenario:<suite>]
    // with PASS or FAIL.
    // Auto run turns takeover on by itself, goes through a range of scenarios fast forwarded (uncapped FPS), and logs a summary at the end.
    // Checks count world frames, so fast forwarding doesn't change results.
    // For agents: set the ROYALE2D_TEST_SCENARIOS environment variable to auto run a suite and exit when done, whatever test the Debug
    // constructor would otherwise pick. From the game's bin folder (i.e. bin/Debug/net10.0-windows7.0):
    //   ROYALE2D_TEST_SCENARIOS=botinventory       runs every bot inventory scenario
    //   ROYALE2D_TEST_SCENARIOS=botinventory:4     runs scenario 4 only
    //   ROYALE2D_TEST_SCENARIOS=botcombat:1-3      runs scenarios 1 to 3
    // Scenario numbers are 1-based, as in the log lines. The exit code is 0 if every scenario passed, 1 if any failed.
    // Auto runs turn bot logs off, so the output is mostly the scenario lines. To troubleshoot a failing scenario, make whatever temporary
    // changes help (i.e. turning bot logs back on, extra logging anywhere in the code), then revert them once done.
    public class TestScenarioRunner
    {
        public const string EnvVar = "ROYALE2D_TEST_SCENARIOS";

        readonly Debug debug;
        readonly TestScenarioSuite suite;
        readonly List<Func<TestScenario>> scenarioFactories;
        readonly string logPrefix;
        readonly int lastIndex;
        readonly bool exitWhenDone;
        int index;
        bool autoRun;

        TestScenarioContext? ctx;
        TestScenario? scenario;
        int? startFrame;
        bool finished;
        readonly System.Diagnostics.Stopwatch wallClock = new();
        int autoRunCount;
        readonly List<string> autoRunFailures = [];

        public bool isAutoRunning => autoRun;

        // firstIndex and lastIndex are 0-based and inclusive. Applies the suite's match settings, so construct it before the match starts
        public TestScenarioRunner(Debug debug, TestScenarioSuite suite, int firstIndex, int lastIndex, bool autoRun, bool exitWhenDone)
        {
            this.debug = debug;
            this.suite = suite;
            scenarioFactories = suite.GetScenarios();
            logPrefix = $"[TestScenario:{suite.name}]";
            index = firstIndex;
            this.lastIndex = lastIndex;
            this.autoRun = autoRun;
            this.exitWhenDone = exitWhenDone;
            suite.ConfigureMatch(debug);
            if (autoRun) debug.logBotStories = false;
        }

        // Returns null if the environment variable isn't set
        public static TestScenarioRunner? TryCreateFromEnvVar(Debug debug)
        {
            string? value = Environment.GetEnvironmentVariable(EnvVar);
            if (!value.IsSet()) return null;

            (string suiteName, int firstIndex, int lastIndex) = ParseSuiteAndRange(EnvVar, value!,
                name => TestScenarioSuite.Find(name)?.GetScenarios().Count, TestScenarioSuite.all.Select(s => s.name));
            TestScenarioSuite suite = TestScenarioSuite.Find(suiteName)!;
            return new TestScenarioRunner(debug, suite, firstIndex, lastIndex, autoRun: true, exitWhenDone: true);
        }

        // Parses <suite>, <suite>:<n> or <suite>:<a>-<b> (1-based) into 0-based inclusive indices. getScenarioCount returns null if no suite has that name
        public static (string suiteName, int firstIndex, int lastIndex) ParseSuiteAndRange(string envVar, string value, Func<string, int?> getScenarioCount, IEnumerable<string> suiteNames)
        {
            string[] suiteAndRange = value.Split(':', StringSplitOptions.TrimEntries);
            string suiteName = suiteAndRange[0];
            int count = getScenarioCount(suiteName)
                ?? throw new ArgumentException($"{envVar}: no suite named \"{suiteName}\". Suites: {string.Join(", ", suiteNames)}");

            int first = 1;
            int last = count;
            if (suiteAndRange.Length > 1)
            {
                string[] pieces = suiteAndRange[1].Split('-', StringSplitOptions.TrimEntries);
                if (suiteAndRange.Length > 2 || pieces.Length > 2
                    || !int.TryParse(pieces[0], out first)
                    || !int.TryParse(pieces[^1], out last)
                    || first < 1 || last > count || first > last)
                {
                    throw new ArgumentException($"{envVar} must be <suite>, <suite>:<n> or <suite>:<a>-<b> with numbers between 1 and {count}, i.e. {suiteName}:4 or {suiteName}:1-6. Was \"{value}\".");
                }
            }

            return (suiteName, first - 1, last - 1);
        }

        public void Update(World world)
        {
            Character? chr = world.mainCharacter;
            if (chr == null || chr.isDestroyed) return;

            // Reset once at the start of each match, so the world only holds what this scenario sets up
            if (ctx == null || ctx.world != world)
            {
                ctx = new TestScenarioContext(world, debug, chr);
                Reset();
                return;
            }

            int indexInc;
            if (Game.input.IsKeyPressed(Keyboard.Key.Home)) indexInc = 0;
            else if (Game.input.IsKeyPressed(Keyboard.Key.Delete)) indexInc = 1;
            else if (Game.input.IsKeyPressed(Keyboard.Key.Insert)) indexInc = -1;
            else
            {
                UpdateCheck();
                return;
            }

            int count = scenarioFactories.Count;
            index = (index + indexInc + count) % count;
            Reset();
        }

        // Puts the world back into the current scenario's starting setup in place, without restarting the match
        void Reset()
        {
            TestScenarioContext ctx = this.ctx!;
            Character chr = ctx.mainCharacter;

            // Turn takeover off first, so the old bot releases what it reserved before its targets are destroyed
            if (chr.botTakeover) chr.ToggleBotTakeover();

            ctx.RestorePlacedTiles();
            suite.ResetWorld(ctx);
            ctx.ResetCharacter(chr);
            scenario = scenarioFactories[index]();
            scenario.setup(ctx);

            startFrame = null;
            finished = false;
            wallClock.Restart();

            string label = GetLabel();
            Logger.Log($"{logPrefix} START {label}");
            ctx.world.hud.SetAlert1(label, 180);

            if (autoRun) chr.ToggleBotTakeover();
        }

        // The scenario's clock starts when takeover turns on, and restarts if it's turned off and on again before the scenario finishes
        void UpdateCheck()
        {
            TestScenarioContext ctx = this.ctx!;
            Character chr = ctx.mainCharacter;
            if (finished || scenario == null) return;

            if (!chr.botTakeover)
            {
                startFrame = null;
                return;
            }

            startFrame ??= ctx.world.frameNum;
            ctx.elapsedFrames = ctx.world.frameNum - startFrame.Value;
            ctx.timedOut = ctx.elapsedFrames >= scenario.timeoutSeconds * 60;

            TestScenarioStatus status = scenario.check(ctx);
            if (status.outcome == TestScenarioOutcome.Pending)
            {
                if (!ctx.timedOut) return;
                status = TestScenarioStatus.Fail($"timed out after {scenario.timeoutSeconds}s");
            }

            finished = true;
            string label = GetLabel();
            bool passed = status.outcome == TestScenarioOutcome.Pass;
            // Sim time is what fast forwarding has to get through, wall time what the run actually cost
            string timeText = $"({ctx.elapsedFrames / 60f:0.0}s sim, {wallClock.ElapsedMilliseconds}ms wall)";
            Logger.Log(passed ? $"{logPrefix} PASS {label} {timeText}" : $"{logPrefix} FAIL {label} {timeText}: {status.failure}");
            ctx.world.hud.SetAlert1($"{(passed ? "PASS" : "FAIL")} {label}", 180);

            if (!autoRun) return;

            autoRunCount++;
            if (!passed) autoRunFailures.Add(scenarioFactories[index].Method.Name);

            if (index < lastIndex)
            {
                index++;
                Reset();
                return;
            }

            autoRun = false;
            int passCount = autoRunCount - autoRunFailures.Count;
            string failedText = autoRunFailures.Count > 0 ? $", failed: {string.Join(", ", autoRunFailures)}" : "";
            Logger.Log($"{logPrefix} DONE {passCount}/{autoRunCount} passed{failedText}");
            if (chr.botTakeover) chr.ToggleBotTakeover();

            if (exitWhenDone)
            {
                Environment.Exit(autoRunFailures.Count > 0 ? 1 : 0);
            }
        }

        string GetLabel()
        {
            return $"{index + 1}/{scenarioFactories.Count} {scenarioFactories[index].Method.Name}";
        }
    }
}
