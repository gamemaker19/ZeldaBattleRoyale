using System.Text;
using DiagsessionCommon;
using Microsoft.Diagnostics.Tracing;
using Microsoft.Diagnostics.Tracing.Etlx;

namespace AllocDiagsessionAnalyzer;

class StackEventBucket(string key, List<StackView> views)
{
    public string key = key;
    public int sampleCount;
    // True once any sample's allocation size was decoded, after which every number is ranked by bytes rather than sample count
    public bool hasSizes;
    public List<SampleSet> sampleSets = [.. views.Select(v => new SampleSet(v))];
}

// VS's .NET Object Allocation tool logs per-allocation samples via its own CLR Profiling API hook (visible as a
// "diagnosticshub.corprofiler" frame), through a provider TraceEvent can't name, so it shows up as a raw
// "Provider(guid)/EventID(n)" event. The call stacks on those events still resolve fine though - ETW's stack walker attaches a
// stack to ANY event, and TraceLog resolves managed frames from the CLR's own JIT rundown info already in the trace, no PDB
// needed. So instead of hardcoding one provider, this groups ALL events that carry a resolved call stack by their
// (provider, event) identity, and reports on whichever bucket(s) actually have volume.
//
// Each bucket is reported once per StackView (i.e. all samples, then steady-state only), since in short
// captures one-time loading can dominate and bury the per-frame hot paths that usually matter most.
static class AllocationStackReport
{
    const int LeafFramesToPrint = 25;
    const int InclusiveFramesToPrint = 60;
    const int MaxTimelineRows = 60;
    // Royale2D's sim rate, for the per-frame numbers
    const int FramesPerSecond = 60;

    // VS's .NET Object Allocation tool logs one of these per allocation (every allocation with the default config, every Nth with
    // dotNetAllocSampleRate). Reverse engineered: the object size is the uint32 at offset 8. Decoded totals were checked against
    // the CLR's own GC/AllocationTick byte counts, and match them second by second outside of loading
    static readonly Guid VsAllocationProviderGuid = new("8bc9e67b-ca34-4b9a-9442-8f75403f357b");
    const int VsAllocationEventId = 1;
    const int VsAllocationSizeOffset = 8;

    public static string Build(TraceLog traceLog, List<StackView> views)
    {
        SampleSet.ComputeViewStartTimes(traceLog, views, _ => true);

        Dictionary<string, StackEventBucket> buckets = [];
        HashSet<string> distinctFrames = [];

        foreach (TraceEvent ev in traceLog.Events)
        {
            CallStackIndex callStackIndex = ev.CallStackIndex();
            List<string> framesRootToLeaf = callStackIndex == CallStackIndex.Invalid ? [] : StackFrames.GetResolvedFramesRootToLeaf(traceLog, callStackIndex);
            bool hasSize = TryGetAllocationBytes(ev, out long bytes);
            if (framesRootToLeaf.Count == 0 && !hasSize) continue;

            string bucketKey = $"{ev.ProviderName}/{ev.EventName}";
            if (!buckets.TryGetValue(bucketKey, out StackEventBucket? bucket))
            {
                bucket = new StackEventBucket(bucketKey, views);
                buckets[bucketKey] = bucket;
            }
            bucket.hasSizes |= hasSize;

            double timeMSec = ev.TimeStampRelativeMSec;
            if (framesRootToLeaf.Count == 0)
            {
                foreach (SampleSet set in bucket.sampleSets)
                {
                    set.AddNoStackSample(bytes, timeMSec);
                }
                continue;
            }

            bucket.sampleCount++;
            distinctFrames.Clear();
            distinctFrames.UnionWith(framesRootToLeaf);
            foreach (SampleSet set in bucket.sampleSets)
            {
                if (set.view.Matches(framesRootToLeaf, timeMSec))
                {
                    set.AddSample(framesRootToLeaf, distinctFrames, hasSize ? bytes : 1, timeMSec);
                }
            }
        }

        StringBuilder sb = new();
        sb.AppendLine("## Hot call stacks (raw per-sample stack data)");
        sb.AppendLine();

        List<StackEventBucket> rankedBuckets = [.. buckets.Values.Where(b => b.sampleCount > 0).OrderByDescending(b => b.sampleCount)];
        if (rankedBuckets.Count == 0)
        {
            sb.AppendLine("No events with resolvable call stacks were found in this trace. VS's profiler wasn't recording call stacks for this capture (e.g. plain Counters-only capture), or nothing in the sampled stacks resolved to a named method.");
            return sb.ToString();
        }

        sb.AppendLine("Samples are bucketed by raw ETW event identity, not a friendly VS tool name, since VS's own stack-producing events are often undocumented - but the resolved call stacks are accurate. For VS's .NET Object Allocation events, each sample is one allocation and its size is decoded, so numbers are ranked by bytes. Other buckets only have sample counts.");
        sb.AppendLine();

        foreach (StackEventBucket bucket in rankedBuckets.Take(3))
        {
            sb.AppendLine($"### {bucket.sampleCount} samples from `{bucket.key}`{(bucket.hasSizes ? " (allocations, with sizes)" : "")}");
            sb.AppendLine();
            StatsFormat format = bucket.hasSizes
                ? new StatsFormat("Bytes", s => SampleReport.FormatBytes(s.weight), "Allocations")
                : new StatsFormat("Samples", s => s.count.ToString(), null);
            foreach (SampleSet set in bucket.sampleSets)
            {
                AppendSampleSet(sb, set, bucket, format);
            }
        }

        return sb.ToString();
    }

