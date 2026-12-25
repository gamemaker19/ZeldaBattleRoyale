using Royale2D;
using Pathfinding;
using Shared;
using GridCoordsType = Royale2D.GridCoords;

namespace Tests;

[TestClass]
public class PathfinderTests
{
    [TestMethod]
    public void NodePathfinderCostsCrossSectionNeighborsAsPortalStep()
    {
        NavMeshNode start = CreateNavMeshNode(0, NavMeshNodeType.Default, 0, 0, "main");
        NavMeshNode outsideEntrance = CreateNavMeshNode(1, NavMeshNodeType.Entrance, 1, 0, "main");
        NavMeshNode insideEntrance = CreateNavMeshNode(2, NavMeshNodeType.Entrance, 1000, 1000, "house");
        NavMeshNode indoorChest = CreateNavMeshNode(3, NavMeshNodeType.Chest, 1000, 1001, "house");
        NavMeshNode outsideChest = CreateNavMeshNode(4, NavMeshNodeType.Chest, 10, 0, "main");

        start.neighbors.Add(outsideEntrance);
        start.neighbors.Add(outsideChest);
        outsideEntrance.neighbors.Add(insideEntrance);
        insideEntrance.neighbors.Add(indoorChest);

        NodePathfinder pathfinder = new(new NodePathfinderNoAllocCache());
        List<NavMeshNode> path = pathfinder.FindPathToNearestNode(
            start,
            node => node.type == NavMeshNodeType.Chest,
            _ => 1);

        Assert.AreEqual(indoorChest, path[^1]);
    }

    [TestMethod]
    public void NodePathfinderIgnoresImpassableNodes()
    {
        NavMeshNode start = CreateNavMeshNode(0, NavMeshNodeType.Default, 0, 0, "main");
        NavMeshNode blockedEntrance = CreateNavMeshNode(1, NavMeshNodeType.Entrance, 1, 0, "main");
        NavMeshNode indoorChest = CreateNavMeshNode(2, NavMeshNodeType.Chest, 2, 0, "main");
        NavMeshNode outsideChest = CreateNavMeshNode(3, NavMeshNodeType.Chest, 10, 0, "main");

        start.neighbors.Add(blockedEntrance);
        start.neighbors.Add(outsideChest);
        blockedEntrance.neighbors.Add(indoorChest);

        NodePathfinder pathfinder = new(new NodePathfinderNoAllocCache());
        static bool IsNodePathable(NavMeshNode node) => node.id != 1;

        List<NavMeshNode> nearestChestPath = pathfinder.FindPathToNearestNode(
            start,
            node => node.type == NavMeshNodeType.Chest,
            _ => 1,
            IsNodePathable);

        List<NavMeshNode> blockedPath = pathfinder.FindBestPath(
            start,
            indoorChest,
            _ => 1,
            IsNodePathable);

        Assert.AreEqual(outsideChest, nearestChestPath[^1]);
        Assert.AreEqual(0, blockedPath.Count);
    }

    [TestMethod]
    public void NodePathfinderIgnoresImpassableLinks()
    {
        NavMeshNode start = CreateNavMeshNode(0, NavMeshNodeType.Default, 0, 0, "main");
        NavMeshNode blockedEntrance = CreateNavMeshNode(1, NavMeshNodeType.Entrance, 1, 0, "main");
        NavMeshNode indoorChest = CreateNavMeshNode(2, NavMeshNodeType.Chest, 2, 0, "main");
        NavMeshNode outsideChest = CreateNavMeshNode(3, NavMeshNodeType.Chest, 10, 0, "main");

        start.neighbors.Add(blockedEntrance);
        start.neighbors.Add(outsideChest);
        blockedEntrance.neighbors.Add(indoorChest);

        NodePathfinder pathfinder = new(new NodePathfinderNoAllocCache());
        static bool IsLinkPathable(NavMeshNode from, NavMeshNode to) => from.id != 0 || to.id != 1;

        List<NavMeshNode> nearestChestPath = pathfinder.FindPathToNearestNode(
            start,
            node => node.type == NavMeshNodeType.Chest,
            _ => 1,
            isLinkPathable: IsLinkPathable);

        List<NavMeshNode> blockedPath = pathfinder.FindBestPath(
            start,
            indoorChest,
            _ => 1,
            isLinkPathable: IsLinkPathable);

        Assert.AreEqual(outsideChest, nearestChestPath[^1]);
        Assert.AreEqual(0, blockedPath.Count);
    }

