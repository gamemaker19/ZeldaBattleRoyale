using System.Text;
using System.Text.RegularExpressions;
using Microsoft.Diagnostics.Tracing.Etlx;
using Shared;

namespace DiagsessionCommon;

// The shared command line and report flow for the diagsession analyzer tools:
//   <tool> [path] [--include <substring>]... [--exclude <substring>]... [--from <seconds>] [--to <seconds>]
// path is a .diagsession file, an already-extracted diagsession folder, or a direct .etl file. Without one, defaults to the
// most recently modified .diagsession in PathConstants.diagsessionsFolderPath.
// --include/--exclude/--from/--to add a "Custom filter" view of only the stacks with (or without) a frame containing that text,
// within that range of trace time (seconds as in the reports' timelines), i.e. to break down one spike seen in a timeline
// Prints the report to stdout and also writes it to <input-name>.<reportSuffix>.txt next to the input
public static partial class AnalyzerRunner
{
    public static int Run(string[] args, string toolName, string reportSuffix, Func<TraceLog, List<StackView>, string> buildTraceReport)
    {
        string defaultSearchDir = PathConstants.diagsessionsFolderPath.fullPath;

        string? argPath = null;
        List<string> customIncludes = [];
        List<string> customExcludes = [];
        double? fromSeconds = null;
        double? toSeconds = null;
        for (int i = 0; i < args.Length; i++)
        {
            if ((args[i] == "--include" || args[i] == "--exclude") && i + 1 < args.Length)
            {
                (args[i] == "--include" ? customIncludes : customExcludes).Add(args[i + 1]);
                i++;
            }
            else if ((args[i] == "--from" || args[i] == "--to") && i + 1 < args.Length && double.TryParse(args[i + 1], out double seconds))
            {
                if (args[i] == "--from") fromSeconds = seconds;
                else toSeconds = seconds;
                i++;
            }
            else if (args[i].StartsWith("--"))
            {
                Console.Error.WriteLine($"Unknown or incomplete option: {args[i]}");
                return 1;
            }
            else
            {
                argPath = args[i];
            }
        }

        string? inputPath = argPath ?? FindMostRecentDiagsession(defaultSearchDir);
        if (inputPath == null)
        {
            Console.Error.WriteLine($"Usage: {toolName} [path to .diagsession file, extracted diagsession folder, or .etl file] [--include <substring>]... [--exclude <substring>]... [--from <seconds>] [--to <seconds>]");
            Console.Error.WriteLine($"(no path given, and no .diagsession file found in {defaultSearchDir})");
            return 1;
        }

        DiagsessionContents contents = DiagsessionLocator.Resolve(inputPath);
        if (contents.etlFiles.Count == 0)
        {
            Console.Error.WriteLine($"No .etl files found under: {inputPath}");
            return 1;
        }

        StringBuilder report = new();
        report.AppendLine($"# {toolName} report: {Path.GetFileName(inputPath)}");
        report.AppendLine();

        if (contents.resourceDescriptions.Count > 0)
        {
            report.AppendLine("## Capture contents");
            report.AppendLine();
            foreach (string line in contents.resourceDescriptions)
            {
                report.AppendLine($"- {line}");
            }
            report.AppendLine();
        }

        foreach (string etlPath in contents.etlFiles)
        {
            // Fresh views per trace, since the steady state view's start time is worked out per trace
            List<StackView> views = [StackView.All(), StackView.SteadyState()];
            if (customIncludes.Count > 0 || customExcludes.Count > 0 || fromSeconds != null || toSeconds != null)
            {
                views.Add(StackView.Custom(customIncludes, customExcludes, fromSeconds, toSeconds));
            }

            report.AppendLine($"# Trace: {Path.GetFileName(etlPath)}");
            report.AppendLine();

            using TraceLog traceLog = TraceLog.OpenOrConvert(etlPath);
            TimeSpan duration = traceLog.SessionEndTime - traceLog.SessionStartTime;
            report.AppendLine($"{traceLog.EventCount:N0} total events, {duration.TotalSeconds:0.0}s capture duration.");
            report.AppendLine();
            BuildCheck.AppendUnoptimizedWarning(report, traceLog);
            report.AppendLine(buildTraceReport(traceLog, views));
        }

        string reportText = report.ToString();
        Console.WriteLine(reportText);

        string outputDir = Directory.Exists(inputPath) ? inputPath : (Path.GetDirectoryName(Path.GetFullPath(inputPath)) ?? ".");
        string outputPath = Path.Combine(outputDir, $"{Path.GetFileNameWithoutExtension(inputPath.TrimEnd('\\', '/'))}.{reportSuffix}.txt");
        File.WriteAllText(outputPath, reportText);
        Console.Error.WriteLine($"Report written to: {outputPath}");
        return 0;
    }

    // Picks the most recently modified .diagsession, since the typical no-args workflow is "I just captured a profile, now analyze it"
    static string? FindMostRecentDiagsession(string searchDir)
    {
        if (!Directory.Exists(searchDir))
        {
            return null;
        }

        string? best = null;
        foreach (string candidate in Directory.GetFiles(searchDir, "*.diagsession"))
        {
            if (best == null || IsMoreRecentDiagsession(candidate, best))
            {
                best = candidate;
            }
        }

        return best;
    }

    // True if `candidate` should be preferred as the more recent capture over `current`. Windows
    // names a duplicate "myds.diagsession" as "myds (2).diagsession", "myds (3).diagsession", etc -
    // for files sharing the same base name, the higher copy number wins outright rather than trusting
    // last-write time, since a plain copy/paste on Windows keeps the original file's last-write time
    // (only "date created" changes), which would otherwise make the newer-named copy look older.
    // Files with different base names fall back to comparing last-write time as usual.
    static bool IsMoreRecentDiagsession(string candidate, string current)
    {
        string candidateBaseName = GetDiagsessionBaseName(candidate);
        string currentBaseName = GetDiagsessionBaseName(current);
        if (string.Equals(candidateBaseName, currentBaseName, StringComparison.OrdinalIgnoreCase))
        {
            return GetDiagsessionCopyNumber(candidate) > GetDiagsessionCopyNumber(current);
        }

        return File.GetLastWriteTimeUtc(candidate) > File.GetLastWriteTimeUtc(current);
    }

    static string GetDiagsessionBaseName(string path)
    {
        string nameWithoutExt = Path.GetFileNameWithoutExtension(path);
        Match match = CopySuffixPattern().Match(nameWithoutExt);
        return match.Success ? match.Groups["base"].Value : nameWithoutExt;
    }

    static int GetDiagsessionCopyNumber(string path)
    {
        string nameWithoutExt = Path.GetFileNameWithoutExtension(path);
        Match match = CopySuffixPattern().Match(nameWithoutExt);
        return match.Success ? int.Parse(match.Groups["num"].Value) : 0;
    }

    [GeneratedRegex(@"^(?<base>.*) \((?<num>\d+)\)$")]
    private static partial Regex CopySuffixPattern();
}
