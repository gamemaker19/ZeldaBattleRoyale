using System.Text;
using DiagsessionCommon;
using Microsoft.Diagnostics.Tracing;
using Microsoft.Diagnostics.Tracing.Etlx;
using Microsoft.Diagnostics.Tracing.Parsers.Kernel;

namespace CpuDiagsessionAnalyzer;

// Reports the kernel's sampled CPU profile (PerfInfo/Sample events, one per core per interval while a thread is running), which is
// what VS's CPU Usage tool records. Only on-CPU time is sampled: time a thread spends waiting (vsync, locks, sleeping) never shows up
static class CpuSampleReport
{
    const string MainThreadFrame = "Royale2D.Program.Main";
    const int LeafFramesToPrint = 25;
    const int InclusiveFramesToPrint = 60;
    const int MaxTimelineRows = 60;
    // Royale2D's sim rate, for the per-frame numbers
    const int FramesPerSecond = 60;
    const double FrameBudgetMSec = 1000.0 / FramesPerSecond;

    const string MainThreadRole = "Main thread";
    // Picked by the stacks a thread's samples have, first match per sample, most samples per thread wins
    static readonly (string frame, string role)[] ThreadRoleFrames =
    [
        (MainThreadFrame, MainThreadRole),
        ("Royale2D.ThreadedBotWorkScheduler.Work", "Bot pathfinding workers"),
        ("[clrjit]", "JIT compiler (tiered compilation recompiling hot methods, mostly a warm-up cost)"),
        ("System.Threading.PortableThreadPool", "Thread pool"),
        ("System.Threading.TimerQueue", "Thread pool"),
    ];

    class ViewData(StackView view)
    {
        public SampleSet set = new(view);
        public Dictionary<int, SampleStats> byThread = [];
        public SortedDictionary<int, SampleStats> mainThreadBySecond = [];
    }

    public static string Build(TraceLog traceLog, List<StackView> views)
    {
        StringBuilder sb = new();
        sb.AppendLine("## CPU samples");
        sb.AppendLine();

        double intervalMSec = traceLog.SampleProfileInterval.TotalMilliseconds;
        TraceProcess? process = FindGameProcess(traceLog);
        if (process == null || intervalMSec <= 0)
        {
            sb.AppendLine($"No CPU samples (PerfInfo/Sample) for a {Shared.Versions.ExeName} process were found in this trace. Was it captured with VS's CPU Usage tool? For allocation captures, use AllocDiagsessionAnalyzer.");
            return sb.ToString();
        }
        int processId = process.ProcessID;
        bool IsGameSample(TraceEvent ev) => ev is SampledProfileTraceData && ev.ProcessID == processId;

        views.Add(StackView.Narrowed(views.First(v => v.name == "Steady state"), "Steady state, main thread", $"The steady state view, only on the main thread (stacks under {MainThreadFrame}). The main thread runs the sim and rendering, so its time per frame is what limits the frame rate.", MainThreadFrame));
        if (views.FirstOrDefault(v => v.name == StackView.CustomViewName) is StackView customView)
        {
            views.Add(StackView.Narrowed(customView, "Custom filter, main thread", $"The custom filter view, only on the main thread (stacks under {MainThreadFrame}).", MainThreadFrame));
        }
        SampleSet.ComputeViewStartTimes(traceLog, views, IsGameSample);

        List<ViewData> viewDatas = [.. views.Select(v => new ViewData(v))];
        Dictionary<int, Dictionary<string, int>> roleVotesByThread = [];
        HashSet<string> distinctFrames = [];

        foreach (TraceEvent ev in traceLog.Events)
        {
            if (!IsGameSample(ev)) continue;
            double timeMSec = ev.TimeStampRelativeMSec;
            CallStackIndex callStackIndex = ev.CallStackIndex();
            List<string> frames = callStackIndex == CallStackIndex.Invalid ? [] : StackFrames.GetResolvedFramesRootToLeaf(traceLog, callStackIndex, includeUnresolvedModules: true);
            if (frames.Count == 0)
            {
                foreach (ViewData data in viewDatas)
                {
                    data.set.AddNoStackSample(1, timeMSec);
                }
                continue;
            }

            string role = GetThreadRole(frames);
            Dictionary<string, int> votes = roleVotesByThread.TryGetValue(ev.ThreadID, out Dictionary<string, int>? existing) ? existing : roleVotesByThread[ev.ThreadID] = [];
            votes[role] = votes.GetValueOrDefault(role) + 1;

            bool isMainThread = role == MainThreadRole;
            distinctFrames.Clear();
            distinctFrames.UnionWith(frames);
            foreach (ViewData data in viewDatas)
            {
                if (!data.set.view.Matches(frames, timeMSec)) continue;
                data.set.AddSample(frames, distinctFrames, 1, timeMSec);
                SampleSet.GetOrAdd(data.byThread, ev.ThreadID).Add(1);
                if (isMainThread)
                {
                    SampleSet.GetOrAdd(data.mainThreadBySecond, (int)(timeMSec / 1000)).Add(1);
                }
            }
        }

        Dictionary<int, string> roleByThread = roleVotesByThread.ToDictionary(kv => kv.Key, kv => kv.Value.MaxBy(v => v.Value).Key);
        StatsFormat format = new("CPU time", s => FormatMSec(s.weight * intervalMSec), null);

        sb.AppendLine($"Process {process.Name} ({processId}), sampled every {intervalMSec:0.###} ms per core. Only on-CPU time is sampled: waiting (vsync, locks, sleeping) never shows up, so a thread's CPU time per second is how busy it was, not how long its frames took.");
        sb.AppendLine();

        foreach (ViewData data in viewDatas)
        {
            AppendView(sb, data, roleByThread, format, intervalMSec);
        }
        return sb.ToString();
    }

