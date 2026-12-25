namespace Pathfinding;

using Shared;

#if ENGINE
using TileType = Royale2D.TileData;
using TileClumpType = Royale2D.TileClump;
using GridCoordsType = Royale2D.GridCoords;
using Royale2D;
#elif MAP_EDITOR
using Editor;
using TileType = Shared.Tile;
using TileClumpType = Shared.TileClumpModel;
using GridCoordsType = Shared.GridCoords;
#endif

// Lets a caller that never ends up running a query (e.g. a skipped worker thread job) return its borrowed cache to the pool
public interface IPathfinderNoAllocCache
{
    void Invalidate();
}

public class TilePathfinderNoAllocCache : IPathfinderNoAllocCache
{
    public volatile bool isReadyToFreeToPool = true;
    public readonly PriorityQueue<GridCoordsType, double> openSet = new();
    public readonly Dictionary<GridCoordsType, GridCoordsType> cameFrom = [];
    public readonly Dictionary<GridCoordsType, double> gScore = [];
    public readonly HashSet<GridCoordsType> closedSet = [];
    public readonly NoAllocList<GridCoordsType> reconstructedPath = new();
    public readonly Queue<GridCoordsType> nearestTilesToCheck = [];
    public readonly HashSet<GridCoordsType> nearestCheckedTiles = [];

