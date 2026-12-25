using System.Diagnostics;
using System.Globalization;
using Shared;

namespace Royale2D
{
    // Runs in the process launched with ROYALE2D_BOT_STUCK set, without a window. Launches one fresh game process per run, one after
    // another (see BotStuckRunner), and logs a SUMMARY of their RESULT lines. Exits 0, or 1 if any run crashed, hung or didn't report
    public static class BotStuckOrchestrator
    {
        public const string EnvVar = "ROYALE2D_BOT_STUCK";
        const string LogPrefix = BotStuckRunner.LogPrefix;
        // Generous, since how fast a run fast forwards depends on the machine and bot count
        const int WallClockSecondsPerWorldSecond = 3;
        const int WallClockExtraSeconds = 90;

        // Returns the exit code, or null if this process wasn't launched to measure bot stuckness
        public static int? TryRun(string[] args)
        {
            if (args.Length > 0) return null;
            string? value = Environment.GetEnvironmentVariable(EnvVar);
            if (!value.IsSet()) return null;

            BotStuckConfig config = BotStuckConfig.Parse(value!);
            string exePath = Environment.ProcessPath ?? Path.Combine(AppContext.BaseDirectory, Versions.ExeName + ".exe");
            List<Dictionary<string, double>> results = [];
            List<string> failures = [];

            for (int runIndex = 0; runIndex < config.runs; runIndex++)
            {
                EngineLaunchArgs launchArgs = new()
                {
                    QuickStartType = QuickStartType.Offline,
                    CpuCount = config.bots,
                    BotStuckSettings = value,
                    BotStuckRunIndex = runIndex,
                };

                Dictionary<string, double>? result = null;
                Process process = MatchTestOrchestrator.StartProcess(exePath, launchArgs, $"[R{runIndex + 1}] ", line =>
                {
                    string resultPrefix = $"{LogPrefix} RESULT ";
                    if (line.StartsWith(resultPrefix)) result = ParseResult(line.Substring(resultPrefix.Length));
                });

                int capMs = ((config.seconds + 30) * WallClockSecondsPerWorldSecond + WallClockExtraSeconds) * 1000;
                if (!process.WaitForExit(capMs))
                {
                    process.Kill(entireProcessTree: true);
                    failures.Add($"run {runIndex + 1} timed out");
                }
                process.WaitForExit();

                if (process.ExitCode != 0) failures.Add($"run {runIndex + 1} exited with code {process.ExitCode}");
                else if (result == null) failures.Add($"run {runIndex + 1} didn't log a RESULT");
                else results.Add(result);
                process.Dispose();
            }

            LogSummary(results);
            if (failures.Count > 0) Logger.Log($"{LogPrefix} FAILURES {string.Join("; ", failures)}");
            return failures.Count > 0 ? 1 : 0;
        }

        static Dictionary<string, double> ParseResult(string text)
        {
            Dictionary<string, double> result = [];
            foreach (string pair in text.Split(' ', StringSplitOptions.RemoveEmptyEntries))
            {
                string[] keyValue = pair.Split('=');
                if (keyValue.Length == 2 && double.TryParse(keyValue[1], NumberStyles.Float, CultureInfo.InvariantCulture, out double number))
                {
                    result[keyValue[0]] = number;
                }
            }
            return result;
        }

        static void LogSummary(List<Dictionary<string, double>> results)
        {
            if (results.Count == 0)
            {
                Logger.Log($"{LogPrefix} SUMMARY no runs reported");
                return;
            }

            List<double> rates = results.Select(r => r.GetValueOrDefault("per10BotMin")).ToList();
            double mean = rates.Average();
            double stddev = Math.Sqrt(rates.Sum(rate => (rate - mean) * (rate - mean)) / rates.Count);
            double incidents = results.Sum(r => r.GetValueOrDefault("incidents"));
            double botMinutes = results.Sum(r => r.GetValueOrDefault("botMinutes"));
            double pooled = botMinutes > 0 ? incidents / botMinutes * 10 : 0;

            string typeMeans = string.Join(" ", Enum.GetValues<BotStuckType>()
                .Select(type => $"{type}={BotStuckReport.F(results.Average(r => r.GetValueOrDefault(type.ToString())))}"));
            Logger.Log($"{LogPrefix} SUMMARY runs={results.Count} per10BotMin mean={BotStuckReport.F(mean)} stddev={BotStuckReport.F(stddev)} " +
                $"min={BotStuckReport.F(rates.Min())} max={BotStuckReport.F(rates.Max())} pooled={BotStuckReport.F(pooled)} " +
                $"perRun=[{string.Join(", ", rates.Select(BotStuckReport.F))}] meanIncidentsPerRun: {typeMeans}");
        }
    }
}
