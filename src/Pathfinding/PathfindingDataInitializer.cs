namespace Pathfinding;

using Shared;

#if ENGINE
using TileType = Royale2D.TileData;
using TileClumpType = Royale2D.TileClump;
#else
using TileType = Shared.Tile;
using TileClumpType = Shared.TileClumpModel;
#endif

public static class PathfindingDataInitializer
{
    public static void InitTileClumpTypesForNav(Dictionary<int, TileType> tileset, List<TileClumpType> tileClumps)
    {
        foreach (TileType tile in tileset.Values)
        {
            tile.tileClumpTypeForNav = TileClumpTypeForNav.None;
        }

        foreach (TileClumpType tileClump in tileClumps)
        {
            TileClumpTypeForNav? tileClumpTypeForNav = GetTileClumpTypeForNav(tileClump.name);
            if (tileClumpTypeForNav == null)
            {
                continue;
            }

            foreach (int tileId in tileClump.tileIds)
            {
                if (tileset.TryGetValue(tileId, out TileType? tile))
                {
                    tile.tileClumpTypeForNav = tileClumpTypeForNav.Value;
                }
            }
        }
    }

    public static TileClumpTypeForNav? GetTileClumpTypeForNav(string tileClumpName)
    {
        if (tileClumpName.StartsWith("Bush"))
        {
            return TileClumpTypeForNav.Bush;
        }
        if (tileClumpName.StartsWith("Pot") && !tileClumpName.EndsWith("Base"))
        {
            return TileClumpTypeForNav.Pot;
        }
        if (tileClumpName.StartsWith("RockGray"))
        {
            return TileClumpTypeForNav.LightRock;
        }
        if (tileClumpName.StartsWith("RockBlack"))
        {
            return TileClumpTypeForNav.HeavyRock;
        }
        if (tileClumpName.StartsWith("RockPile"))
        {
            return TileClumpTypeForNav.RockPile;
        }
        if (tileClumpName.StartsWith("CW") && !tileClumpName.EndsWith("Open"))
        {
            return TileClumpTypeForNav.CrackedWall;
        }
        if (tileClumpName.StartsWith("SCW") && !tileClumpName.EndsWith("Open"))
        {
            return TileClumpTypeForNav.SuperCrackedWall;
        }
        if (tileClumpName.StartsWith("Stake"))
        {
            return TileClumpTypeForNav.Stake;
        }
        if (tileClumpName.StartsWith("Door") && !tileClumpName.EndsWith("Open"))
        {
            return TileClumpTypeForNav.Door;
        }

        return null;
    }
}