    static bool TryGetAllocationBytes(TraceEvent ev, out long bytes)
    {
        bytes = 0;
        if (ev.ProviderGuid != VsAllocationProviderGuid || (int)ev.ID != VsAllocationEventId) return false;
        if (ev.EventDataLength < VsAllocationSizeOffset + sizeof(uint)) return false;
        bytes = BitConverter.ToUInt32(ev.EventData(), VsAllocationSizeOffset);
        return true;
    }

    static void AppendSampleSet(StringBuilder sb, SampleSet set, StackEventBucket bucket, StatsFormat format)
    {
        double pctOfBucket = bucket.sampleCount == 0 ? 0 : 100.0 * set.total.count / bucket.sampleCount;
        sb.AppendLine($"#### View: {set.view.name} - {set.total.count} samples ({pctOfBucket:0.0}% of bucket){(bucket.hasSizes ? $", {SampleReport.FormatBytes(set.total.weight)}" : "")}");
        sb.AppendLine();
        sb.AppendLine(set.view.description);
        sb.AppendLine();
        if (set.total.count == 0)
        {
            sb.AppendLine("(no samples matched this view)");
            sb.AppendLine();
            return;
        }

        AppendRates(sb, set, bucket.hasSizes);

        sb.AppendLine($"Non-framework methods ranked by inclusive {format.weightHeader.ToLowerInvariant()} (this method anywhere on the stack). Usually the fastest way to find which game code is responsible:");
        sb.AppendLine();
        SampleReport.AppendStatsTable(sb, "Method", set.inclusiveByFrame, set.total, format, InclusiveFramesToPrint);

        sb.AppendLine("Leaf frames ranked by self (this was the innermost resolved method, i.e. where the allocation happened):");
        sb.AppendLine();
        SampleReport.AppendStatsTable(sb, "Leaf frame", set.selfByLeafFrame, set.total, format, LeafFramesToPrint);

        SampleReport.AppendLeafCallers(sb, set, format, leafCount: 6, callersPerLeaf: 8);
        SampleReport.AppendCallTree(sb, set, format);
    }

    static void AppendRates(StringBuilder sb, SampleSet set, bool hasSizes)
    {
        sb.AppendLine($"Window {set.WindowStartMSec / 1000:0.0}s - {set.lastTimeMSec / 1000:0.0}s ({set.WindowSeconds:0.0}s): {FormatRate(set.total, set.WindowSeconds, hasSizes)} (per frame assumes the {FramesPerSecond} Hz sim kept full speed).");
        if (set.GetSecondHalf() is (int startSecond, int endSecond, SampleStats secondHalf))
        {
            sb.AppendLine($"Second half only ({startSecond}s - {endSecond}s, more settled): {FormatRate(secondHalf, endSecond - startSecond, hasSizes)}.");
        }
        if (set.noStack.count > 0)
        {
            sb.AppendLine($"Not included anywhere in this view: {set.noStack.count} allocations ({SampleReport.FormatBytes(set.noStack.weight)}) whose call stack didn't resolve.");
        }
        sb.AppendLine();

        SortedDictionary<int, SampleStats> rows = set.GetTimelineRows(MaxTimelineRows, out int rowSeconds);
        sb.AppendLine($"Timeline ({rowSeconds}s rows, by trace time):");
        sb.AppendLine();
        sb.AppendLine(hasSizes ? "| Time | Samples | Bytes |" : "| Time | Samples |");
        sb.AppendLine(hasSizes ? "|---|---:|---:|" : "|---|---:|");
        foreach ((int second, SampleStats stats) in rows)
        {
            sb.AppendLine(hasSizes ? $"| {second}s | {stats.count} | {SampleReport.FormatBytes(stats.weight)} |" : $"| {second}s | {stats.count} |");
        }
        sb.AppendLine();
    }

    static string FormatRate(SampleStats stats, double seconds, bool hasSizes)
    {
        double countPerSecond = stats.count / seconds;
        string text = $"{countPerSecond:N0} samples/s, {countPerSecond / FramesPerSecond:N1}/frame";
        if (hasSizes)
        {
            double bytesPerSecond = stats.weight / seconds;
            text += $"; {SampleReport.FormatBytes((long)bytesPerSecond)}/s, {SampleReport.FormatBytes((long)(bytesPerSecond / FramesPerSecond))}/frame";
        }
        return text;
    }
}