    static TraceProcess? FindGameProcess(TraceLog traceLog)
    {
        Dictionary<int, int> samplesByProcess = [];
        foreach (TraceEvent ev in traceLog.Events)
        {
            if (ev is SampledProfileTraceData)
            {
                samplesByProcess[ev.ProcessID] = samplesByProcess.GetValueOrDefault(ev.ProcessID) + 1;
            }
        }
        return traceLog.Processes
            .Where(p => p.Name.StartsWith(Shared.Versions.ExeName, StringComparison.OrdinalIgnoreCase))
            .OrderByDescending(p => samplesByProcess.GetValueOrDefault(p.ProcessID))
            .FirstOrDefault();
    }

    static string GetThreadRole(List<string> frames)
    {
        foreach ((string frame, string role) in ThreadRoleFrames)
        {
            if (frames.Any(f => f.StartsWith(frame, StringComparison.Ordinal))) return role;
        }

        // Otherwise named by the outermost frame past the thread start plumbing, i.e. a GPU driver or audio thread
        string? root = frames.FirstOrDefault(f => !StackFrames.IsPlumbingModuleFrame(f));
        if (root == null) return "CLR runtime (GC, finalizer, tiering bookkeeping)";
        return root.StartsWith('[') ? $"Native thread in {root}" : $"Other (root {root})";
    }

    static void AppendView(StringBuilder sb, ViewData data, Dictionary<int, string> roleByThread, StatsFormat format, double intervalMSec)
    {
        SampleSet set = data.set;
        sb.AppendLine($"### View: {set.view.name} - {FormatMSec(set.total.weight * intervalMSec)} CPU time");
        sb.AppendLine();
        sb.AppendLine(set.view.description);
        sb.AppendLine();
        if (set.total.count == 0)
        {
            sb.AppendLine("(no samples matched this view)");
            sb.AppendLine();
            return;
        }

        double cpuMSecPerSecond = set.total.weight * intervalMSec / set.WindowSeconds;
        sb.AppendLine($"Window {set.WindowStartMSec / 1000:0.0}s - {set.lastTimeMSec / 1000:0.0}s ({set.WindowSeconds:0.0}s): {FormatRate(cpuMSecPerSecond)}.");
        if (set.GetSecondHalf() is (int startSecond, int endSecond, SampleStats secondHalf))
        {
            sb.AppendLine($"Second half only ({startSecond}s - {endSecond}s, more settled): {FormatRate(secondHalf.weight * intervalMSec / (endSecond - startSecond))}.");
        }
        if (set.noStack.count > 0)
        {
            sb.AppendLine($"Not included anywhere in this view: {FormatMSec(set.noStack.weight * intervalMSec)} of samples whose call stack didn't resolve at all.");
        }
        sb.AppendLine();

        AppendThreadRoles(sb, data, roleByThread, intervalMSec);
        AppendTimeline(sb, data, intervalMSec);

        sb.AppendLine("Methods ranked by inclusive CPU time (this method anywhere on the stack, unresolved native code shown as [module]). Usually the fastest way to find which code is responsible:");
        sb.AppendLine();
        SampleReport.AppendStatsTable(sb, "Method", set.inclusiveByFrame, set.total, format, InclusiveFramesToPrint);

        sb.AppendLine("Leaf frames ranked by self CPU time (the innermost resolved frame, i.e. where the time was actually spent):");
        sb.AppendLine();
        SampleReport.AppendStatsTable(sb, "Leaf frame", set.selfByLeafFrame, set.total, format, LeafFramesToPrint);

        SampleReport.AppendLeafCallers(sb, set, format, leafCount: 6, callersPerLeaf: 8);
        SampleReport.AppendCallTree(sb, set, format);
    }