    [TestMethod]
    public void FindNearestTileReturnsReachableMatchingTile()
    {
        TileData floor = CreateTile(TileHitboxMode.None);
        TileData wall = CreateTile(TileHitboxMode.FullTile);
        TileData[,] tileGrid = CreateTileGrid(6, 6, floor);
        for (int i = 0; i < tileGrid.GetLength(0); i++)
        {
            tileGrid[i, 2] = wall;
        }

        TilePathfinder pathfinder = CreatePathfinder(floor, wall);

        GridCoordsType? nearestTile = pathfinder.FindNearestTile(
            tileGrid,
            new GridCoordsType(1, 0),
            coords => coords is { i: 1, j: 3 } or { i: 3, j: 0 },
            maxVisitedTiles: 100);

        Assert.AreEqual(new GridCoordsType(3, 0), nearestTile);
    }

    [TestMethod]
    public void FindNearestTileReturnsNullWhenMaxVisitedTilesIsExceeded()
    {
        TileData floor = CreateTile(TileHitboxMode.None);
        TileData[,] tileGrid = CreateTileGrid(5, 5, floor);
        TilePathfinder pathfinder = CreatePathfinder(floor);

        GridCoordsType? nearestTile = pathfinder.FindNearestTile(
            tileGrid,
            new GridCoordsType(0, 0),
            coords => coords is { i: 1, j: 0 },
            maxVisitedTiles: 2);

        Assert.IsFalse(nearestTile.HasValue);
    }

    [TestMethod]
    public void FindBestPathOnlyCrossesLiftableClumpsWhenIgnored()
    {
        TileData floor = CreateTile(TileHitboxMode.None);
        TileData bush = CreateTile(TileHitboxMode.FullTile, TileClumpTypeForNav.Bush);
        TileData pot = CreateTile(TileHitboxMode.FullTile, TileClumpTypeForNav.Pot);
        TileData[,] tileGrid = CreateTileGrid(4, 5, floor);
        for (int i = 0; i < tileGrid.GetLength(0); i++)
        {
            tileGrid[i, 2] = i % 2 == 0 ? bush : pot;
        }

        TilePathfinder pathfinder = CreatePathfinder(IsDefaultTilePathable, floor, bush);
        TilePathfinder ignoredClumpPathfinder = CreatePathfinder(
            (tile, _) => tile.hitboxMode == TileHitboxMode.None || tile.tileClumpTypeForNav is TileClumpTypeForNav.Door or TileClumpTypeForNav.Bush or TileClumpTypeForNav.Pot,
            floor,
            bush);
        bush.tileClumpTypeForNav = TileClumpTypeForNav.Bush;
        pot.tileClumpTypeForNav = TileClumpTypeForNav.Pot;

        List<GridCoordsType> blockedPath = FindBestPath(
            pathfinder,
            tileGrid,
            new GridCoordsType(1, 0),
            new GridCoordsType(1, 3),
            int.MaxValue);

        List<GridCoordsType> ignoredBushPath = FindBestPath(
            ignoredClumpPathfinder,
            tileGrid,
            new GridCoordsType(1, 0),
            new GridCoordsType(1, 3),
            int.MaxValue);

        Assert.AreEqual(0, blockedPath.Count);
        Assert.IsTrue(ignoredBushPath.Count > 0);
        Assert.AreEqual(new GridCoordsType(1, 3), ignoredBushPath[^1]);
    }

