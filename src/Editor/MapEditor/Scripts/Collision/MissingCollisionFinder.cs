using Shared;
using System.Drawing;

namespace MapEditor;

public record MissingCollisionSuspect(MapSectionModel mapSection, List<GridCoords> tiles, string reason);

/*
Guesses which tiles are missing collision, out of the ones characters can get onto. These are only suspects for someone to look over:
- Same art: tiles that look the same are usually solid
- Mirrored art: the tile flipped left to right is usually solid
- Walled in: wherever this tile is used, it's nearly surrounded by solid tiles, so it's likely part of a wall
- Breaks a pattern: next to the same neighbors, the tile here is nearly always solid
*/
public class MissingCollisionFinder
{
    // A room's corner tile has 5 of 8 solid neighbors, so this needs to be well above that
    const float WalledInMinSolidRatio = 0.8f;
    const float PatternMinSolidRatio = 0.85f;
    const int PatternMinSamples = 6;
    const int PatternMinNeighbors = 2;

    static readonly (int i, int j)[] NeighborDirs = [(-1, 0), (1, 0), (0, -1), (0, 1)];

    readonly List<MapSectionModel> mapSections;
    readonly Tileset tileset;
    readonly Dictionary<string, (int solid, int open)> hashToPlacedCounts = [];
    readonly Dictionary<int, (int solid, int total)> openTileIdToNeighborCounts = [];
    readonly Dictionary<(int dir, int neighborTileId), (int solid, int total)> neighborToCounts = [];
    readonly Dictionary<int, string?> tileIdToArtReason = [];

    public MissingCollisionFinder(List<MapSectionModel> mapSections, Tileset tileset)
    {
        this.mapSections = mapSections;
        this.tileset = tileset;
        foreach (MapSectionModel mapSection in mapSections) AddCounts(mapSection);
    }

    void AddCounts(MapSectionModel mapSection)
    {
        int[,] tileGrid = GetBaseTileGrid(mapSection);
        for (int i = 0; i < mapSection.rowCount; i++)
        {
            for (int j = 0; j < mapSection.colCount; j++)
            {
                int tileId = tileGrid[i, j];
                if (tileId == Tile.TransparentTileId) continue;

                string hash = tileset.GetTileById(tileId).hash;
                (int solid, int open) placed = hashToPlacedCounts.GetValueOrDefault(hash);
                hashToPlacedCounts[hash] = HasHitbox(tileId) ? (placed.solid + 1, placed.open) : (placed.solid, placed.open + 1);

                bool isSolid = IsSolid(mapSection, i, j);
                if (!isSolid)
                {
                    (int solid, int total) counts = openTileIdToNeighborCounts.GetValueOrDefault(tileId);
                    openTileIdToNeighborCounts[tileId] = (counts.solid + CountSolidNeighbors(mapSection, i, j), counts.total + 8);
                }

                for (int dir = 0; dir < NeighborDirs.Length; dir++)
                {
                    if (GetNeighborTileId(tileGrid, i, j, dir) is not int neighborTileId) continue;
                    (int solid, int total) counts = neighborToCounts.GetValueOrDefault((dir, neighborTileId));
                    neighborToCounts[(dir, neighborTileId)] = (counts.solid + (isSolid ? 1 : 0), counts.total + 1);
                }
            }
        }
    }

    public List<MissingCollisionSuspect> Find(MapSectionModel mapSection, bool[,] reachableTiles)
    {
        int[,] tileGrid = GetBaseTileGrid(mapSection);
        Dictionary<GridCoords, string> coordsToReason = [];
        for (int i = 0; i < mapSection.rowCount; i++)
        {
            for (int j = 0; j < mapSection.colCount; j++)
            {
                // Reachable tiles that are solid were opened by breaking something
                if (!reachableTiles[i, j] || tileGrid[i, j] == Tile.TransparentTileId || IsSolid(mapSection, i, j)) continue;
                if (GetReason(tileGrid, i, j) is string reason) coordsToReason[new GridCoords(i, j)] = reason;
            }
        }
        return TileGroups.Group(coordsToReason.Keys)
            .SelectList(tiles => new MissingCollisionSuspect(mapSection, tiles, string.Join(", ", tiles.Select(tile => coordsToReason[tile]).Distinct())));
    }

