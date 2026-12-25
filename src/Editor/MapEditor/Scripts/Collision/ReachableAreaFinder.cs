using Shared;

namespace MapEditor;

public record ReachableAreaExit(GridCoords coords, bool isVoid, List<GridCoords> tiles, List<(GridCoords from, GridCoords to)> jumps);

/*
Flood fills everywhere a character can walk, swim or ledge jump to in a map section, pixel by pixel with the character's 16x16 wall
collider, starting from its nav nodes. Anything breakable (bushes, rocks, cracked walls) counts as already broken. Entrances stop the fill.

An exit is a spot past the section's edge or on a tile that's transparent on every layer, so it means there's a hole in the collision.

Ledge jumps are a copy of the engine's rules in TileInstance.GetLineLedgeHeight and LedgeJumpState. Hookshots and the like aren't covered.
*/
public class ReachableAreaFinder
{
    const int TS = 8;
    const int BodySize = 16;
    // The engine's TileInstance.MaxNonSlopeLedgeHeightTiles and CharMoveStrategy.MaxExtraLedgeJumpTiles
    const int MaxNonSlopeLedgeHeightTiles = 3;
    const int MaxExtraLedgeJumpTiles = 3;
    const int MaxEntranceSeedSteps = 64;

    const byte Unvisited = 0;
    const byte Seed = 1;
    const byte FirstWalkDir = 2;
    const byte Jump = 6;

    static readonly (int x, int y)[] WalkDirs = [(1, 0), (-1, 0), (0, 1), (0, -1)];

    struct TileInfo
    {
        public TileHitboxMode hitboxMode;
        public (int x, int y) ledgeDir;
        public (int x, int y) slopeDir;
        public int customLedgeTiles;
        public bool isLedgeHeightContributor;
    }

    readonly MapSectionModel mapSection;
    readonly int rows;
    readonly int cols;
    readonly int widthPixels;
    readonly int heightPixels;
    // Positions are the body's top left, from fully past one edge to fully past the other
    readonly int stride;
    readonly byte[] visited;
    readonly Dictionary<int, int> jumpToFrom = [];
    readonly Queue<int> queue = [];
    readonly TileInfo[][,] layers;
    // Bit per TileHitboxMode on any gameplay layer
    readonly byte[,] hitboxes;
    readonly bool[,] pits;
    readonly bool[,] voids;
    readonly List<MyRect> entranceRects = [];

    public bool hasSeeds => seedCount > 0;
    int seedCount;
    public readonly List<ReachableAreaExit> exits = [];
    // Tiles a character can stand entirely over
    public readonly bool[,] reachableTiles;

    public ReachableAreaFinder(MapSectionModel mapSection, Dictionary<int, Tile> idToTile, List<TileClumpModel> tileClumps)
    {
        this.mapSection = mapSection;
        rows = mapSection.rowCount;
        cols = mapSection.colCount;
        widthPixels = cols * TS;
        heightPixels = rows * TS;
        stride = widthPixels + BodySize + 1;
        visited = new byte[stride * (heightPixels + BodySize + 1)];
        hitboxes = new byte[rows, cols];
        pits = new bool[rows, cols];
        voids = new bool[rows, cols];
        reachableTiles = new bool[rows, cols];
        layers = new TileInfo[mapSection.layers.Count - mapSection.baseLayerIndex][,];

        InitTiles(idToTile, tileClumps);
        InitEntranceRects();
        AddSeeds();
        Fill();
        InitReachableTiles();
    }

