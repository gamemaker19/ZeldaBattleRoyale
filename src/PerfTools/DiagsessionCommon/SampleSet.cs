using System.Text;
using Microsoft.Diagnostics.Tracing;
using Microsoft.Diagnostics.Tracing.Etlx;

namespace DiagsessionCommon;

// Weight is what samples are ranked by: allocated bytes for allocations, or 1 per CPU sample
public class SampleStats
{
    public int count;
    public long weight;

    public void Add(long sampleWeight)
    {
        count++;
        weight += sampleWeight;
    }

    public void Add(SampleStats other)
    {
        count += other.count;
        weight += other.weight;
    }
}

// A node in the merged call tree, keyed by resolved method name at that position in the stack. Total is every sample through this
// method (this node or any descendant), self is samples where it was the innermost resolved frame, like VS's own call tree columns
public class CallTreeNode(string methodName)
{
    public string methodName = methodName;
    public SampleStats total = new();
    public SampleStats self = new();
    public Dictionary<string, CallTreeNode> children = [];
}

// The samples matching one view (i.e. all samples, or only the steady state ones)
public class SampleSet(StackView view)
{
    public StackView view = view;
    public SampleStats total = new();
    public Dictionary<string, SampleStats> selfByLeafFrame = [];
    // Per leaf frame, its nearest non-framework caller, so time scattered under many small branches (i.e. runtime work in
    // [coreclr]) can still be traced back to game code
    public Dictionary<string, Dictionary<string, SampleStats>> leafCallers = [];
    public Dictionary<string, SampleStats> inclusiveByFrame = [];
    public SortedDictionary<int, SampleStats> bySecond = [];
    public double firstTimeMSec = double.MaxValue;
    public double lastTimeMSec;
    public CallTreeNode tree = new("<root>");
    // Samples with no resolvable stack, which only time-windowed or unfiltered views can count
    public SampleStats noStack = new();

    // distinctFrames is framesRootToLeaf deduplicated, so recursive frames count once per sample
    public void AddSample(List<string> framesRootToLeaf, HashSet<string> distinctFrames, long weight, double timeMSec)
    {
        total.Add(weight);
        firstTimeMSec = Math.Min(firstTimeMSec, timeMSec);
        lastTimeMSec = Math.Max(lastTimeMSec, timeMSec);
        GetOrAdd(bySecond, (int)(timeMSec / 1000)).Add(weight);
        string leaf = framesRootToLeaf[^1];
        GetOrAdd(selfByLeafFrame, leaf).Add(weight);
        string caller = "(none)";
        for (int i = framesRootToLeaf.Count - 2; i >= 0; i--)
        {
            if (!StackFrames.IsFrameworkFrame(framesRootToLeaf[i]))
            {
                caller = framesRootToLeaf[i];
                break;
            }
        }
        if (!leafCallers.TryGetValue(leaf, out Dictionary<string, SampleStats>? callers))
        {
            callers = [];
            leafCallers[leaf] = callers;
        }
        GetOrAdd(callers, caller).Add(weight);

        foreach (string frame in distinctFrames)
        {
            if (StackFrames.IsFrameworkFrame(frame)) continue;
            GetOrAdd(inclusiveByFrame, frame).Add(weight);
        }

        CallTreeNode current = tree;
        foreach (string frame in framesRootToLeaf)
        {
            if (!current.children.TryGetValue(frame, out CallTreeNode? child))
            {
                child = new CallTreeNode(frame);
                current.children[frame] = child;
            }
            child.total.Add(weight);
            current = child;
        }
        current.self.Add(weight);
    }

    public void AddNoStackSample(long weight, double timeMSec)
    {
        if (view.includes.Count > 0 || view.excludes.Count > 0) return;
        if (!view.IsInTimeRange(timeMSec)) return;
        noStack.Add(weight);
    }

    public double WindowStartMSec => view.startTimeMSec ?? firstTimeMSec;
    public double WindowSeconds => Math.Max((lastTimeMSec - WindowStartMSec) / 1000, 0.001);

    // The start of a window often still has one-time costs (i.e. a match's first frames), which skew the whole window's average
    // depending on exactly where it starts. Whole seconds only, so it lines up with the timeline. Null if the window is too short
    public (int startSecond, int endSecond, SampleStats stats)? GetSecondHalf()
    {
        int firstSecond = (int)Math.Ceiling(WindowStartMSec / 1000);
        int lastSecond = (int)(lastTimeMSec / 1000);
        int secondHalfStart = firstSecond + (lastSecond - firstSecond) / 2;
        if (lastSecond - secondHalfStart < 2) return null;

        SampleStats stats = new();
        foreach ((int second, SampleStats secondStats) in bySecond)
        {
            if (second >= secondHalfStart && second < lastSecond)
            {
                stats.Add(secondStats);
            }
        }
        return (secondHalfStart, lastSecond, stats);
    }

