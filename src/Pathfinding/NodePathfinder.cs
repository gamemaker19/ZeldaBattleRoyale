namespace Pathfinding;

using Shared;

#if ENGINE
using NodeType = Royale2D.NavMeshNode;
using Royale2D;
#elif MAP_EDITOR
using NodeType = MapEditor.NavMeshNode;
using Editor;
#endif

public class NodePathfinderNoAllocCache : IPathfinderNoAllocCache
{
    public volatile bool isReadyToFreeToPool = true;
    public readonly PriorityQueue<NodeType, double> openSet = new();
    public readonly Dictionary<NodeType, NodeType> cameFrom = [];
    public readonly Dictionary<NodeType, double> gScore = [];
    public readonly HashSet<NodeType> closedSet = [];
    public readonly Queue<NodeType> nodesToCheck = [];
    public readonly HashSet<NodeType> checkedNodes = [];
    public readonly NoAllocList<NodeType> reconstructedPath = new();

    public void Clear()
    {
        openSet.Clear();
        cameFrom.Clear();
        gScore.Clear();
        closedSet.Clear();
        nodesToCheck.Clear();
        checkedNodes.Clear();
    }

    public void PrepareForUse()
    {
        Clear();
        isReadyToFreeToPool = false;
    }

    public void Invalidate()
    {
        Clear();
        isReadyToFreeToPool = true;
    }
}

public struct NodePathfinder
{
    public readonly NodePathfinderNoAllocCache noAllocCache;
    readonly PathfinderLog? log;

    public NodePathfinder(NodePathfinderNoAllocCache noAllocCache, PathfinderLog? log = null)
    {
        this.noAllocCache = noAllocCache;
        this.log = log;
    }

    public NodePathfinder WithLog(PathfinderLog? log)
    {
        return new NodePathfinder(noAllocCache, log);
    }

    public record PathfindingResult(List<NodeType> path, double durationMs);

    public PathfindingResult FindBestPathTimed(
        NodeType start,
        NodeType end,
        Func<NodeType, double>? getCostToNode = null,
        Func<NodeType, bool>? isNodePathable = null,
        Func<NodeType, NodeType, bool>? isLinkPathable = null)
    {
        DateTime startTime = DateTime.UtcNow;
        List<NodeType> path = FindBestPath(start, end, getCostToNode, isNodePathable, isLinkPathable);
        double durationMs = (DateTime.UtcNow - startTime).TotalMilliseconds;
        return new PathfindingResult(path, durationMs);
    }

    public List<NodeType> FindBestPath(
        NodeType start,
        NodeType end,
        Func<NodeType, double>? getCostToNode = null,
        Func<NodeType, bool>? isNodePathable = null,
        Func<NodeType, NodeType, bool>? isLinkPathable = null)
    {
        List<NodeType> path = [];
        FindBestPath(path, start, end, getCostToNode, isNodePathable, isLinkPathable);
        return path;
    }

    public void FindBestPath(
        List<NodeType> path,
        NodeType start,
        NodeType end,
        Func<NodeType, double>? getCostToNode = null,
        Func<NodeType, bool>? isNodePathable = null,
        Func<NodeType, NodeType, bool>? isLinkPathable = null)
    {
        NodePathfinderNoAllocCache cache = GetNoAllocCache();
        cache.PrepareForUse();
        try
        {
            path.Clear();
            if (log != null)
            {
                log.Begin(nameof(NodePathfinder), nameof(FindBestPath), 0);
                AppendNode(log.start, start);
                AppendNode(log.end, end);
            }
            if (!IsNodePathable(start, isNodePathable) || !IsNodePathable(end, isNodePathable))
            {
                if (log != null) log.result = "Unpathable endpoint";
                return;
            }

            noAllocCache.openSet.Clear();
            noAllocCache.cameFrom.Clear();
            noAllocCache.gScore.Clear();
            noAllocCache.closedSet.Clear();
            noAllocCache.gScore[start] = 0;

            noAllocCache.openSet.Enqueue(start, Heuristic(start, end));

            while (noAllocCache.openSet.TryDequeue(out NodeType? current, out _))
            {
                if (!noAllocCache.closedSet.Add(current))
                {
                    continue;
                }

                if (log != null) LogVisit(log, current);

                if (ReferenceEquals(current, end))
                {
                    ReconstructTravelPath(path, noAllocCache.cameFrom, current);
                    if (log != null) log.result = "Found";
                    return;
                }

                foreach (NodeType neighbor in current.neighbors)
                {
                    if (noAllocCache.closedSet.Contains(neighbor)
                        || !IsNodePathable(neighbor, isNodePathable)
                        || !IsLinkPathable(current, neighbor, isLinkPathable))
                    {
                        continue;
                    }

                    // IMPORTANT: costs below 1 can make the distance heuristic overestimate, so A* may not find the cheapest path.
                    double neighborCost = getCostToNode?.Invoke(neighbor) ?? 1;
                    double tentativeGScore = noAllocCache.gScore[current] + (GetDistance(current, neighbor) * neighborCost);

                    if (!noAllocCache.gScore.TryGetValue(neighbor, out double existingGScore) || tentativeGScore < existingGScore)
                    {
                        noAllocCache.cameFrom[neighbor] = current;
                        noAllocCache.gScore[neighbor] = tentativeGScore;
                        noAllocCache.openSet.Enqueue(neighbor, tentativeGScore + Heuristic(neighbor, end));
                    }
                }
            }

            if (log != null) log.result = "Exhausted graph";
        }
        finally
        {
            log?.Finish();
            cache.Invalidate();
        }
    }

