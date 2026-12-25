using System.Diagnostics;
using System.Runtime;
using System.Text;

namespace Royale2D
{
    public partial class Debug
    {
        // A GC pause at least this long within one rendered frame gets logged. Typical gen0 GCs are well under 1ms
        public float gcHitchLogThresholdMs = 4f;
        const int GcHitchLogStartMatchFrame = 120;

        public bool gcPausePerfMetricEnabled;
        public PerfMetric<float> gcPausePM = new PerfMetric<float>();

        long frameStartTimestamp;
        long lastTotalGcPauseTicks = GC.GetTotalPauseDuration().Ticks;
        int lastGen0Count = GC.CollectionCount(0);
        int lastGen1Count = GC.CollectionCount(1);
        int lastGen2Count = GC.CollectionCount(2);
        int gcHitchCount;
        float maxGcPauseMs;
        int maxGcPauseFrame;

        public void StartGcFrameMeasure()
        {
            frameStartTimestamp = Stopwatch.GetTimestamp();
        }

        // Runs every rendered frame, even with the perf overlay hidden, so the GC report always counts hitches. They're only logged while the overlay is up.
        // GetTotalPauseDuration covers pauses from GCs triggered on any thread, bot worker threads included.
        // A pause spanning two frames counts toward the frame it ends in
        public void EndGcFrameMeasure()
        {
            long totalPauseTicks = GC.GetTotalPauseDuration().Ticks;
            int gen0Count = GC.CollectionCount(0);
            int gen1Count = GC.CollectionCount(1);
            int gen2Count = GC.CollectionCount(2);

            float pauseMs = (totalPauseTicks - lastTotalGcPauseTicks) / (float)TimeSpan.TicksPerMillisecond;
            int gen0Delta = gen0Count - lastGen0Count;
            int gen1Delta = gen1Count - lastGen1Count;
            int gen2Delta = gen2Count - lastGen2Count;

            lastTotalGcPauseTicks = totalPauseTicks;
            lastGen0Count = gen0Count;
            lastGen1Count = gen1Count;
            lastGen2Count = gen2Count;

            if (showPerfMetrics && gcPausePerfMetricEnabled) gcPausePM.AddValue(pauseMs);

            if (pauseMs > maxGcPauseMs)
            {
                maxGcPauseMs = pauseMs;
                maxGcPauseFrame = Game.frameCount;
            }

            if (pauseMs < gcHitchLogThresholdMs)
            {
                return;
            }

            gcHitchCount++;

            // Menus and a match's first frames (loading, first-time allocations) hitch expectedly, so only log hitches once a match is underway
            World? world = Match.current?.world;
            if (!showPerfMetrics || world == null || world.frameNum < GcHitchLogStartMatchFrame)
            {
                return;
            }

            float frameMs = (float)Stopwatch.GetElapsedTime(frameStartTimestamp).TotalMilliseconds;
            GCMemoryInfo info = GC.GetGCMemoryInfo(GCKind.Any);
            string kind = info.Concurrent ? "background" : "blocking";
            string compacted = info.Compacted ? ", compacting" : "";
            long heapBeforeBytes = 0;
            long heapAfterBytes = 0;
            foreach (GCGenerationInfo generationInfo in info.GenerationInfo)
            {
                heapBeforeBytes += generationInfo.SizeBeforeBytes;
                heapAfterBytes += generationInfo.SizeAfterBytes;
            }
            Console.WriteLine(
                $"[GC hitch] frame {Game.frameCount}: {pauseMs:0.0}ms pause (frame {frameMs:0.0}ms) | " +
                $"last GC gen{info.Generation} {kind}{compacted} | GCs this frame g0+{gen0Delta} g1+{gen1Delta} g2+{gen2Delta} | " +
                $"heap {BytesToMb(heapBeforeBytes):0.0}->{BytesToMb(heapAfterBytes):0.0}MB | " +
                $"total pause time {info.PauseTimePercentage:0.0}%");
        }

        public void PrintGcReport()
        {
            TimeSpan totalPause = GC.GetTotalPauseDuration();
            TimeSpan uptime = DateTime.Now - Process.GetCurrentProcess().StartTime;
            GCMemoryInfo info = GC.GetGCMemoryInfo(GCKind.Any);

            StringBuilder sb = new StringBuilder();
            sb.AppendLine("=== GC report ===");
            sb.AppendLine($"Mode: {(GCSettings.IsServerGC ? "server" : "workstation")}, latency {GCSettings.LatencyMode}");
            sb.AppendLine($"Collections: gen0 {GC.CollectionCount(0)}, gen1 {GC.CollectionCount(1)}, gen2 {GC.CollectionCount(2)}");
            sb.AppendLine($"Total pause: {totalPause.TotalMilliseconds:0.0}ms over {uptime.TotalSeconds:0}s uptime ({totalPause.TotalMilliseconds / uptime.TotalMilliseconds * 100:0.00}%)");
            sb.AppendLine($"Hitches (>= {gcHitchLogThresholdMs:0.0}ms in one frame): {gcHitchCount}");
            sb.AppendLine($"Worst frame pause: {maxGcPauseMs:0.0}ms on frame {maxGcPauseFrame}");
            sb.AppendLine($"Heap: {BytesToMb(GC.GetTotalMemory(false)):0.0}MB now,{BytesToMb(info.HeapSizeBytes):0.0}MB after last GC, {BytesToMb(GC.GetTotalAllocatedBytes()):0.0}MB allocated total");
            Console.Write(sb.ToString());
        }
    }
}