    public void Clear()
    {
        openSet.Clear();
        cameFrom.Clear();
        gScore.Clear();
        closedSet.Clear();
        nearestTilesToCheck.Clear();
        nearestCheckedTiles.Clear();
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


public struct TilePathfinder
{
    // Must match TileInstance.MaxNonSlopeLedgeHeightTiles in the engine, change both together
    const int MaxNonSlopeLedgeJumpTiles = 3;
    readonly Func<TileType, GridCoordsType, bool> isTilePathable;
    // Given the grid being searched, since a pathfinder can search sections other than its owner's
    readonly Func<TileType[,], GridCoordsType, double>? getCostToTile;
    readonly Func<GridCoordsType, bool>? canUseLedgeTile;
    readonly bool isDestPitEntrance;
    readonly PathfinderLog? log;
    public TilePathfinderNoAllocCache noAllocCache;

    public TilePathfinder(
        Func<TileType, GridCoordsType, bool> isTilePathable,
        Func<TileType[,], GridCoordsType, double>? getCostToTile,
        TilePathfinderNoAllocCache? noAllocCache,
        Func<GridCoordsType, bool>? canUseLedgeTile = null,
        bool isDestPitEntrance = false,
        PathfinderLog? log = null)
    {
        this.isTilePathable = isTilePathable;
        this.getCostToTile = getCostToTile;
        this.canUseLedgeTile = canUseLedgeTile;
        this.isDestPitEntrance = isDestPitEntrance;
        this.log = log;
        this.noAllocCache = noAllocCache!;
    }

    public TilePathfinder With(TilePathfinderNoAllocCache noAllocCache, bool isDestPitEntrance = false)
    {
        return new TilePathfinder(isTilePathable, getCostToTile, noAllocCache, canUseLedgeTile, isDestPitEntrance, log);
    }

    public TilePathfinder WithLog(PathfinderLog? log)
    {
        return new TilePathfinder(isTilePathable, getCostToTile, noAllocCache, canUseLedgeTile, isDestPitEntrance, log);
    }

    // Returns whether it gave up at maxVisitedNodes, the only failure a cheaper cost function could get past
    public bool FindBestPath(
        List<GridCoordsType> path,
        TileType[,] tileGrid,
        GridCoordsType start,
        GridCoordsType end,
        int maxVisitedNodes)
    {
        TilePathfinderNoAllocCache cache = GetNoAllocCache();
        cache.PrepareForUse();
        try
        {
            path.Clear();
            if (log != null)
            {
                log.Begin(nameof(TilePathfinder), nameof(FindBestPath), maxVisitedNodes);
                AppendCoords(log.start, start);
                AppendCoords(log.end, end);
            }
            if (!TryGetPathEndpoint(tileGrid, start, out start) || !TryGetPathEndpoint(tileGrid, end, out end))
            {
                if (log != null) log.result = "Invalid endpoint";
                return false;
            }
            if (log != null)
            {
                log.start.Clear();
                AppendCoords(log.start, start);
                log.end.Clear();
                AppendCoords(log.end, end);
            }

            if (!IsWalkable(tileGrid, start) || !IsWalkable(tileGrid, end))
            {
                if (log != null) log.result = "Unwalkable endpoint";
                return false;
            }

            noAllocCache.openSet.Clear();
            noAllocCache.cameFrom.Clear();
            noAllocCache.gScore.Clear();
            noAllocCache.closedSet.Clear();
            noAllocCache.gScore[start] = 0;

            noAllocCache.openSet.Enqueue(start, Heuristic(start, end));

            while (noAllocCache.openSet.TryDequeue(out GridCoordsType current, out _))
            {
                if (!noAllocCache.closedSet.Add(current))
                {
                    continue;
                }

                if (log != null) LogVisit(log, current);

                if (current.i == end.i && current.j == end.j)
                {
                    ReconstructPath(path, noAllocCache.cameFrom, current);
                    // Prevent slight jitter from moving counterproductively in same tile when bot starts to pathfind
                    if (path.Count > 1)
                    {
                        path.RemoveAt(0);
                    }
                    if (log != null) log.result = "Found";
                    return false;
                }

                if (noAllocCache.closedSet.Count > maxVisitedNodes)
                {
                    path.Clear();
                    if (log != null) log.result = "Max visited node count reached";
                    return true;
                }

                for (int iOffset = -1; iOffset <= 1; iOffset++)
                {
                    for (int jOffset = -1; jOffset <= 1; jOffset++)
                    {
                        if (iOffset == 0 && jOffset == 0)
                        {
                            continue;
                        }

                        TryProcessNeighbor(tileGrid, current, iOffset, jOffset, end);
                    }
                }
            }

            if (log != null) log.result = "Exhausted graph";
            return false;
        }
        finally
        {
            log?.Finish();
            cache.Invalidate();
        }
    }

    // If you change this method, may need to change TryEnqueueNearestNeighbor too
    private void TryProcessNeighbor(TileType[,] tileGrid, GridCoordsType current, int iOffset, int jOffset, GridCoordsType end)
    {
        bool isDiagonal = iOffset != 0 && jOffset != 0;
        GridCoordsType neighbor = new(current.i + iOffset, current.j + jOffset);
        if (!IsWalkable(tileGrid, neighbor))
        {
            if (isDiagonal || !TryGetLedgeJumpNeighbor(tileGrid, current, iOffset, jOffset, out neighbor))
            {
                return;
            }
        }

        // This is designed to prevent diagonally jumping to another spot that is actually blocked. But the diagonal check ensures player can walk along narrow diagonal corridor
        // NOTE: the diagonal check is simple right now and should work but could pose a problem in future if we get weird tile layouts with specific diagonals near each other
        if (isDiagonal && (!IsWalkable(tileGrid, new GridCoordsType(current.i + iOffset, current.j), true) || !IsWalkable(tileGrid, new GridCoordsType(current.i, current.j + jOffset), true)))
        {
            return;
        }

        if (noAllocCache.closedSet.Contains(neighbor))
        {
            return;
        }

        // IMPORTANT: costs below 1 can make the distance heuristic overestimate, so A* may not find the cheapest path.
        double neighborCost = getCostToTile?.Invoke(tileGrid, neighbor) ?? 1;
        double tentativeGScore = noAllocCache.gScore[current] + ((isDiagonal ? Math.Sqrt(2) : 1) * neighborCost);
        if (!noAllocCache.gScore.TryGetValue(neighbor, out double existingGScore) || tentativeGScore < existingGScore)
        {
            noAllocCache.cameFrom[neighbor] = current;
            noAllocCache.gScore[neighbor] = tentativeGScore;
            noAllocCache.openSet.Enqueue(neighbor, tentativeGScore + Heuristic(neighbor, end));
        }
    }

    // This is a BFS or floodfill outward to find a tile matching a certain predicate. canEnter, if given, limits which walkable tiles it spreads into
    public GridCoordsType? FindNearestTile(
        TileType[,] tileGrid,
        GridCoordsType start,
        Func<GridCoordsType, bool> predicate,
        int maxVisitedTiles,
        Func<GridCoordsType, bool>? canEnter = null)
    {
        TilePathfinderNoAllocCache cache = GetNoAllocCache();
        cache.PrepareForUse();
        try
        {
            if (log != null)
            {
                log.Begin(nameof(TilePathfinder), nameof(FindNearestTile), maxVisitedTiles);
                AppendCoords(log.start, start);
            }
            if (maxVisitedTiles <= 0
                || !TryGetPathEndpoint(tileGrid, start, out start)
                || !IsWalkable(tileGrid, start))
            {
                if (log != null) log.result = "Invalid start";
                return null;
            }
            if (log != null)
            {
                log.start.Clear();
                AppendCoords(log.start, start);
            }

            noAllocCache.nearestTilesToCheck.Clear();
            noAllocCache.nearestCheckedTiles.Clear();
            int visitedTileCount = 0;

            noAllocCache.nearestTilesToCheck.Enqueue(start);
            noAllocCache.nearestCheckedTiles.Add(start);

            while (noAllocCache.nearestTilesToCheck.Count > 0)
            {
                GridCoordsType current = noAllocCache.nearestTilesToCheck.Dequeue();
                visitedTileCount++;
                if (log != null) LogVisit(log, current);
                if (visitedTileCount > maxVisitedTiles)
                {
                    if (log != null) log.result = "Max visited tile count reached";
                    return null;
                }

                if (predicate(current))
                {
                    if (log != null)
                    {
                        AppendCoords(log.end, current);
                        log.result = "Found";
                    }
                    return current;
                }

                for (int iOffset = -1; iOffset <= 1; iOffset++)
                {
                    for (int jOffset = -1; jOffset <= 1; jOffset++)
                    {
                        if (iOffset == 0 && jOffset == 0)
                        {
                            continue;
                        }

                        TryEnqueueNearestNeighbor(tileGrid, current, iOffset, jOffset, canEnter);
                    }
                }
            }

            if (log != null) log.result = "Exhausted graph";
            return null;
        }
        finally
        {
            log?.Finish();
            cache.Invalidate();
        }
    }

    // If you change this method, may need to change TryProcessNeighbor too
    private void TryEnqueueNearestNeighbor(TileType[,] tileGrid, GridCoordsType current, int iOffset, int jOffset, Func<GridCoordsType, bool>? canEnter)
    {
        bool isDiagonal = iOffset != 0 && jOffset != 0;
        GridCoordsType neighbor = new(current.i + iOffset, current.j + jOffset);
        if (!IsWalkable(tileGrid, neighbor))
        {
            if (isDiagonal || !TryGetLedgeJumpNeighbor(tileGrid, current, iOffset, jOffset, out neighbor))
            {
                return;
            }
        }

        // This is designed to prevent diagonally jumping to another spot that is actually blocked. But the diagonal check ensures player can walk along narrow diagonal corridor
        // NOTE: the diagonal check is simple right now and should work but could pose a problem in future if we get weird tile layouts with specific diagonals near each other
        if (isDiagonal && (!IsWalkable(tileGrid, new GridCoordsType(current.i + iOffset, current.j), true) || !IsWalkable(tileGrid, new GridCoordsType(current.i, current.j + jOffset), true)))
        {
            return;
        }

        if (canEnter != null && !canEnter(neighbor))
        {
            return;
        }

        if (noAllocCache.nearestCheckedTiles.Add(neighbor))
        {
            noAllocCache.nearestTilesToCheck.Enqueue(neighbor);
        }
    }

    private bool TryGetLedgeJumpNeighbor(TileType[,] tileGrid, GridCoordsType coords, int iOffset, int jOffset, out GridCoordsType jumpNeighbor)
    {
        jumpNeighbor = coords;
        GridCoordsType checkCoords = new(coords.i + iOffset, coords.j + jOffset);
        if (!IsBlockedOnlyByLedgeInDirection(tileGrid, checkCoords, iOffset, jOffset))
        {
            return false;
        }

        int customLedgeTiles = GetCustomLedgeTiles(tileGrid, checkCoords);
        if (customLedgeTiles > 0)
        {
            jumpNeighbor = GetCustomLedgeLanding(coords, iOffset, jOffset, customLedgeTiles);
            return IsInGridBounds(tileGrid, jumpNeighbor) && IsWalkable(tileGrid, jumpNeighbor);
        }

        int badNoColTileCount = 0;
        string ledgeTag = GetLedgeTagForDirection(iOffset, jOffset);
        bool slopeStreakBroken = false;
        int nonSlopeStreakTiles = 0;

        while (true)
        {
            checkCoords = new GridCoordsType(checkCoords.i + iOffset, checkCoords.j + jOffset);
            if (!IsInGridBounds(tileGrid, checkCoords))
            {
                return false;
            }

            if (IsWalkable(tileGrid, checkCoords))
            {
                jumpNeighbor = checkCoords;
                return true;
            }

            // Like the real jump's ledge height (TileInstance.GetLineLedgeHeight): past the slopes going the jump's way, only a few
            // more solid tiles can be jumped. Otherwise the scan ran through whole walls, i.e. 47 tiles across a cliff in lightworld
            if (!HasLedgeWayTile(tileGrid, checkCoords, iOffset, jOffset, ledgeTag)) slopeStreakBroken = true;
            if (slopeStreakBroken && ++nonSlopeStreakTiles > MaxNonSlopeLedgeJumpTiles)
            {
                return false;
            }

            // This means it's water or pit or the like - bad, don't continue in direction
            // Allow pit entrance so bots can jump into pit entrances from ledges
            // A gap followed by more of the ledge is part of the jump, like the real jump's ledge height
            if (tileGrid[checkCoords.i, checkCoords.j].hitboxMode == TileHitboxMode.None && !tileGrid[checkCoords.i, checkCoords.j].hasPitEntranceTag
                && !(TryGetTile(tileGrid, checkCoords.i + iOffset, checkCoords.j + jOffset, out TileType? nextTile) && nextTile != null && nextTile.HasTag(ledgeTag)))
            {
                // This counter ensures we still allow up ledge jump to work as the first tile it hits isn't walkable due to being too close to wall
                badNoColTileCount++;
                if (badNoColTileCount >= 2)
                {
                    return false;
                }
            }
        }
    }

    // Highest ledge number tag in the footprint, like the real jump taking the highest ledge touched
    int GetCustomLedgeTiles(TileType[,] tileGrid, GridCoordsType coords)
    {
        int max = 0;
        for (int i = coords.i; i <= coords.i + 1; i++)
        {
            for (int j = coords.j; j <= coords.j + 1; j++)
            {
                if (TryGetTile(tileGrid, i, j, out TileType? tile) && tile != null) max = Math.Max(max, tile.customLedgeTiles);
            }
        }
        return max;
    }

    // Where LedgeJumpState lands a body pushed flush against the ledge, rounded like Character.GetGridCoords. Side jumps also drop by the ledge's height
    static GridCoordsType GetCustomLedgeLanding(GridCoordsType coords, int iOffset, int jOffset, int ledgeTiles)
    {
        if (iOffset > 0) return new GridCoordsType(coords.i + ledgeTiles + 3, coords.j);
        if (iOffset < 0) return new GridCoordsType(coords.i - ledgeTiles - 3, coords.j);
        if (jOffset > 0) return new GridCoordsType(coords.i + ledgeTiles, coords.j + ledgeTiles + 4);
        return new GridCoordsType(coords.i + ledgeTiles, coords.j - ledgeTiles - 3);
    }

    // Whether any solid tile in the footprint slopes the jump's way, contributes to ledge height, or is more of the ledge.
    // A copy of the real jump's rules in TileInstance.GetLedgeHeightTileInfo (engine), so if you change one, change the other
    private bool HasLedgeWayTile(TileType[,] tileGrid, GridCoordsType coords, int iOffset, int jOffset, string ledgeTag)
    {
        for (int i = coords.i; i <= coords.i + 1; i++)
        {
            for (int j = coords.j; j <= coords.j + 1; j++)
            {
                if (IsTileWalkable(tileGrid, i, j) || !TryGetTile(tileGrid, i, j, out TileType? tile) || tile == null) continue;
                if (tile.HasTag(ledgeTag) || tile.HasTag(TileTag.LedgeHeightContributor)) return true;
                (int slopeI, int slopeJ) = GetSlopeDir(tile);
                if (slopeI * iOffset + slopeJ * jOffset > 0) return true;
            }
        }
        return false;
    }

    static (int i, int j) GetSlopeDir(TileType tile)
    {
        if (tile.HasTag(TileTag.SlopeLeft)) return (0, -1);
        if (tile.HasTag(TileTag.SlopeRight)) return (0, 1);
        if (tile.HasTag(TileTag.SlopeUp)) return (-1, 0);
        if (tile.HasTag(TileTag.SlopeDown)) return (1, 0);
        if (tile.HasTag(TileTag.SlopeUpLeft)) return (-1, -1);
        if (tile.HasTag(TileTag.SlopeUpRight)) return (-1, 1);
        if (tile.HasTag(TileTag.SlopeDownLeft)) return (1, -1);
        if (tile.HasTag(TileTag.SlopeDownRight)) return (1, 1);
        return (0, 0);
    }

    // Is this attempted move blocked only by a ledge that the character is allowed to jump over in this direction?
    private bool IsBlockedOnlyByLedgeInDirection(TileType[,] tileGrid, GridCoordsType coords, int iOffset, int jOffset)
    {
        string ledgeTag = GetLedgeTagForDirection(iOffset, jOffset);
        bool foundBlockingLedge = false;

        for (int i = coords.i; i <= coords.i + 1; i++)
        {
            for (int j = coords.j; j <= coords.j + 1; j++)
            {
                if (IsTileWalkable(tileGrid, i, j))
                {
                    continue;
                }

                if (!TryGetTile(tileGrid, i, j, out TileType? tile) || tile == null || !tile.HasTag(ledgeTag))
                {
                    return false;
                }

                if (canUseLedgeTile != null && !canUseLedgeTile(new GridCoordsType(i, j)))
                {
                    return false;
                }

                foundBlockingLedge = true;
            }
        }

        return foundBlockingLedge;
    }

    private bool TryGetPathEndpoint(TileType[,] tileGrid, GridCoordsType requestedCoords, out GridCoordsType pathCoords)
    {
        pathCoords = requestedCoords;
        if (IsInGridBounds(tileGrid, requestedCoords))
        {
            return true;
        }

        int maxI = tileGrid.GetLength(0) - 2;
        int maxJ = tileGrid.GetLength(1) - 2;
        if (maxI < 0 || maxJ < 0)
        {
            return false;
        }

        int i = Math.Clamp(requestedCoords.i, 0, maxI);
        int j = Math.Clamp(requestedCoords.j, 0, maxJ);
        pathCoords = new GridCoordsType(i, j);
        return true;
    }

    private bool IsInGridBounds(TileType[,] tileGrid, GridCoordsType coords)
    {
        return coords.i >= 0
            && coords.j >= 0
            && coords.i + 1 < tileGrid.GetLength(0)
            && coords.j + 1 < tileGrid.GetLength(1);
    }

    private bool TryGetTile(TileType[,] tileGrid, int i, int j, out TileType? tile)
    {
        tile = null;
        if (i < 0 || i >= tileGrid.GetLength(0) || j < 0 || j >= tileGrid.GetLength(1))
        {
            return false;
        }

        tile = tileGrid[i, j];
        return true;
    }

    private string GetLedgeTagForDirection(int iOffset, int jOffset)
    {
        if (iOffset < 0) return TileTag.LedgeUp;
        if (iOffset > 0) return TileTag.LedgeDown;
        if (jOffset < 0) return TileTag.LedgeLeft;
        if (jOffset > 0) return TileTag.LedgeRight;
        throw new ArgumentException("Direction cannot be zero.");
    }

    public bool IsWalkable(TileType[,] tileGrid, GridCoordsType coords, bool allowDiagonal = false)
    {
        return IsTileWalkable(tileGrid, coords.i, coords.j, allowDiagonal)
            && IsTileWalkable(tileGrid, coords.i, coords.j + 1, allowDiagonal)
            && IsTileWalkable(tileGrid, coords.i + 1, coords.j, allowDiagonal)
            && IsTileWalkable(tileGrid, coords.i + 1, coords.j + 1, allowDiagonal);
    }

    public bool IsTileWalkable(TileType[,] tileGrid, int i, int j, bool allowDiagonal = false)
    {
        if (i < 0 || i >= tileGrid.GetLength(0) || j < 0 || j >= tileGrid.GetLength(1))
        {
            return false;
        }

        TileType tile = tileGrid[i, j];
        if (isDestPitEntrance && tile.hasPitEntranceTag)
        {
            return true;
        }

        if (allowDiagonal && tile.IsDiagonalHitbox())
        {
            return true;
        }

        return isTilePathable(tile, new GridCoordsType(i, j));
    }

    private double Heuristic(GridCoordsType from, GridCoordsType to)
    {
        int iDistance = Math.Abs(from.i - to.i);
        int jDistance = Math.Abs(from.j - to.j);
        int diagonalDistance = Math.Min(iDistance, jDistance);
        int straightDistance = Math.Max(iDistance, jDistance) - diagonalDistance;
        return straightDistance + Math.Sqrt(2) * diagonalDistance;
    }

    private void ReconstructPath(List<GridCoordsType> path, Dictionary<GridCoordsType, GridCoordsType> cameFrom, GridCoordsType current)
    {
        using var pathContext = noAllocCache.reconstructedPath.Use();
        List<GridCoordsType> pathResults = pathContext.list;
        pathResults.Add(current);
        while (cameFrom.TryGetValue(current, out GridCoordsType previous))
        {
            current = previous;
            pathResults.Add(current);
        }

        for (int i = pathResults.Count - 1; i >= 0; i--)
        {
            path.Add(pathResults[i]);
        }
    }

    static void LogVisit(PathfinderLog log, GridCoordsType coords)
    {
        System.Text.StringBuilder? sb = log.BeginVisit();
        if (sb != null) AppendCoords(sb, coords);
    }

    static System.Text.StringBuilder AppendCoords(System.Text.StringBuilder sb, GridCoordsType coords)
    {
        return sb.Append(coords.i).Append(':').Append(coords.j);
    }

    TilePathfinderNoAllocCache GetNoAllocCache()
    {
        if (noAllocCache == null)
        {
            throw new InvalidOperationException("TilePathfinder requires a TilePathfinderNoAllocCache for pathfinding queries.");
        }

        return noAllocCache;
    }
}
