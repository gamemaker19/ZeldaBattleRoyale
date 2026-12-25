using System.Text;
using Microsoft.Diagnostics.Tracing;
using Microsoft.Diagnostics.Tracing.Etlx;
using Microsoft.Diagnostics.Tracing.Parsers.Clr;

namespace DiagsessionCommon;

public static class BuildCheck
{
    public static void AppendUnoptimizedWarning(StringBuilder report, TraceLog traceLog)
    {
        Dictionary<OptimizationTier, int> tierCounts = GetOptimizationTierCounts(traceLog, "Royale2D");
        tierCounts.TryGetValue(OptimizationTier.MinOptJitted, out int minOptCount);
        int jittedCount = tierCounts.Values.Sum();
        if (jittedCount == 0 || minOptCount * 2 <= jittedCount) return;

        report.AppendLine($"WARNING: this capture is from an UNOPTIMIZED (Debug) build ({minOptCount} of {jittedCount} JIT'd Royale2D methods were MinOptJitted). " +
            "Unoptimized code is slower across the board (no inlining, every local on the stack), so CPU hot spots are skewed, and every async method call heap allocates " +
            "its state machine class (i.e. \"<GetFooAsync>d__12\") even when it completes synchronously, which buries the real allocation hot paths. " +
            "For a Release-like capture that still has the Debug quick start, build with: dotnet build -c Debug -p:Optimize=true");
        report.AppendLine();
    }

    // Counts JIT'd methods per optimization tier, for methods in namespaces starting with namespacePrefix. Unoptimized (Debug) assemblies
    // get JIT'd as MinOptJitted, while optimized ones start at QuickJitted/OptimizedTier1 under tiered compilation
    static Dictionary<OptimizationTier, int> GetOptimizationTierCounts(TraceLog traceLog, string namespacePrefix)
    {
        Dictionary<OptimizationTier, int> counts = [];
        foreach (TraceEvent ev in traceLog.Events)
        {
            if (ev is not MethodLoadUnloadVerboseTraceData method) continue;
            if (!method.MethodNamespace.StartsWith(namespacePrefix, StringComparison.Ordinal)) continue;
            counts.TryGetValue(method.OptimizationTier, out int count);
            counts[method.OptimizationTier] = count + 1;
        }
        return counts;
    }
}