    void InitTiles(Dictionary<int, Tile> idToTile, List<TileClumpModel> tileClumps)
    {
        Dictionary<int, TileInfo> idToInfo = [];
        for (int i = 0; i < rows; i++)
        {
            for (int j = 0; j < cols; j++)
            {
                voids[i, j] = mapSection.layers.All(layer => layer.tileGrid[i, j] == Tile.TransparentTileId);
            }
        }

        for (int layerIndex = 0; layerIndex < layers.Length; layerIndex++)
        {
            int[,] tileGrid = GetTileGridWithOpenedClumps(mapSection.layers[mapSection.baseLayerIndex + layerIndex].tileGrid, tileClumps);
            layers[layerIndex] = new TileInfo[rows, cols];
            for (int i = 0; i < rows; i++)
            {
                for (int j = 0; j < cols; j++)
                {
                    int tileId = tileGrid[i, j];
                    if (tileId == Tile.TransparentTileId || !idToTile.TryGetValue(tileId, out Tile? tile)) continue;
                    if (!idToInfo.TryGetValue(tileId, out TileInfo info)) idToInfo[tileId] = info = GetTileInfo(tile);
                    layers[layerIndex][i, j] = info;
                    if (info.hitboxMode != TileHitboxMode.None) hitboxes[i, j] |= (byte)(1 << (int)info.hitboxMode);
                    if (tile.hasPitTag) pits[i, j] = true;
                }
            }
        }
    }

    public static int[,] GetTileGridWithOpenedClumps(int[,] tileGrid, List<TileClumpModel> tileClumps)
    {
        int[,] openedTileGrid = (int[,])tileGrid.Clone();
        Dictionary<string, TileClumpModel> nameToClump = [];
        foreach (TileClumpModel tileClump in tileClumps) nameToClump[tileClump.name] = tileClump;
        Dictionary<int, List<(TileClumpModel from, TileClumpModel to)>> firstTileIdToTransforms = [];
        foreach (TileClumpModel tileClump in tileClumps)
        {
            string transformName = (tileClump.transformTileClumpNameCsv ?? "").Split(',')[0].Trim();
            if (!nameToClump.TryGetValue(transformName, out TileClumpModel? transform)) continue;
            int firstTileId = tileClump.tileIds[0, 0];
            if (!firstTileIdToTransforms.ContainsKey(firstTileId)) firstTileIdToTransforms[firstTileId] = [];
            firstTileIdToTransforms[firstTileId].Add((tileClump, transform));
        }

        for (int i = 0; i < tileGrid.GetLength(0); i++)
        {
            for (int j = 0; j < tileGrid.GetLength(1); j++)
            {
                if (!firstTileIdToTransforms.TryGetValue(tileGrid[i, j], out var transforms)) continue;
                foreach ((TileClumpModel from, TileClumpModel to) in transforms)
                {
                    if (!IsClumpAt(tileGrid, from.tileIds, i, j)) continue;
                    for (int ci = 0; ci < to.tileIds.GetLength(0) && i + ci < tileGrid.GetLength(0); ci++)
                    {
                        for (int cj = 0; cj < to.tileIds.GetLength(1) && j + cj < tileGrid.GetLength(1); cj++)
                        {
                            openedTileGrid[i + ci, j + cj] = to.tileIds[ci, cj];
                        }
                    }
                    break;
                }
            }
        }
        return openedTileGrid;
    }

    static bool IsClumpAt(int[,] tileGrid, int[,] clumpTileIds, int i, int j)
    {
        if (i + clumpTileIds.GetLength(0) > tileGrid.GetLength(0) || j + clumpTileIds.GetLength(1) > tileGrid.GetLength(1)) return false;
        for (int ci = 0; ci < clumpTileIds.GetLength(0); ci++)
        {
            for (int cj = 0; cj < clumpTileIds.GetLength(1); cj++)
            {
                if (tileGrid[i + ci, j + cj] != clumpTileIds[ci, cj]) return false;
            }
        }
        return true;
    }

