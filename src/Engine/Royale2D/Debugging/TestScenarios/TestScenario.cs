namespace Royale2D
{
    // One test case. Suites make a new one on every reset, so any state its setup and check share starts fresh each run
    public class TestScenario
    {
        // Puts the world into the scenario's starting state, in place in the running match
        public readonly Action<TestScenarioContext> setup;
        // Called every frame while the scenario runs. Returning Pending at the timeout fails the scenario
        public readonly Func<TestScenarioContext, TestScenarioStatus> check;
        public readonly int timeoutSeconds;

        public TestScenario(Action<TestScenarioContext> setup, Func<TestScenarioContext, TestScenarioStatus> check, int timeoutSeconds)
        {
            this.setup = setup;
            this.check = check;
            this.timeoutSeconds = timeoutSeconds;
        }
    }

    public enum TestScenarioOutcome
    {
        Pending,
        Pass,
        Fail
    }

    public readonly struct TestScenarioStatus
    {
        public readonly TestScenarioOutcome outcome;
        public readonly string failure;

        TestScenarioStatus(TestScenarioOutcome outcome, string failure)
        {
            this.outcome = outcome;
            this.failure = failure;
        }

        public static TestScenarioStatus Pending => new(TestScenarioOutcome.Pending, "");
        public static TestScenarioStatus Pass => new(TestScenarioOutcome.Pass, "");
        public static TestScenarioStatus Fail(string failure) => new(TestScenarioOutcome.Fail, failure);

        // Passes if there are no failures, otherwise fails with all of them
        public static TestScenarioStatus FromFailures(List<string> failures)
        {
            return failures.Count == 0 ? Pass : Fail(string.Join("; ", failures));
        }
    }
}
