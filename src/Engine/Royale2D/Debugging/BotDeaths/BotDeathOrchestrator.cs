using System.Diagnostics;
using Shared;

namespace Royale2D
{
    // Runs in the process launched with ROYALE2D_BOT_DEATHS set, without a window. Launches one fresh game process per match, one after
    // another (see BotDeathRunner), and logs a SUMMARY of their RESULT lines. Exits 0, or 1 if any match crashed, hung or didn't report
    public static class BotDeathOrchestrator
    {
        public const string EnvVar = "ROYALE2D_BOT_DEATHS";
        const string LogPrefix = BotDeathRunner.LogPrefix;
        // Generous, since how fast a match fast forwards depends on the machine and bot count
        const int WallClockSecondsPerWorldSecond = 2;
        const int WallClockExtraSeconds = 120;

        // Returns the exit code, or null if this process wasn't launched to review bot deaths
        public static int? TryRun(string[] args)
        {
            if (args.Length > 0) return null;
            string? value = Environment.GetEnvironmentVariable(EnvVar);
            if (!value.IsSet()) return null;

            BotDeathConfig config = BotDeathConfig.Parse(value!);
            string exePath = Environment.ProcessPath ?? Path.Combine(AppContext.BaseDirectory, Versions.ExeName + ".exe");
            List<string> reports = [];
            List<string> failures = [];
            int flaggedMatches = 0;
            int flaggedIncidents = 0;

            for (int matchIndex = 0; matchIndex < config.matches; matchIndex++)
            {
                EngineLaunchArgs launchArgs = new()
                {
                    QuickStartType = QuickStartType.Offline,
                    CpuCount = config.bots,
                    BotDeathSettings = value,
                    BotDeathMatchIndex = matchIndex,
                };

                string? resultLine = null;
                Process process = MatchTestOrchestrator.StartProcess(exePath, launchArgs, $"[M{matchIndex + 1}] ", line =>
                {
                    string resultPrefix = $"{LogPrefix} RESULT ";
                    if (line.StartsWith(resultPrefix)) resultLine = line.Substring(resultPrefix.Length);
                });

                int capMs = (config.minutes * 60 * WallClockSecondsPerWorldSecond + WallClockExtraSeconds) * 1000;
                if (!process.WaitForExit(capMs))
                {
                    process.Kill(entireProcessTree: true);
                    failures.Add($"match {matchIndex + 1} timed out");
                }
                process.WaitForExit();

                if (process.ExitCode != 0) failures.Add($"match {matchIndex + 1} exited with code {process.ExitCode}");
                else if (resultLine == null) failures.Add($"match {matchIndex + 1} didn't log a RESULT");
                else
                {
                    int flagged = ParseInt(resultLine, "flagged");
                    flaggedIncidents += flagged;
                    if (flagged > 0) flaggedMatches++;
                    // The report path can have spaces, so it's last and runs to the end of the line
                    int reportIndex = resultLine.IndexOf("report=", StringComparison.Ordinal);
                    string report = reportIndex >= 0 ? resultLine.Substring(reportIndex + "report=".Length) : "none";
                    if (report != "none") reports.Add($"match {matchIndex + 1} ({flagged} flagged): {report}");
                }
                process.Dispose();
            }

            Logger.Log($"{LogPrefix} SUMMARY matches={config.matches} flaggedMatches={flaggedMatches} flaggedIncidents={flaggedIncidents}");
            foreach (string report in reports) Logger.Log($"{LogPrefix} REPORT {report}");
            if (failures.Count > 0) Logger.Log($"{LogPrefix} FAILURES {string.Join("; ", failures)}");
            return failures.Count > 0 ? 1 : 0;
        }

        static int ParseInt(string text, string key)
        {
            foreach (string pair in text.Split(' ', StringSplitOptions.RemoveEmptyEntries))
            {
                string[] keyValue = pair.Split('=');
                if (keyValue.Length == 2 && keyValue[0] == key && int.TryParse(keyValue[1], out int value)) return value;
            }
            return 0;
        }
    }
}
