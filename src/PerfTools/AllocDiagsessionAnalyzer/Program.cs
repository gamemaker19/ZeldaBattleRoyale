// Decodes a Visual Studio .NET Object Allocation .diagsession capture into a plain-text hot-path report that's readable directly
// by a human or an AI agent, instead of needing to open it in VS's own GUI-only profiler viewer. See AnalyzerRunner for the
// command line. Reports:
//   - Allocation hot spots by type from the CLR's GC/AllocationTick events (coarse samples, rarely with call stacks)
//   - Per-allocation call stacks and sizes from VS's own allocation events (see AllocationStackReport.cs), as an all-samples
//     view and a steady-state view that leaves out loading
// Writes <input-name>.alloc.txt next to the input. For CPU captures, use CpuDiagsessionAnalyzer instead
using AllocDiagsessionAnalyzer;
using DiagsessionCommon;

return AnalyzerRunner.Run(args, "AllocDiagsessionAnalyzer", "alloc",
    (traceLog, views) => AllocationReport.Build(traceLog) + Environment.NewLine + AllocationStackReport.Build(traceLog, views));
