using System.Diagnostics;
using System.Text;
using Shared;

namespace Royale2D
{
    // Records every rendered frame's times over a window of a match, then writes a summary and a per frame CSV to the debug folder.
    // Complements CPU profiling: when the main thread is saturated, a speedup shows up as more frames per second rather than less
    // CPU per second, which only frame times can show. Set Debug.frameTimeRecordSeconds to enable.
    // The window is in sim time (world frames), not real time, so runs at different speeds still measure the same part of the match
    public class FrameTimeRecorder(int skipSeconds, int recordSeconds, string fileSuffix = "")
    {
        const int SimFramesPerSecond = 60;

        readonly record struct FrameSample(double wallMs, double updateMs, double renderMs, double displayMs, int drawCalls, int simSteps, int worldFrames);

        readonly List<FrameSample> samples = [];
        int lastWorldFrameNum = -1;
        // Set once the window is recorded and written
        public bool done { get; private set; }

        // Called once per rendered frame, at its very end, so the frame's whole time is from its start until now
        public void Record(long frameStartTimestamp, long updateTicks, long renderTicks, long displayTicks, int simSteps)
        {
            if (done || Match.current?.world is not World world) return;

            // Online, a sim step only advances the world once every player's inputs for that frame are in
            int worldFrames = lastWorldFrameNum < 0 ? simSteps : world.frameNum - lastWorldFrameNum;
            lastWorldFrameNum = world.frameNum;
            if (world.frameNum < skipSeconds * SimFramesPerSecond) return;

            long now = Stopwatch.GetTimestamp();
            int drawCalls = Game.worldDrawer.drawCallCountInFrame + Game.hudDrawer.drawCallCountInFrame + Game.menuDrawer.drawCallCountInFrame
                + Game.debugDrawer.drawCallCountInFrame;
            samples.Add(new FrameSample(TicksToMs(now - frameStartTimestamp), TicksToMs(updateTicks), TicksToMs(renderTicks), TicksToMs(displayTicks),
                drawCalls, simSteps, worldFrames));

            if (world.frameNum >= (skipSeconds + recordSeconds) * SimFramesPerSecond)
            {
                done = true;
                Write();
            }
        }

        static double TicksToMs(long ticks) => ticks * 1000.0 / Stopwatch.Frequency;

        void Write()
        {
            if (samples.Count == 0) return;

            double wallSeconds = samples.Sum(s => s.wallMs) / 1000;
            int simSteps = samples.Sum(s => s.simSteps);
            double budgetMs = 1000.0 * Game.simStepsPerRender / 60;
            int overBudget = samples.Count(s => s.updateMs + s.renderMs > budgetMs);

            StringBuilder summary = new();
            summary.AppendLine($"Frame times for sim seconds {skipSeconds} to {skipSeconds + recordSeconds} of a match, which took {wallSeconds:0.0}s of real time");
            summary.AppendLine($"Rendered frames: {samples.Count} ({samples.Count / wallSeconds:0.0} fps)");
            summary.AppendLine($"Sim steps: {simSteps} ({simSteps / wallSeconds:0.0} per second, {100 * simSteps / wallSeconds / 60:0}% of real time speed)");
            if (Match.current is OnlineMatch)
            {
                int worldFrames = samples.Sum(s => s.worldFrames);
                int stalledFrames = samples.Count(s => s.simSteps > 0 && s.worldFrames == 0);
                summary.AppendLine($"World frames: {worldFrames} ({100 * worldFrames / wallSeconds / 60:0}% of real time speed). " +
                    $"Rendered frames where the world waited on other players' inputs: {stalledFrames} ({100.0 * stalledFrames / samples.Count:0.0}%)");
            }
            summary.AppendLine($"Frames whose update + render took over the {budgetMs:0.0} ms budget: {overBudget} ({100.0 * overBudget / samples.Count:0.0}%)");
            if (Match.current?.world?.camera is Camera camera)
            {
                summary.AppendLine($"View at the end: {camera.viewW:0}x{camera.viewH:0} world pixels (zoom {camera.zoom}), window {Game.window.Size.X}x{Game.window.Size.Y}");
            }
            summary.AppendLine();
            summary.AppendLine("| ms | avg | p50 | p95 | p99 | max |");
            summary.AppendLine("|---|---:|---:|---:|---:|---:|");
            AppendStatsRow(summary, "Update + render", samples.Select(s => s.updateMs + s.renderMs));
            AppendStatsRow(summary, "Update (sim)", samples.Select(s => s.updateMs));
            AppendStatsRow(summary, "Render", samples.Select(s => s.renderMs));
            AppendStatsRow(summary, "Display", samples.Select(s => s.displayMs));
            AppendStatsRow(summary, "Whole frame (wall)", samples.Select(s => s.wallMs));
            AppendStatsRow(summary, "Draw calls (count)", samples.Select(s => (double)s.drawCalls));
            summary.AppendLine();
            summary.AppendLine("Render is the CPU side of drawing, plus any wait for the GPU that the driver does inside a draw call once its queue " +
                "is full. Display waits for the GPU too, and with vsync on for the next refresh, so only runs with ROYALE2D_UNLIMITED_FPS=1 " +
                "show GPU load, as fps and as Render or Display time");

            StringBuilder csv = new();
            csv.AppendLine("frame,wallMs,updateMs,renderMs,displayMs,drawCalls,simSteps,worldFrames");
            for (int i = 0; i < samples.Count; i++)
            {
                FrameSample s = samples[i];
                csv.AppendLine($"{i},{s.wallMs:0.000},{s.updateMs:0.000},{s.renderMs:0.000},{s.displayMs:0.000},{s.drawCalls},{s.simSteps},{s.worldFrames}");
            }

            FilePath summaryPath = PathConstants.debugFolderPath.AppendFile($"r2d_frametimes{fileSuffix}.txt");
            summaryPath.WriteAllText(summary.ToString());
            PathConstants.debugFolderPath.AppendFile($"r2d_frametimes{fileSuffix}.csv").WriteAllText(csv.ToString());
            Logger.Log($"Frame times written to {summaryPath.fullPath}");
        }

        static void AppendStatsRow(StringBuilder sb, string label, IEnumerable<double> values)
        {
            double[] sorted = [.. values.Order()];
            sb.AppendLine($"| {label} | {sorted.Average():0.00} | {Percentile(sorted, 0.5):0.00} | {Percentile(sorted, 0.95):0.00} | {Percentile(sorted, 0.99):0.00} | {sorted[^1]:0.00} |");
        }

        static double Percentile(double[] sorted, double fraction)
        {
            return sorted[Math.Min(sorted.Length - 1, (int)(fraction * sorted.Length))];
        }
    }
}
