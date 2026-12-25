using System.Diagnostics;
using Shared;

namespace Royale2D
{
    // Runs in the process launched with ROYALE2D_MATCH_TESTS set, without a window, and launches the game processes for each test. See MatchTestRunner
    public static class MatchTestOrchestrator
    {
        // Returns the exit code, or null if this process wasn't launched to run match tests (or to measure bot stuckness, see
        // BotStuckOrchestrator, or to review bot deaths, see BotDeathOrchestrator)
        public static int? TryRun(string[] args)
        {
            if (BotStuckOrchestrator.TryRun(args) is int botStuckExitCode) return botStuckExitCode;
            if (BotDeathOrchestrator.TryRun(args) is int botDeathExitCode) return botDeathExitCode;
            if (args.Length > 0) return null;
            string? value = Environment.GetEnvironmentVariable(MatchTestRunner.EnvVar);
            if (!value.IsSet()) return null;

            (string suiteName, int firstIndex, int lastIndex) = TestScenarioRunner.ParseSuiteAndRange(MatchTestRunner.EnvVar, value!,
                name => MatchTestSuite.Find(name)?.GetTests().Count, MatchTestSuite.all.Select(s => s.name));
            MatchTestSuite suite = MatchTestSuite.Find(suiteName)!;
            List<Func<MatchTest>> factories = suite.GetTests();

            string logPrefix = $"[MatchTest:{suite.name}]";
            List<string> failures = [];
            for (int i = firstIndex; i <= lastIndex; i++)
            {
                string testName = factories[i].Method.Name;
                string label = $"{i + 1}/{factories.Count} {testName}";
                Logger.Log($"{logPrefix} START {label}");

                string? failure = RunTest(factories[i](), testName);
                if (failure == null)
                {
                    Logger.Log($"{logPrefix} PASS {label}");
                }
                else
                {
                    Logger.Log($"{logPrefix} FAIL {label}: {failure}");
                    failures.Add(testName);
                }
            }

            int count = lastIndex - firstIndex + 1;
            string failedText = failures.Count > 0 ? $", failed: {string.Join(", ", failures)}" : "";
            Logger.Log($"{logPrefix} DONE {count - failures.Count}/{count} passed{failedText}");
            return failures.Count > 0 ? 1 : 0;
        }

        // Returns null if every process exited as expected, otherwise why not
        static string? RunTest(MatchTest test, string testName)
        {
            string exePath = Environment.ProcessPath ?? Path.Combine(AppContext.BaseDirectory, Versions.ExeName + ".exe");
            List<Process> processes = [];
            for (int i = 0; i < test.playerCount; i++)
            {
                processes.Add(StartProcess(exePath, CreateLaunchArgs(test, testName, i, automated: true), $"[P{i}] "));
            }

            List<string> failures = [];
            long deadlineTicks = Stopwatch.GetTimestamp() + test.wallClockTimeoutSeconds * Stopwatch.Frequency;
            foreach (Process process in processes)
            {
                int remainingMs = (int)Math.Max(0, (deadlineTicks - Stopwatch.GetTimestamp()) * 1000 / Stopwatch.Frequency);
                process.WaitForExit(remainingMs);
            }

            if (processes.Any(p => !p.HasExited))
            {
                failures.Add($"timed out after {test.wallClockTimeoutSeconds}s of wall clock time");
                foreach (Process process in processes.Where(p => !p.HasExited))
                {
                    process.Kill(entireProcessTree: true);
                }
            }

            for (int i = 0; i < processes.Count; i++)
            {
                // Waits for the redirected output to finish flushing
                processes[i].WaitForExit();
                if (processes[i].ExitCode != 0)
                {
                    failures.Add($"P{i} exited with code {processes[i].ExitCode}");
                }
                processes[i].Dispose();
            }

            return failures.Count > 0 ? string.Join("; ", failures) : null;
        }

        // Player 0 hosts, the rest join as clients
        public static EngineLaunchArgs CreateLaunchArgs(MatchTest test, string testName, int playerIndex, bool automated)
        {
            (int x, int y, uint width, uint height) windowRect = Debug.GetGridWindowRect(playerIndex, test.playerCount);
            return new EngineLaunchArgs
            {
                QuickStartType = playerIndex == 0 ? QuickStartType.Host : QuickStartType.Client,
                CpuCount = test.cpuCount,
                AutoStartPlayerCount = playerIndex == 0 ? test.playerCount : 0,
                WindowX = windowRect.x,
                WindowY = windowRect.y,
                WindowWidth = windowRect.width,
                WindowHeight = windowRect.height,
                MatchTestName = testName,
                PlayerIndex = playerIndex,
                MatchTestAutomated = automated,
            };
        }

        // Prints the process's output with outputPrefix, and also passes each line (without the prefix) to onLine
        public static Process StartProcess(string exePath, EngineLaunchArgs launchArgs, string outputPrefix, Action<string>? onLine = null)
        {
            ProcessStartInfo startInfo = new ProcessStartInfo
            {
                FileName = exePath,
                WorkingDirectory = Path.GetDirectoryName(exePath)!,
                UseShellExecute = false,
                RedirectStandardOutput = true,
                RedirectStandardError = true,
            };
            startInfo.ArgumentList.Add(JsonHelpers.SerializeToJson(launchArgs));
            startInfo.Environment.Remove(MatchTestRunner.EnvVar);
            startInfo.Environment.Remove(TestScenarioRunner.EnvVar);
            startInfo.Environment.Remove(BotStuckOrchestrator.EnvVar);
            startInfo.Environment.Remove(BotDeathOrchestrator.EnvVar);

            Process process = new Process { StartInfo = startInfo };
            process.OutputDataReceived += (_, e) =>
            {
                if (e.Data == null) return;
                Console.WriteLine(outputPrefix + e.Data);
                onLine?.Invoke(e.Data);
            };
            process.ErrorDataReceived += (_, e) => { if (e.Data != null) Console.WriteLine(outputPrefix + e.Data); };
            process.Start();
            process.BeginOutputReadLine();
            process.BeginErrorReadLine();
            return process;
        }
    }
}