    static TileInfo GetTileInfo(Tile tile)
    {
        string[] tags = Tile.ParseTagsCsv(tile.tags);
        return new TileInfo
        {
            hitboxMode = tile.hitboxMode,
            ledgeDir = GetTagDir(tags, TileTag.LedgeLeft, TileTag.LedgeRight, TileTag.LedgeUp, TileTag.LedgeDown,
                TileTag.LedgeUpLeft, TileTag.LedgeUpRight, TileTag.LedgeDownLeft, TileTag.LedgeDownRight),
            slopeDir = GetTagDir(tags, TileTag.SlopeLeft, TileTag.SlopeRight, TileTag.SlopeUp, TileTag.SlopeDown,
                TileTag.SlopeUpLeft, TileTag.SlopeUpRight, TileTag.SlopeDownLeft, TileTag.SlopeDownRight),
            customLedgeTiles = TileTag.GetCustomLedgeTiles(tags),
            isLedgeHeightContributor = tags.Contains(TileTag.LedgeHeightContributor),
        };
    }

    static (int x, int y) GetTagDir(string[] tags, string left, string right, string up, string down, string upLeft, string upRight, string downLeft, string downRight)
    {
        if (tags.Contains(left)) return (-1, 0);
        if (tags.Contains(right)) return (1, 0);
        if (tags.Contains(up)) return (0, -1);
        if (tags.Contains(down)) return (0, 1);
        if (tags.Contains(upLeft)) return (-1, -1);
        if (tags.Contains(upRight)) return (1, -1);
        if (tags.Contains(downLeft)) return (-1, 1);
        if (tags.Contains(downRight)) return (1, 1);
        return (0, 0);
    }

    IEnumerable<(InstanceModel instance, EntranceData data)> GetEntrances()
    {
        foreach (InstanceModel instance in mapSection.instances)
        {
            if (instance.entranceData != null) yield return (instance, instance.entranceData);
        }
    }

    void InitEntranceRects()
    {
        foreach ((InstanceModel instance, EntranceData data) in GetEntrances())
        {
            // Only arrived at, so walking over one does nothing
            if (data.direction == EntranceData.Land) continue;
            int w = int.TryParse(data.width, out int parsedW) ? parsedW : 16;
            int h = int.TryParse(data.height, out int parsedH) ? parsedH : 16;
            entranceRects.Add(MyRect.CreateWH(instance.pos.x - w / 2, instance.pos.y - h / 2, w, h));
        }
    }

    void AddSeeds()
    {
        foreach (NavMeshNodeModel node in mapSection.navMesh?.nodes ?? [])
        {
            AddSeed(node.coords.j * TS, node.coords.i * TS);
        }
        if (seedCount > 0) return;

        // i.e. a room whose only node is on its entrance. An entrance's direction points into its own section
        foreach ((InstanceModel instance, EntranceData data) in GetEntrances())
        {
            (int dirX, int dirY) = data.direction switch
            {
                EntranceData.Up => (0, -1),
                EntranceData.Down => (0, 1),
                EntranceData.Left => (-1, 0),
                EntranceData.Right => (1, 0),
                _ => (0, 0),
            };
            if (data.direction == EntranceData.Fall) continue;
            int x = instance.pos.x - BodySize / 2;
            int y = instance.pos.y - BodySize / 2;
            for (int step = 0; step < MaxEntranceSeedSteps; step++)
            {
                if (AddSeed(x + dirX * step, y + dirY * step)) break;
            }
        }
    }

    bool AddSeed(int x, int y)
    {
        if (!IsInRange(x, y) || IsExit(x, y, out _) || !CanStand(x, y)) return false;
        seedCount++;
        int index = GetIndex(x, y);
        if (visited[index] != Unvisited) return true;
        visited[index] = Seed;
        queue.Enqueue(index);
        return true;
    }

    int GetIndex(int x, int y) => (y + BodySize) * stride + x + BodySize;
    (int x, int y) GetPos(int index) => (index % stride - BodySize, index / stride - BodySize);
    bool IsInRange(int x, int y) => x >= -BodySize && y >= -BodySize && x <= widthPixels && y <= heightPixels;
    static int FloorToTile(int pixel) => pixel >> 3;
    bool IsTileInBounds(int i, int j) => i >= 0 && j >= 0 && i < rows && j < cols;