    [TestMethod]
    public void PathfinderClassifiesPotClumpsForNavigation()
    {
        TileData potTile = CreateTile(10, TileHitboxMode.FullTile);
        TileData potBaseTile = CreateTile(11, TileHitboxMode.None);
        Dictionary<int, TileData> tiles = new()
        {
            [potTile.id] = potTile,
            [potBaseTile.id] = potBaseTile
        };
        List<TileClump> tileClumps =
        [
            CreateTileClump("PotGreen", potTile.id),
            CreateTileClump("PotGreenBase", potBaseTile.id)
        ];

        PathfindingDataInitializer.InitTileClumpTypesForNav(tiles, tileClumps);

        Assert.AreEqual(TileClumpTypeForNav.Pot, potTile.tileClumpTypeForNav);
        Assert.AreEqual(TileClumpTypeForNav.None, potBaseTile.tileClumpTypeForNav);
    }

    [TestMethod]
    public void PathfinderDoesNotClassifyOpenDoorClumpsForNavigation()
    {
        TileData closedDoorTile = CreateTile(10, TileHitboxMode.FullTile);
        TileData openDoorTile = CreateTile(11, TileHitboxMode.FullTile);
        Dictionary<int, TileData> tiles = new()
        {
            [closedDoorTile.id] = closedDoorTile,
            [openDoorTile.id] = openDoorTile
        };
        List<TileClump> tileClumps =
        [
            CreateTileClump("DoorBlue", closedDoorTile.id),
            CreateTileClump("DoorBlueOpen", openDoorTile.id)
        ];

        PathfindingDataInitializer.InitTileClumpTypesForNav(tiles, tileClumps);

        Assert.AreEqual(TileClumpTypeForNav.Door, closedDoorTile.tileClumpTypeForNav);
        Assert.AreEqual(TileClumpTypeForNav.None, openDoorTile.tileClumpTypeForNav);
    }

    [TestMethod]
    public void PathfinderClassifiesRockPileClumpsForNavigation()
    {
        TileData rockPileTile = CreateTile(10, TileHitboxMode.FullTile);
        Dictionary<int, TileData> tiles = new()
        {
            [rockPileTile.id] = rockPileTile
        };
        List<TileClump> tileClumps =
        [
            CreateTileClump("RockPile", rockPileTile.id)
        ];

        PathfindingDataInitializer.InitTileClumpTypesForNav(tiles, tileClumps);

        Assert.AreEqual(TileClumpTypeForNav.RockPile, rockPileTile.tileClumpTypeForNav);
    }

    [TestMethod]
    public void PathfinderClassifiesClosedCrackedWallClumpsForNavigation()
    {
        TileData crackedWallTile = CreateTile(10, TileHitboxMode.FullTile);
        TileData openCrackedWallTile = CreateTile(11, TileHitboxMode.FullTile);
        Dictionary<int, TileData> tiles = new()
        {
            [crackedWallTile.id] = crackedWallTile,
            [openCrackedWallTile.id] = openCrackedWallTile
        };
        List<TileClump> tileClumps =
        [
            CreateTileClump("CWCaveEntrance", crackedWallTile.id),
            CreateTileClump("CWCaveEntranceOpen", openCrackedWallTile.id)
        ];

        PathfindingDataInitializer.InitTileClumpTypesForNav(tiles, tileClumps);

        Assert.AreEqual(TileClumpTypeForNav.CrackedWall, crackedWallTile.tileClumpTypeForNav);
        Assert.AreEqual(TileClumpTypeForNav.None, openCrackedWallTile.tileClumpTypeForNav);
    }

    [TestMethod]
    public void DefaultPathingDoesNotCrossPitTiles()
    {
        TileData floor = CreateTile(TileHitboxMode.None);
        TileData pit = CreateTile(10, TileHitboxMode.None, TileClumpTypeForNav.None, TileTag.Pit);
        TileData[,] tileGrid = CreateTileGrid(4, 5, floor);
        for (int i = 0; i < tileGrid.GetLength(0); i++)
        {
            tileGrid[i, 2] = pit;
        }

        TilePathfinder pathfinder = CreatePathfinder(floor, pit);

        List<GridCoordsType> path = FindBestPath(
            pathfinder,
            tileGrid,
            new GridCoordsType(1, 0),
            new GridCoordsType(1, 3),
            int.MaxValue);

        Assert.AreEqual(0, path.Count);
    }

