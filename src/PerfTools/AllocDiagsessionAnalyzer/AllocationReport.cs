using System.Text;
using Microsoft.Diagnostics.Tracing;
using Microsoft.Diagnostics.Tracing.Etlx;

namespace AllocDiagsessionAnalyzer;

class AllocationTypeStats(string typeName)
{
    public string typeName = typeName;
    public int hitCount;
    public long totalSampledBytes;
    public long lastObjectSize;
    public List<string> exampleCallStacks = [];
}

// Reports GC/AllocationTick events (fired by the CLR roughly every ~100KB allocated per thread),
// aggregated by allocated type. This is a sample, not an exhaustive per-object log - VS's
// .NET Object Allocation tool works the same way. Each tick's TypeName is whatever object happened
// to be allocated when the running byte total crossed the threshold.
static class AllocationReport
{
    public static string Build(TraceLog traceLog)
    {
        Dictionary<string, AllocationTypeStats> statsByType = [];
        int eventCount = 0;
        int eventsWithStacks = 0;

        foreach (TraceEvent ev in traceLog.Events)
        {
            if (ev.ProviderName != "Microsoft-Windows-DotNETRuntime") continue;
            if (ev.EventName.IndexOf("AllocationTick", StringComparison.OrdinalIgnoreCase) < 0) continue;

            eventCount++;
            string typeName = ev.PayloadByName("TypeName") as string ?? "<unknown type>";
            long amount = Convert.ToInt64(ev.PayloadByName("AllocationAmount64") ?? ev.PayloadByName("AllocationAmount") ?? 0L);
            long objectSize = Convert.ToInt64(ev.PayloadByName("ObjectSize") ?? 0L);

            if (!statsByType.TryGetValue(typeName, out AllocationTypeStats? stats))
            {
                stats = new AllocationTypeStats(typeName);
                statsByType[typeName] = stats;
            }
            stats.hitCount++;
            stats.totalSampledBytes += amount;
            stats.lastObjectSize = objectSize;

            CallStackIndex callStackIndex = ev.CallStackIndex();
            if (callStackIndex != CallStackIndex.Invalid)
            {
                eventsWithStacks++;
                if (stats.exampleCallStacks.Count < 3)
                {
                    stats.exampleCallStacks.Add(CallStackFormatting.Format(traceLog, callStackIndex));
                }
            }
        }

        StringBuilder sb = new();
        sb.AppendLine("## Allocation hot spots (GC/AllocationTick samples)");
        sb.AppendLine();
        if (eventCount == 0)
        {
            sb.AppendLine("No GC/AllocationTick events found in this trace (capture may not have used the .NET Object Allocation tool).");
            return sb.ToString();
        }

        sb.AppendLine($"{eventCount} AllocationTick samples observed ({eventsWithStacks} with call stacks recorded).");
        if (eventsWithStacks == 0)
        {
            sb.AppendLine("NOTE: this specific CLR event (GC/AllocationTick) did not carry call stacks, so only the allocated TYPE is known below, not WHERE it was allocated from. VS's own Object Allocation tool usually records much more granular per-allocation stack samples through a separate, undocumented provider though - see the \"Hot call stacks\" section below, which is often the more useful one for pinpointing call sites.");
        }
        sb.AppendLine();
        sb.AppendLine("| Type | Sampled bytes | Hits | Last object size |");
        sb.AppendLine("|---|---:|---:|---:|");

        List<AllocationTypeStats> ranked = [.. statsByType.Values.OrderByDescending(s => s.totalSampledBytes)];
        foreach (AllocationTypeStats stats in ranked)
        {
            sb.AppendLine($"| {stats.typeName} | {stats.totalSampledBytes:N0} | {stats.hitCount} | {stats.lastObjectSize:N0} |");
        }

        foreach (AllocationTypeStats stats in ranked.Where(s => s.exampleCallStacks.Count > 0))
        {
            sb.AppendLine();
            sb.AppendLine($"### {stats.typeName}");
            foreach (string callStack in stats.exampleCallStacks)
            {
                sb.AppendLine(callStack);
                sb.AppendLine();
            }
        }

        return sb.ToString();
    }
}