    // Rows of rowSeconds each, so long captures stay at around maxRows rows
    public SortedDictionary<int, SampleStats> GetTimelineRows(int maxRows, out int rowSeconds)
    {
        rowSeconds = Math.Max(1, (int)Math.Ceiling((double)bySecond.Count / maxRows));
        SortedDictionary<int, SampleStats> rows = [];
        foreach ((int second, SampleStats stats) in bySecond)
        {
            GetOrAdd(rows, second / rowSeconds * rowSeconds).Add(stats);
        }
        return rows;
    }

    public static SampleStats GetOrAdd<TKey>(IDictionary<TKey, SampleStats> dict, TKey key)
    {
        if (!dict.TryGetValue(key, out SampleStats? stats))
        {
            stats = new SampleStats();
            dict[key] = stats;
        }
        return stats;
    }

    // First pass for time-windowed views: the steady state view starts after the last stack (on any thread) containing a load marker
    public static void ComputeViewStartTimes(TraceLog traceLog, List<StackView> views, Func<TraceEvent, bool> isSample)
    {
        List<StackView> windowedViews = [.. views.Where(v => v.afterLastStackContaining.Count > 0)];
        if (windowedViews.Count == 0) return;

        foreach (TraceEvent ev in traceLog.Events)
        {
            if (!isSample(ev)) continue;
            CallStackIndex callStackIndex = ev.CallStackIndex();
            if (callStackIndex == CallStackIndex.Invalid) continue;
            List<string> frames = StackFrames.GetResolvedFramesRootToLeaf(traceLog, callStackIndex);
            foreach (StackView view in windowedViews)
            {
                if (view.IsStartMarker(frames))
                {
                    view.startTimeMSec = ev.TimeStampRelativeMSec;
                }
            }
        }
    }
}

// Formats a SampleStats for tables and tree lines, i.e. "12.3 KB / 45" for allocations or "123 ms (4.5%)" for CPU
public class StatsFormat(string weightHeader, Func<SampleStats, string> formatWeight, string? countHeader)
{
    public string weightHeader = weightHeader;
    public Func<SampleStats, string> formatWeight = formatWeight;
    // Null to leave the count column out, i.e. for CPU where the weight already is the sample count
    public string? countHeader = countHeader;

    public string FormatTreeStats(SampleStats stats) => countHeader == null ? formatWeight(stats) : $"{formatWeight(stats)} / {stats.count}";
}

public static class SampleReport
{
    // Below these floors a branch is folded into its parent's total instead of getting its own line. The relative one stops lines
    // left over from big branches from going to a long tail of tiny ones in big captures
    const int MinBranchWeightToPrint = 2;
    const double MinBranchFractionOfView = 0.002;
    // Lines per view's call tree. Shared out between sibling branches by weight, so one huge branch
    // (i.e. deep JSON deserialization during load) can't use up every line before its siblings get printed
    const int TreeLineBudget = 150;

    public static void AppendStatsTable(StringBuilder sb, string label, Dictionary<string, SampleStats> statsByFrame, SampleStats viewTotal, StatsFormat format, int rowCount)
    {
        long totalWeight = Math.Max(viewTotal.weight, 1);
        sb.AppendLine(format.countHeader == null ? $"| {label} | {format.weightHeader} | % of view |" : $"| {label} | {format.weightHeader} | % of view | {format.countHeader} |");
        sb.AppendLine(format.countHeader == null ? "|---|---:|---:|" : "|---|---:|---:|---:|");
        foreach ((string frame, SampleStats stats) in statsByFrame.OrderByDescending(kv => kv.Value.weight).Take(rowCount))
        {
            double pct = 100.0 * stats.weight / totalWeight;
            sb.AppendLine(format.countHeader == null ? $"| {frame} | {format.formatWeight(stats)} | {pct:0.0}% |" : $"| {frame} | {format.formatWeight(stats)} | {pct:0.0}% | {stats.count} |");
        }
        sb.AppendLine();
    }