    void Fill()
    {
        List<(int index, bool isVoid)> exitPositions = [];
        while (queue.Count > 0)
        {
            int index = queue.Dequeue();
            (int x, int y) = GetPos(index);
            if (IsExit(x, y, out bool isVoid))
            {
                exitPositions.Add((index, isVoid));
                continue;
            }

            for (int dir = 0; dir < WalkDirs.Length; dir++)
            {
                (int dirX, int dirY) = WalkDirs[dir];
                int newX = x + dirX;
                int newY = y + dirY;
                if (!IsInRange(newX, newY)) continue;
                int newIndex = GetIndex(newX, newY);
                if (visited[newIndex] != Unvisited) continue;
                if (HitsWall(newX, newY))
                {
                    TryLedgeJump(index, x, y, dirX, dirY);
                }
                else if (CanStand(newX, newY))
                {
                    visited[newIndex] = (byte)(FirstWalkDir + dir);
                    queue.Enqueue(newIndex);
                }
            }
        }
        GroupExits(exitPositions);
    }

    bool IsExit(int x, int y, out bool isVoid)
    {
        isVoid = false;
        if (x <= -BodySize || y <= -BodySize || x >= widthPixels || y >= heightPixels) return true;
        for (int i = FloorToTile(y); i <= FloorToTile(y + BodySize - 1); i++)
        {
            for (int j = FloorToTile(x); j <= FloorToTile(x + BodySize - 1); j++)
            {
                if (IsTileInBounds(i, j) && voids[i, j]) isVoid = true;
            }
        }
        return isVoid;
    }

    bool HitsWall(int x, int y)
    {
        for (int i = FloorToTile(y); i <= FloorToTile(y + BodySize - 1); i++)
        {
            for (int j = FloorToTile(x); j <= FloorToTile(x + BodySize - 1); j++)
            {
                if (IsTileInBounds(i, j) && HitsHitboxes(hitboxes[i, j], x - j * TS, y - i * TS)) return true;
            }
        }
        return false;
    }

    // x and y are the body's top left relative to the tile's, and the two are known to overlap
    static bool HitsHitboxes(byte hitboxBits, int x, int y)
    {
        if (hitboxBits == 0) return false;
        if (HasHitbox(hitboxBits, TileHitboxMode.FullTile)) return true;
        int x1 = Math.Max(x, 0);
        int y1 = Math.Max(y, 0);
        int x2 = Math.Min(x + BodySize, TS);
        int y2 = Math.Min(y + BodySize, TS);
        return HasHitbox(hitboxBits, TileHitboxMode.DiagTopLeft) && x1 + y1 < TS
            || HasHitbox(hitboxBits, TileHitboxMode.DiagTopRight) && x2 > y1
            || HasHitbox(hitboxBits, TileHitboxMode.DiagBotLeft) && y2 > x1
            || HasHitbox(hitboxBits, TileHitboxMode.DiagBotRight) && x2 + y2 > TS;
    }

    static bool HasHitbox(byte hitboxBits, TileHitboxMode hitboxMode) => (hitboxBits & (1 << (int)hitboxMode)) != 0;

    // Besides walls, entrances take the character away and pits drop them once their center is over one
    bool CanStand(int x, int y)
    {
        if (HitsWall(x, y)) return false;
        int centerI = FloorToTile(y + BodySize / 2);
        int centerJ = FloorToTile(x + BodySize / 2);
        if (IsTileInBounds(centerI, centerJ) && pits[centerI, centerJ]) return false;
        foreach (MyRect rect in entranceRects)
        {
            if (x < rect.x2 && x + BodySize > rect.x1 && y < rect.y2 && y + BodySize > rect.y1) return false;
        }
        return true;
    }

