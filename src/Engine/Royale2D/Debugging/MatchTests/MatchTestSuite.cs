namespace Royale2D
{
    // A group of online match tests, run by MatchTestOrchestrator
    public abstract class MatchTestSuite
    {
        public static readonly List<MatchTestSuite> all = [new OnlineMatchTests(), new OnlinePerfMatchTests()];

        // Used to pick the suite from the ROYALE2D_MATCH_TESTS environment variable, and in log lines
        public abstract string name { get; }

        // In run order. Each method's name is the test's name in logs and in EngineLaunchArgs.MatchTestName
        public abstract List<Func<MatchTest>> GetTests();

        public static MatchTestSuite? Find(string name)
        {
            return all.FirstOrDefault(suite => suite.name.Equals(name, StringComparison.OrdinalIgnoreCase));
        }

        public static Func<MatchTest>? FindTest(string testName)
        {
            foreach (MatchTestSuite suite in all)
            {
                Func<MatchTest>? factory = suite.GetTests().FirstOrDefault(f => f.Method.Name == testName);
                if (factory != null) return factory;
            }
            return null;
        }
    }
}
