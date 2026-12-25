namespace DiagsessionCommon;

// A filter over sampled call stacks. A stack matches if every include substring appears in some frame, and no exclude substring does.
// With afterLastStackContaining set, only samples after the last stack (on any thread) containing one of those substrings match,
// which is how the steady state view skips loading but still keeps background threads (i.e. bot pathfinding)
public class StackView(string name, string description, List<string> includes, List<string> excludes, List<string> afterLastStackContaining)
{
    public string name = name;
    public string description = description;
    public List<string> includes = includes;
    public List<string> excludes = excludes;
    public List<string> afterLastStackContaining = afterLastStackContaining;
    // Set by the first pass over the trace for afterLastStackContaining, or from --from/--to for the custom view
    public double? startTimeMSec;
    public double? endTimeMSec;

    public bool IsInTimeRange(double timeMSec)
    {
        return (startTimeMSec == null || timeMSec > startTimeMSec) && (endTimeMSec == null || timeMSec <= endTimeMSec);
    }

    public bool Matches(List<string> frames, double timeMSec)
    {
        if (!IsInTimeRange(timeMSec)) return false;
        foreach (string include in includes)
        {
            if (!frames.Any(f => f.Contains(include, StringComparison.Ordinal))) return false;
        }
        foreach (string exclude in excludes)
        {
            if (frames.Any(f => f.Contains(exclude, StringComparison.Ordinal))) return false;
        }
        return true;
    }

    public bool IsStartMarker(List<string> frames)
    {
        return afterLastStackContaining.Count > 0 && frames.Any(f => afterLastStackContaining.Any(m => f.Contains(m, StringComparison.Ordinal)));
    }

    public static StackView All() => new("All samples", "Every sample, including startup and match loading.", [], [], []);

    // Royale2D specific
    public static StackView SteadyState()
    {
        List<string> loadMarkers = ["Royale2D.Game.Init", "Royale2D.Match.UpdatePendingStart", "CreateWorldHost", "Royale2D.World..ctor", "Royale2D.Debug.CreateAndStartOfflineMatch"];
        return new("Steady state", $"Every thread, after the last sample from startup/match loading ({string.Join(", ", loadMarkers)}). This is the per-frame cost that usually matters most.", [], [], loadMarkers);
    }

    // Same window and filters as baseView, plus a required frame, i.e. the steady state on the main thread only
    public static StackView Narrowed(StackView baseView, string name, string description, string include)
    {
        return new(name, description, [.. baseView.includes, include], [.. baseView.excludes], [.. baseView.afterLastStackContaining])
        {
            startTimeMSec = baseView.startTimeMSec,
            endTimeMSec = baseView.endTimeMSec,
        };
    }

    public const string CustomViewName = "Custom filter";

    public static StackView Custom(List<string> includes, List<string> excludes, double? fromSeconds, double? toSeconds)
    {
        string includeText = includes.Count == 0 ? "anything" : string.Join(", ", includes);
        string excludeText = excludes.Count == 0 ? "nothing" : string.Join(", ", excludes);
        string rangeText = fromSeconds == null && toSeconds == null ? "" : $", from {fromSeconds ?? 0}s to {(toSeconds == null ? "the end" : $"{toSeconds}s")} of trace time";
        return new(CustomViewName, $"Stacks containing {includeText}, excluding {excludeText}{rangeText} (from --include/--exclude/--from/--to).", includes, excludes, [])
        {
            startTimeMSec = fromSeconds * 1000,
            endTimeMSec = toSeconds * 1000,
        };
    }
}