    [TestMethod]
    public void PathingJumpsOverLedgeToWalkableLanding()
    {
        TileData floor = CreateTile(TileHitboxMode.None);
        TileData ledgeRight = CreateTile(10, TileHitboxMode.FullTile, TileClumpTypeForNav.None, TileTag.LedgeRight);
        TileData[,] tileGrid = CreateTileGrid(4, 6, floor);
        FillColumn(tileGrid, 2, ledgeRight);

        TilePathfinder pathfinder = CreatePathfinder(IsDefaultAgnTilePathable, floor, ledgeRight);

        List<GridCoordsType> path = FindBestPath(
            pathfinder,
            tileGrid,
            new GridCoordsType(1, 0),
            new GridCoordsType(1, 3),
            int.MaxValue);

        Assert.AreEqual(new GridCoordsType(1, 3), path[^1]);
    }


    private static TilePathfinder CreatePathfinder(params TileData[] tiles)
    {
        return CreatePathfinder(IsDefaultTilePathable, tiles);
    }

    private static TilePathfinder CreatePathfinder(Func<TileData, GridCoordsType, bool> isTilePathable, params TileData[] tiles)
    {
        return new TilePathfinder(isTilePathable, null, new TilePathfinderNoAllocCache());
    }

    private static List<GridCoordsType> FindBestPath(
        TilePathfinder pathfinder,
        TileData[,] tileGrid,
        GridCoordsType start,
        GridCoordsType end,
        int maxVisitedNodes)
    {
        List<GridCoordsType> path = [];
        pathfinder.FindBestPath(path, tileGrid, start, end, maxVisitedNodes);
        return path;
    }

    private static bool IsDefaultTilePathable(TileData tile, GridCoordsType coords)
    {
        return !tile.HasTag(TileTag.Pit)
            && (tile.hitboxMode == TileHitboxMode.None || tile.tileClumpTypeForNav == TileClumpTypeForNav.Door);
    }

    private static bool IsDefaultAgnTilePathable(TileData tile, GridCoordsType coords)
    {
        return !tile.HasTag(TileTag.Pit)
            && !tile.HasTag(TileTag.Water)
            && (tile.hitboxMode == TileHitboxMode.None || tile.tileClumpTypeForNav == TileClumpTypeForNav.Door);
    }

    private static NavMeshNode CreateNavMeshNode(int id, NavMeshNodeType type, int i, int j, string mapSection)
    {
        return new NavMeshNode(new NavMeshNodeModel(
            id,
            type,
            new Shared.GridCoords(i, j),
            [],
            mapSection), null);
    }

    private static TileData[,] CreateTileGrid(int rows, int cols, TileData tile)
    {
        TileData[,] tileGrid = new TileData[rows, cols];
        for (int i = 0; i < rows; i++)
        {
            for (int j = 0; j < cols; j++)
            {
                tileGrid[i, j] = tile;
            }
        }

        return tileGrid;
    }

    private static void FillColumn(TileData[,] tileGrid, int col, TileData tile)
    {
        for (int i = 0; i < tileGrid.GetLength(0); i++)
        {
            tileGrid[i, col] = tile;
        }
    }

    private static TileData CreateTile(TileHitboxMode hitboxMode, TileClumpTypeForNav tileClumpTypeForNav = TileClumpTypeForNav.None)
    {
        return CreateTile((int)hitboxMode, hitboxMode, tileClumpTypeForNav);
    }

    private static TileData CreateTile(int id, TileHitboxMode hitboxMode, TileClumpTypeForNav tileClumpTypeForNav = TileClumpTypeForNav.None)
    {
        return CreateTile(id, hitboxMode, tileClumpTypeForNav, "");
    }

    private static TileData CreateTile(int id, TileHitboxMode hitboxMode, TileClumpTypeForNav tileClumpTypeForNav, string tags)
    {
        return new TileData(hitboxMode, tags)
        {
            id = id,
            imageFileName = "",
            tileClumpTypeForNav = tileClumpTypeForNav
        };
    }

    private static TileClump CreateTileClump(string name, int tileId)
    {
        return new TileClump
        {
            name = name,
            tileIds = new int[,] { { tileId } }
        };
    }
}