    public List<NodeType> FindPathToNearestNodeOfType(
        NodeType start,
        NavMeshNodeType type,
        Func<NodeType, double>? getCostToNode = null,
        Func<NodeType, bool>? isNodePathable = null,
        Func<NodeType, NodeType, bool>? isLinkPathable = null)
    {
        return FindPathToNearestNode(start, node => node.type == type, getCostToNode, isNodePathable, isLinkPathable);
    }

    public List<NodeType> FindPathToNearestNode(
        NodeType start,
        Func<NodeType, bool> predicate,
        Func<NodeType, double>? getCostToNode = null,
        Func<NodeType, bool>? isNodePathable = null,
        Func<NodeType, NodeType, bool>? isLinkPathable = null)
    {
        List<NodeType> path = [];
        FindPathToNearestNode(path, start, predicate, getCostToNode, isNodePathable, isLinkPathable);
        return path;
    }

    public void FindPathToNearestNode(
        List<NodeType> path,
        NodeType start,
        Func<NodeType, bool> predicate,
        Func<NodeType, double>? getCostToNode = null,
        Func<NodeType, bool>? isNodePathable = null,
        Func<NodeType, NodeType, bool>? isLinkPathable = null)
    {
        NodePathfinderNoAllocCache cache = GetNoAllocCache();
        cache.PrepareForUse();
        try
        {
            path.Clear();
            if (log != null)
            {
                log.Begin(nameof(NodePathfinder), nameof(FindPathToNearestNode), 0);
                AppendNode(log.start, start);
            }
            if (!IsNodePathable(start, isNodePathable))
            {
                if (log != null) log.result = "Unpathable start";
                return;
            }

            if (getCostToNode != null)
            {
                FindLowestCostPathToNearestNode(path, start, predicate, getCostToNode, isNodePathable, isLinkPathable);
                return;
            }

            noAllocCache.nodesToCheck.Clear();
            noAllocCache.checkedNodes.Clear();
            noAllocCache.cameFrom.Clear();

            noAllocCache.nodesToCheck.Enqueue(start);
            noAllocCache.checkedNodes.Add(start);

            while (noAllocCache.nodesToCheck.Count > 0)
            {
                NodeType current = noAllocCache.nodesToCheck.Dequeue();
                if (log != null) LogVisit(log, current);
                if (predicate(current))
                {
                    ReconstructTravelPath(path, noAllocCache.cameFrom, current);
                    if (log != null) LogFound(log, current);
                    return;
                }

                foreach (NodeType neighbor in current.neighbors)
                {
                    if (!IsNodePathable(neighbor, isNodePathable)
                        || !IsLinkPathable(current, neighbor, isLinkPathable)
                        || !noAllocCache.checkedNodes.Add(neighbor))
                    {
                        continue;
                    }

                    noAllocCache.cameFrom[neighbor] = current;
                    noAllocCache.nodesToCheck.Enqueue(neighbor);
                }
            }

            if (log != null) log.result = "Exhausted graph";
        }
        finally
        {
            log?.Finish();
            cache.Invalidate();
        }
    }

