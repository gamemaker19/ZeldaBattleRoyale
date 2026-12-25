namespace Pathfinding;

#if ENGINE
using TileType = Royale2D.TileData;
using GridCoordsType = Royale2D.GridCoords;
#elif MAP_EDITOR
using TileType = Shared.Tile;
using GridCoordsType = Shared.GridCoords;
#endif

// Spikes hurt to stand on and cactus hurts to bump into. A cost rather than a wall, so a bot on spikes still finds the way off,
// and spikes that are the only way through stay pathable
public static class BotTileHazards
{
    public const double PathfindingCostMultiplier = 5;

    // A path tile is the top left of a 2x2 footprint, so this checks the footprint plus the ring of tiles around it
    public static bool IsNearHazard(TileType?[,] tileGrid, GridCoordsType coords)
    {
        return HasHazardIn(tileGrid, coords.i - 1, coords.j - 1, coords.i + 2, coords.j + 2);
    }

    public static bool IsFootprintOnHazard(TileType?[,] tileGrid, GridCoordsType coords)
    {
        return HasHazardIn(tileGrid, coords.i, coords.j, coords.i + 1, coords.j + 1);
    }

    static bool HasHazardIn(TileType?[,] tileGrid, int i1, int j1, int i2, int j2)
    {
        int iEnd = Math.Min(i2, tileGrid.GetLength(0) - 1);
        int jEnd = Math.Min(j2, tileGrid.GetLength(1) - 1);
        for (int i = Math.Max(i1, 0); i <= iEnd; i++)
        {
            for (int j = Math.Max(j1, 0); j <= jEnd; j++)
            {
                if (tileGrid[i, j]?.hasBotHazardTag == true) return true;
            }
        }
        return false;
    }
}
