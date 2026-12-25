namespace Pathfinding;

using System.Text;

// Optionally passed to a pathfinder to record what a query did. One log per in-flight query; buffers are reused across queries
public class PathfinderLog
{
    public string debugIdentifier = "";
    public string mapSectionName = "";
    public int frameNum;
    // Only the start of the search is kept, so big searches don't crowd everything else out of a bot story. 0 leaves out the visited line
    public int maxRecordedVisits = DefaultMaxRecordedVisits;
    public const int DefaultMaxRecordedVisits = 100;

    public string pathfinderName = "";
    public string functionName = "";
    public string result = "";
    public int maxVisited;
    public int visitedCount;
    public double elapsedMs;
    public readonly StringBuilder start = new();
    public readonly StringBuilder end = new();
    public readonly StringBuilder visited = new();

    long startTimestamp;

    public void Begin(string pathfinderName, string functionName, int maxVisited)
    {
        this.pathfinderName = pathfinderName;
        this.functionName = functionName;
        this.maxVisited = maxVisited;
        result = "Running";
        visitedCount = 0;
        elapsedMs = 0;
        start.Clear();
        end.Clear();
        visited.Clear();
        startTimestamp = System.Diagnostics.Stopwatch.GetTimestamp();
    }

    public void Finish()
    {
        elapsedMs = (System.Diagnostics.Stopwatch.GetTimestamp() - startTimestamp) * 1000d / System.Diagnostics.Stopwatch.Frequency;
    }

    // Returns the builder to append the visited entry's text to, or null once past the recorded visit cap
    public StringBuilder? BeginVisit()
    {
        visitedCount++;
        if (visitedCount > maxRecordedVisits) return null;
        if (visitedCount > 1) visited.Append(',');
        return visited;
    }

    // One CSV summary line, then the visited entries as a CSV line
    public void AppendTo(StringBuilder sb)
    {
        sb.Append(pathfinderName).Append('.').Append(functionName)
            .Append(',').Append(debugIdentifier)
            .Append(',').Append(mapSectionName)
            .Append(",start=").Append(start)
            .Append(",end=").Append(end)
            .Append(",result=").Append(result)
            .Append(",visited=").Append(visitedCount);
        if (maxVisited > 0) sb.Append(",maxVisited=").Append(maxVisited);
        sb.Append(",ms=").Append(Math.Round(elapsedMs, 3)).AppendLine();
        if (maxRecordedVisits <= 0) return;
        sb.Append("  visited: ").Append(visited);
        if (visitedCount > maxRecordedVisits) sb.Append(",...(+").Append(visitedCount - maxRecordedVisits).Append(')');
        sb.AppendLine();
    }

    public override string ToString()
    {
        StringBuilder sb = new();
        AppendTo(sb);
        return sb.ToString();
    }
}