    public static void AppendLeafCallers(StringBuilder sb, SampleSet set, StatsFormat format, int leafCount, int callersPerLeaf)
    {
        sb.AppendLine("Nearest non-framework callers of the top leaf frames (traces time that's scattered across many small branches of the call tree back to the code causing it):");
        sb.AppendLine();
        foreach ((string leaf, SampleStats leafStats) in set.selfByLeafFrame.OrderByDescending(kv => kv.Value.weight).Take(leafCount))
        {
            sb.AppendLine($"- {leaf} ({format.FormatTreeStats(leafStats)}):");
            foreach ((string caller, SampleStats stats) in set.leafCallers[leaf].OrderByDescending(kv => kv.Value.weight).Take(callersPerLeaf))
            {
                sb.AppendLine($"  - {caller}: {format.FormatTreeStats(stats)}");
            }
        }
        sb.AppendLine();
    }

    public static void AppendCallTree(StringBuilder sb, SampleSet set, StatsFormat format)
    {
        long minWeight = Math.Max(MinBranchWeightToPrint, (long)(set.total.weight * MinBranchFractionOfView));
        sb.AppendLine($"Merged call tree (branches of at least {format.formatWeight(new SampleStats { count = 1, weight = minWeight })}; single-child chains flattened onto one line with `->`; Total = through this method, Self = innermost frame; lines are shared between sibling branches by weight, so small branches may be summarized as \"(+N smaller branches)\"):");
        sb.AppendLine();
        TreePrinter printer = new(sb, minWeight, format);
        printer.PrintBranches(printer.GetBranches(set.tree), 0, TreeLineBudget);
        sb.AppendLine();
    }

    public static string FormatBytes(long bytes)
    {
        if (bytes >= 1024 * 1024) return $"{bytes / (1024.0 * 1024):0.0} MB";
        if (bytes >= 1024) return $"{bytes / 1024.0:0.0} KB";
        return $"{bytes} B";
    }

    class TreePrinter(StringBuilder sb, long minWeight, StatsFormat format)
    {
        public List<CallTreeNode> GetBranches(CallTreeNode node)
        {
            return [.. node.children.Values.Where(c => c.total.weight >= minWeight).OrderByDescending(c => c.total.weight)];
        }

        // Returns lines printed
        int PrintTreeNode(CallTreeNode node, int depth, int lineBudget)
        {
            if (lineBudget <= 0) return 0;

            List<CallTreeNode> chain = [];
            CallTreeNode current = node;
            List<CallTreeNode> branches;
            while (true)
            {
                chain.Add(current);
                branches = GetBranches(current);
                if (branches.Count != 1) break;
                current = branches[0];
            }

            sb.AppendLine(new string(' ', depth * 2) + string.Join(" -> ", GetChainLabels(chain)));
            return 1 + PrintBranches(branches, depth + 1, lineBudget - 1);
        }

        // Splits the line budget between siblings by weight. Lines a branch doesn't use go to the next ones
        public int PrintBranches(List<CallTreeNode> branches, int depth, int lineBudget)
        {
            int printed = 0;
            long remainingWeight = branches.Sum(b => b.total.weight);
            for (int i = 0; i < branches.Count; i++)
            {
                int remainingBudget = lineBudget - printed;
                CallTreeNode branch = branches[i];
                int share = remainingWeight == 0 ? 0 : (int)(remainingBudget * branch.total.weight / remainingWeight);
                if (share < 1 || remainingBudget <= 1 && i < branches.Count - 1)
                {
                    SampleStats skippedTotal = new();
                    foreach (CallTreeNode skipped in branches.Skip(i))
                    {
                        skippedTotal.Add(skipped.total);
                    }
                    sb.AppendLine(new string(' ', depth * 2) + $"(+{branches.Count - i} smaller branches, Total: {format.FormatTreeStats(skippedTotal)})");
                    return printed + 1;
                }

                printed += PrintTreeNode(branch, depth, share);
                remainingWeight -= branch.total.weight;
            }
            return printed;
        }

        // Runs of framework frames in the middle of a chain (i.e. System.Text.Json internals) collapse to a count, keeping the first and last frames
        List<string> GetChainLabels(List<CallTreeNode> chain)
        {
            List<string> labels = [];
            int collapsedCount = 0;
            for (int i = 0; i < chain.Count; i++)
            {
                CallTreeNode node = chain[i];
                bool isMiddle = i > 0 && i < chain.Count - 1;
                if (isMiddle && StackFrames.IsFrameworkFrame(node.methodName))
                {
                    collapsedCount++;
                    continue;
                }
                if (collapsedCount > 0)
                {
                    labels.Add(collapsedCount == 1 ? "(1 framework frame)" : $"({collapsedCount} framework frames)");
                    collapsedCount = 0;
                }
                labels.Add($"{node.methodName} (Total: {format.FormatTreeStats(node.total)}, Self: {format.FormatTreeStats(node.self)})");
            }
            return labels;
        }
    }
}