    void TryLedgeJump(int fromIndex, int x, int y, int dirX, int dirY)
    {
        int bestHeight = 0;
        (int x, int y) bestLedgeDir = (0, 0);
        int hitX = x + dirX;
        int hitY = y + dirY;
        for (int layerIndex = 0; layerIndex < layers.Length; layerIndex++)
        {
            for (int i = FloorToTile(hitY); i <= FloorToTile(hitY + BodySize - 1); i++)
            {
                for (int j = FloorToTile(hitX); j <= FloorToTile(hitX + BodySize - 1); j++)
                {
                    if (!IsTileInBounds(i, j)) continue;
                    TileInfo info = layers[layerIndex][i, j];
                    if (info.ledgeDir == (0, 0) || info.hitboxMode == TileHitboxMode.None) continue;
                    bool matchesMoveDir = info.ledgeDir.x * dirX + info.ledgeDir.y * dirY > 0;
                    if (!matchesMoveDir || !HitsHitboxes((byte)(1 << (int)info.hitboxMode), hitX - j * TS, hitY - i * TS)) continue;
                    int height = GetBodyLedgeHeight(layerIndex, i, j, info, x, y);
                    if (height <= bestHeight) continue;
                    bestHeight = height;
                    bestLedgeDir = info.ledgeDir;
                }
            }
        }
        if (bestHeight == 0) return;

        (int offsetX, int offsetY) = GetJumpOffset(bestLedgeDir, bestHeight);
        for (int extraTiles = 0; extraTiles <= MaxExtraLedgeJumpTiles; extraTiles++)
        {
            int landX = Math.Clamp(x + offsetX + bestLedgeDir.x * extraTiles * TS, -BodySize, widthPixels);
            int landY = Math.Clamp(y + offsetY + bestLedgeDir.y * extraTiles * TS, -BodySize, heightPixels);
            if (HitsWall(landX, landY)) continue;
            int landIndex = GetIndex(landX, landY);
            if (visited[landIndex] == Unvisited && CanStand(landX, landY))
            {
                visited[landIndex] = Jump;
                jumpToFrom[landIndex] = fromIndex;
                queue.Enqueue(landIndex);
            }
            return;
        }
    }

    static (int x, int y) GetJumpOffset((int x, int y) ledgeDir, int height)
    {
        int heightPixels = height * TS;
        if (ledgeDir.x == 0) return (0, ledgeDir.y > 0 ? heightPixels + 3 * TS : -heightPixels - 7 * TS / 2);
        if (ledgeDir.y == 0) return (ledgeDir.x * (heightPixels + 7 * TS / 2), heightPixels);
        int distance = heightPixels + (ledgeDir.y > 0 ? 2 : 3) * TS;
        return (ledgeDir.x * distance, ledgeDir.y * distance);
    }

    int GetBodyLedgeHeight(int layerIndex, int i, int j, TileInfo info, int x, int y)
    {
        if (info.customLedgeTiles > 0) return info.customLedgeTiles;
        (int x, int y) dir = info.ledgeDir;
        if (dir.x != 0 && dir.y != 0) return GetLineLedgeHeight(layerIndex, i, j, dir);

        int maxHeight = 0;
        int start = FloorToTile(dir.y != 0 ? x : y);
        int end = FloorToTile((dir.y != 0 ? x : y) + BodySize - 1);
        for (int line = start; line <= end; line++)
        {
            int height = dir.y != 0 ? GetLineLedgeHeight(layerIndex, i, line, dir) : GetLineLedgeHeight(layerIndex, line, j, dir);
            maxHeight = Math.Max(maxHeight, height);
        }
        return maxHeight;
    }