    // CPU time per second is cores' worth of work, i.e. 1000 ms/s is one core fully busy. Per frame assumes the 60 Hz sim kept full speed
    static string FormatRate(double cpuMSecPerSecond)
    {
        double perFrame = cpuMSecPerSecond / FramesPerSecond;
        return $"{cpuMSecPerSecond:N0} ms CPU/s ({cpuMSecPerSecond / 10:0}% of one core), {perFrame:0.00} ms/frame ({100 * perFrame / FrameBudgetMSec:0}% of a {FrameBudgetMSec:0.0} ms frame, if the sim kept {FramesPerSecond} Hz)";
    }

    static void AppendThreadRoles(StringBuilder sb, ViewData data, Dictionary<int, string> roleByThread, double intervalMSec)
    {
        Dictionary<string, (int threads, long samples)> byRole = [];
        foreach ((int threadId, SampleStats stats) in data.byThread)
        {
            string role = roleByThread.GetValueOrDefault(threadId, "Unknown");
            (int threads, long samples) current = byRole.GetValueOrDefault(role);
            byRole[role] = (current.threads + 1, current.samples + stats.weight);
        }

        double windowSeconds = data.set.WindowSeconds;
        sb.AppendLine("CPU time by thread role (a thread's role is picked from what its samples run):");
        sb.AppendLine();
        sb.AppendLine("| Thread role | Threads | CPU time | ms CPU/s | % of view |");
        sb.AppendLine("|---|---:|---:|---:|---:|");
        foreach ((string role, (int threads, long samples)) in byRole.OrderByDescending(kv => kv.Value.samples))
        {
            double msec = samples * intervalMSec;
            sb.AppendLine($"| {role} | {threads} | {FormatMSec(msec)} | {msec / windowSeconds:N0} | {100.0 * samples / Math.Max(data.set.total.weight, 1):0.0}% |");
        }
        sb.AppendLine();
    }

    static void AppendTimeline(StringBuilder sb, ViewData data, double intervalMSec)
    {
        SortedDictionary<int, SampleStats> rows = data.set.GetTimelineRows(MaxTimelineRows, out int rowSeconds);
        sb.AppendLine($"Timeline ({rowSeconds}s rows, by trace time; CPU time in ms per second of trace time):");
        sb.AppendLine();
        sb.AppendLine("| Time | All threads ms/s | Main thread ms/s | Main thread ms/frame |");
        sb.AppendLine("|---|---:|---:|---:|");
        foreach ((int second, SampleStats stats) in rows)
        {
            long mainSamples = 0;
            for (int s = second; s < second + rowSeconds; s++)
            {
                mainSamples += data.mainThreadBySecond.GetValueOrDefault(s)?.weight ?? 0;
            }
            double allPerSecond = stats.weight * intervalMSec / rowSeconds;
            double mainPerSecond = mainSamples * intervalMSec / rowSeconds;
            sb.AppendLine($"| {second}s | {allPerSecond:N0} | {mainPerSecond:N0} | {mainPerSecond / FramesPerSecond:0.00} |");
        }
        sb.AppendLine();
    }

    static string FormatMSec(double msec)
    {
        return msec >= 10_000 ? $"{msec / 1000:0.0} s" : $"{msec:N0} ms";
    }
}