    private void FindLowestCostPathToNearestNode(
        List<NodeType> path,
        NodeType start,
        Func<NodeType, bool> predicate,
        Func<NodeType, double> getCostToNode,
        Func<NodeType, bool>? isNodePathable,
        Func<NodeType, NodeType, bool>? isLinkPathable)
    {
        noAllocCache.openSet.Clear();
        noAllocCache.cameFrom.Clear();
        noAllocCache.gScore.Clear();
        noAllocCache.closedSet.Clear();
        noAllocCache.gScore[start] = 0;

        noAllocCache.openSet.Enqueue(start, 0);

        while (noAllocCache.openSet.TryDequeue(out NodeType? current, out _))
        {
            if (!noAllocCache.closedSet.Add(current))
            {
                continue;
            }

            if (log != null) LogVisit(log, current);

            if (predicate(current))
            {
                ReconstructTravelPath(path, noAllocCache.cameFrom, current);
                if (log != null) LogFound(log, current);
                return;
            }

            foreach (NodeType neighbor in current.neighbors)
            {
                if (noAllocCache.closedSet.Contains(neighbor)
                    || !IsNodePathable(neighbor, isNodePathable)
                    || !IsLinkPathable(current, neighbor, isLinkPathable))
                {
                    continue;
                }

                double tentativeGScore = noAllocCache.gScore[current] + (GetDistance(current, neighbor) * getCostToNode(neighbor));
                if (!noAllocCache.gScore.TryGetValue(neighbor, out double existingGScore) || tentativeGScore < existingGScore)
                {
                    noAllocCache.cameFrom[neighbor] = current;
                    noAllocCache.gScore[neighbor] = tentativeGScore;
                    noAllocCache.openSet.Enqueue(neighbor, tentativeGScore);
                }
            }
        }

        if (log != null) log.result = "Exhausted graph";
    }

    private static bool IsNodePathable(NodeType node, Func<NodeType, bool>? isNodePathable)
    {
        return isNodePathable == null || isNodePathable(node);
    }

    private static bool IsLinkPathable(NodeType from, NodeType to, Func<NodeType, NodeType, bool>? isLinkPathable)
    {
        return isLinkPathable == null || isLinkPathable(from, to);
    }

    // In tiles, about what swimming the whirlpool's couple of seconds of spinning would cover. Same section jumps make the straight line
    // heuristic overestimate, so a path may sometimes miss one that would have been shorter
    const double WhirlpoolJumpDistance = 16;

    private static double Heuristic(NodeType from, NodeType to)
    {
        return GetDistance(from, to);
    }

    private static double GetDistance(NodeType from, NodeType to)
    {
        if (GetMapSectionName(from) != GetMapSectionName(to))
        {
            return 1;
        }

        if (NavMeshNodeTypes.IsWhirlpoolJump(from.type, to.type))
        {
            return WhirlpoolJumpDistance;
        }

        int iDistance = Math.Abs(from.coords.i - to.coords.i);
        int jDistance = Math.Abs(from.coords.j - to.coords.j);
        return Math.Sqrt((iDistance * iDistance) + (jDistance * jDistance));
    }

    private static string GetMapSectionName(NodeType node)
    {
#if ENGINE
        return node.mapSectionName;
#else
        return "";
#endif
    }

    private void ReconstructPath(List<NodeType> path, Dictionary<NodeType, NodeType> cameFrom, NodeType current)
    {
        using var pathContext = noAllocCache.reconstructedPath.Use();
        List<NodeType> pathResults = pathContext.list;
        pathResults.Add(current);
        while (cameFrom.TryGetValue(current, out NodeType? previous))
        {
            current = previous;
            pathResults.Add(current);
        }

        for (int i = pathResults.Count - 1; i >= 0; i--)
        {
            path.Add(pathResults[i]);
        }
    }

    private void ReconstructTravelPath(List<NodeType> path, Dictionary<NodeType, NodeType> cameFrom, NodeType current)
    {
        ReconstructPath(path, cameFrom, current);
    }

    static void LogVisit(PathfinderLog log, NodeType node)
    {
        System.Text.StringBuilder? sb = log.BeginVisit();
        if (sb != null) AppendNode(sb, node);
    }

    static void LogFound(PathfinderLog log, NodeType node)
    {
        AppendNode(log.end, node);
        log.result = "Found";
    }

    static System.Text.StringBuilder AppendNode(System.Text.StringBuilder sb, NodeType node)
    {
#if ENGINE
        sb.Append("id=").Append(node.id).Append(' ');
#endif
        return sb.Append(GetMapSectionName(node))
            .Append(' ').Append(node.coords.i).Append(':').Append(node.coords.j)
            .Append(' ').Append(node.type.ToString());
    }

    NodePathfinderNoAllocCache GetNoAllocCache()
    {
        if (noAllocCache == null)
        {
            throw new InvalidOperationException("NodePathfinder requires a NodePathfinderNoAllocCache for pathfinding queries.");
        }

        return noAllocCache;
    }
}