    int GetLineLedgeHeight(int layerIndex, int i, int j, (int x, int y) dir)
    {
        int height = 0;
        int nonSlopeTiles = 0;
        bool slopeStreakBroken = false;
        while (true)
        {
            int nextI = i + dir.y * (height + 1);
            int nextJ = j + dir.x * (height + 1);
            GetLedgeHeightTileInfo(layerIndex, nextI, nextJ, dir, out bool isSolid, out bool isSlope);
            if (!isSolid)
            {
                bool isStraight = dir.x == 0 || dir.y == 0;
                if (!isStraight || !HasLedgeWithDir(layerIndex, nextI + dir.y, nextJ + dir.x, dir)) return height;
                if (slopeStreakBroken) nonSlopeTiles += 2;
                height += 2;
            }
            else
            {
                if (!isSlope) slopeStreakBroken = true;
                if (slopeStreakBroken) nonSlopeTiles++;
                height++;
            }
            if (nonSlopeTiles > MaxNonSlopeLedgeHeightTiles) return 0;
        }
    }

    void GetLedgeHeightTileInfo(int startLayerIndex, int i, int j, (int x, int y) dir, out bool isSolid, out bool isSlope)
    {
        isSolid = false;
        isSlope = false;
        if (!IsTileInBounds(i, j)) return;
        for (int layerIndex = startLayerIndex; layerIndex < layers.Length; layerIndex++)
        {
            TileInfo info = layers[layerIndex][i, j];
            if (info.hitboxMode != TileHitboxMode.None || info.isLedgeHeightContributor) isSolid = true;
            if (info.slopeDir.x * dir.x + info.slopeDir.y * dir.y > 0 || info.isLedgeHeightContributor) isSlope = true;
        }
    }

    bool HasLedgeWithDir(int startLayerIndex, int i, int j, (int x, int y) dir)
    {
        if (!IsTileInBounds(i, j)) return false;
        for (int layerIndex = startLayerIndex; layerIndex < layers.Length; layerIndex++)
        {
            if (layers[layerIndex][i, j].ledgeDir == dir) return true;
        }
        return false;
    }

    void GroupExits(List<(int index, bool isVoid)> exitPositions)
    {
        Dictionary<GridCoords, (int index, bool isVoid)> coordsToExit = [];
        foreach ((int index, bool isVoid) in exitPositions) coordsToExit.TryAdd(GetNearestTile(index), (index, isVoid));

        foreach (List<GridCoords> group in TileGroups.Group(coordsToExit.Keys))
        {
            // The fill spreads outward, so the first position found is the one closest to the hole
            GridCoords first = coordsToExit.Keys.First(group.Contains);
            (int index, bool isVoid) = coordsToExit[first];
            exits.Add(new ReachableAreaExit(first, isVoid, group, GetJumpsTo(index)));
        }
    }

    GridCoords GetNearestTile(int index)
    {
        (int x, int y) = GetPos(index);
        return new GridCoords(Math.Clamp(FloorToTile(y + BodySize / 2), 0, rows - 1), Math.Clamp(FloorToTile(x + BodySize / 2), 0, cols - 1));
    }

    List<(GridCoords from, GridCoords to)> GetJumpsTo(int index)
    {
        List<(GridCoords from, GridCoords to)> jumps = [];
        while (visited[index] != Seed)
        {
            if (visited[index] == Jump)
            {
                int fromIndex = jumpToFrom[index];
                jumps.Insert(0, (GetNearestTile(fromIndex), GetNearestTile(index)));
                index = fromIndex;
                continue;
            }
            (int dirX, int dirY) = WalkDirs[visited[index] - FirstWalkDir];
            index -= dirY * stride + dirX;
        }
        return jumps;
    }

    void InitReachableTiles()
    {
        for (int index = 0; index < visited.Length; index++)
        {
            if (visited[index] == Unvisited) continue;
            (int x, int y) = GetPos(index);
            for (int i = FloorToTile(y + TS - 1); i * TS + TS <= y + BodySize; i++)
            {
                for (int j = FloorToTile(x + TS - 1); j * TS + TS <= x + BodySize; j++)
                {
                    if (IsTileInBounds(i, j)) reachableTiles[i, j] = true;
                }
            }
        }
    }
}
