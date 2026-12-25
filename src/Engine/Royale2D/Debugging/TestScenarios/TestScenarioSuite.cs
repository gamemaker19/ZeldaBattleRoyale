namespace Royale2D
{
    // A group of scenarios that share a match setup, run by TestScenarioRunner
    public abstract class TestScenarioSuite
    {
        public static readonly List<TestScenarioSuite> all = [new BotInventoryTestScenarios(), new BotCombatTestScenarios(), new BotFairyTestScenarios(), new BotFarmTestScenarios(), new BotSwimTestScenarios(), new BotBombWallTestScenarios(), new BotRockPileTestScenarios(), new BotCrystalTestScenarios(), new BotClingTestScenarios(), new JostleTestScenarios(), new CuccoThrowTestScenarios()];

        // Used to pick the suite from the ROYALE2D_TEST_SCENARIOS environment variable, and in log lines
        public abstract string name { get; }

        // In run order. Each is called on every reset to make a fresh TestScenario, and its method name is the scenario's name in logs
        public abstract List<Func<TestScenario>> GetScenarios();

        // Match level debug settings (quick start, bot count, etc), applied once before the match starts
        public abstract void ConfigureMatch(Debug debug);

        // Suite wide cleanup before each scenario's setup, i.e. removing what the last scenario left in the world
        public virtual void ResetWorld(TestScenarioContext ctx)
        {
        }

        public static TestScenarioSuite? Find(string name)
        {
            return all.FirstOrDefault(suite => suite.name.Equals(name, StringComparison.OrdinalIgnoreCase));
        }
    }
}