    string? GetReason(int[,] tileGrid, int i, int j)
    {
        int tileId = tileGrid[i, j];
        if (!tileIdToArtReason.TryGetValue(tileId, out string? reason)) tileIdToArtReason[tileId] = reason = GetArtReason(tileId);
        if (reason != null) return reason;

        (int solid, int total) counts = openTileIdToNeighborCounts[tileId];
        if (counts.solid >= counts.total * WalledInMinSolidRatio) return "walled in";

        int solidPatternNeighbors = 0;
        for (int dir = 0; dir < NeighborDirs.Length; dir++)
        {
            if (GetNeighborTileId(tileGrid, i, j, dir) is not int neighborTileId) continue;
            (int solid, int total) = neighborToCounts[(dir, neighborTileId)];
            // Leaves out this tile, which is in the counts too
            if (total - 1 >= PatternMinSamples && solid >= (total - 1) * PatternMinSolidRatio) solidPatternNeighbors++;
        }
        return solidPatternNeighbors >= PatternMinNeighbors ? "breaks a pattern" : null;
    }

    string? GetArtReason(int tileId)
    {
        string hash = tileset.GetTileById(tileId).hash;
        if (IsUsuallySolid(hash, hash)) return "same art is usually solid";

        Color[,] colors = tileset.GetColorsFromTileHash(hash, true);
        int size = colors.GetLength(1);
        for (int i = 0; i < colors.GetLength(0); i++)
        {
            for (int j = 0; j < size / 2; j++)
            {
                (colors[i, j], colors[i, size - 1 - j]) = (colors[i, size - 1 - j], colors[i, j]);
            }
        }
        string mirroredHash = tileset.GetTileHashFromColors(colors);
        return mirroredHash != hash && IsUsuallySolid(mirroredHash, hash) ? "mirrored art is usually solid" : null;
    }

    bool IsUsuallySolid(string hash, string openHash)
    {
        return hashToPlacedCounts.TryGetValue(hash, out (int solid, int open) counts) && counts.solid > counts.open
            && counts.solid >= hashToPlacedCounts[openHash].open;
    }

    static int[,] GetBaseTileGrid(MapSectionModel mapSection) => mapSection.layers[mapSection.baseLayerIndex].tileGrid;

    bool HasHitbox(int tileId) => tileset.GetTileById(tileId).hitboxMode != TileHitboxMode.None;

    bool IsSolid(MapSectionModel mapSection, int i, int j)
    {
        for (int layerIndex = mapSection.baseLayerIndex; layerIndex < mapSection.layers.Count; layerIndex++)
        {
            if (HasHitbox(mapSection.layers[layerIndex].tileGrid[i, j])) return true;
        }
        return false;
    }

    int CountSolidNeighbors(MapSectionModel mapSection, int i, int j)
    {
        int count = 0;
        for (int ni = i - 1; ni <= i + 1; ni++)
        {
            for (int nj = j - 1; nj <= j + 1; nj++)
            {
                if (ni == i && nj == j) continue;
                bool isInBounds = ni >= 0 && nj >= 0 && ni < mapSection.rowCount && nj < mapSection.colCount;
                if (!isInBounds || IsSolid(mapSection, ni, nj)) count++;
            }
        }
        return count;
    }

    static int? GetNeighborTileId(int[,] tileGrid, int i, int j, int dir)
    {
        int ni = i + NeighborDirs[dir].i;
        int nj = j + NeighborDirs[dir].j;
        if (ni < 0 || nj < 0 || ni >= tileGrid.GetLength(0) || nj >= tileGrid.GetLength(1)) return null;
        return tileGrid[ni, nj];
    }
}
