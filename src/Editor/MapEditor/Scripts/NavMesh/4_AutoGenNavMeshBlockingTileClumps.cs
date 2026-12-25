using Editor;
using Pathfinding;
using Shared;

namespace MapEditor;

public partial class State
{
    // This script is designed for bots to handle node connections that are initially blocked by some requirement but that can be cleared with some item
    // For example, an entrance revealed by a big rock you have to lift, or a node path where heavy black rocks block the only route to and from
    //
    // High-level spec/algorithm:
    // Loops thru all special <-> special and normal <-> special node connections
    // For each link, does two tile pathfinds between the two nodes. The first one ignores tile clumps, the second one does not
    // For the one that does not ignore tile clumps: if there is no valid path between the two nodes, then the first path's tile must be scoured
    // for any tile clumps blocking its way, which is then marked in the connection data structure for engine bot code to parse
    // 
    // Explicit corner cases:
    // 1. If neither pathfinds reveal a path, leave the link without blocking tile clump data
    // 2. If both pathfinds reveal a path, leave the link without blocking tile clump data
    // 3. If first reveals a path but second doesn't, this is the "main" case, the link will have blocking tile clump data
    // 4. If second reveals a path but first doesn't, this case should really never happen and is nonsensical...
    [Script("agn4", "Auto-generate blocking tile clumps for nav links", "Nav Mesh")]
    public void AutoGenerateBlockingTileClumpsForNavLinksScript(string[] args)
    {
        if (!TryParseNavMeshLinkTypeFilter(args, "agn4", out NavMeshLinkTypeFilter linkTypeFilter, out string errorMessage))
        {
            Prompt.ShowError(errorMessage);
            return;
        }

        AutoGenerateBlockingTileClumpsForNavLinks(true, linkTypeFilter);
    }

    public void AutoGenerateBlockingTileClumpsForNavLinks(
        bool showPrompt,
        NavMeshLinkTypeFilter linkTypeFilter = NavMeshLinkTypeFilter.SpecialRelated)
    {
        PathfindingDataInitializer.InitTileClumpTypesForNav(tileset.idToTile, tileClumpSC.ToModel());

        int changedSectionCount = 0;
        int linkCount = 0;
        int blockingTileClumpCount = 0;
        bool selectedLinksOnly = false;
        List<TileClumpModel> tileClumps = tileClumpSC.ToModel();
        Dictionary<int, List<int>> topLeftTileIdToTileClumpIds = GetTopLeftTileIdToTileClumpIds(tileClumps);

        context.ApplyCodeCommit(RedrawData.ToolingAll, [], () =>
        {
            if (TryAutoGenerateBlockingTileClumpsForSelectedNavLinks(
                tileClumps,
                topLeftTileIdToTileClumpIds,
                linkTypeFilter,
                out changedSectionCount,
                out linkCount,
                out blockingTileClumpCount,
                out selectedLinksOnly))
            {
                return;
            }

            foreach (MapSection mapSection in mapSectionsSC.mapSections)
            {
                NavMesh before = mapSection.navMesh.Clone();
                Dictionary<int, List<NavMeshLinkBlockingTileClumpModel>> generatedBlockingTileClumpsByLink =
                    GetBlockingTileClumpsByLink(
                        mapSection,
                        tileClumps,
                        topLeftTileIdToTileClumpIds,
                        linkTypeFilter);
                Dictionary<int, List<NavMeshLinkBlockingTileClumpModel>> blockingTileClumpsByLink =
                    ReplaceFilteredBlockingTileClumps(
                        mapSection,
                        generatedBlockingTileClumpsByLink,
                        linkTypeFilter);

                mapSection.navMesh.SetBlockingTileClumpsByLink(blockingTileClumpsByLink);
                NavMesh after = mapSection.navMesh.Clone();

                changedSectionCount++;
                linkCount += CountNavMeshLinks(mapSection, linkTypeFilter);
                blockingTileClumpCount += generatedBlockingTileClumpsByLink.Values.Sum(blockingTileClumps => blockingTileClumps.Count);
                mapSection.isDirty = true;
                undoManager?.AddUndoNode(
                    () => mapSection.navMesh.ReplaceFrom(before),
                    () => mapSection.navMesh.ReplaceFrom(after),
                    null);
            }

            mapSectionsSC.RefreshSelectedNavMeshDisplay();
        });

        if (showPrompt)
        {
            string linkTypeText = selectedLinksOnly ? "selected" : GetNavMeshLinkTypeFilterText(linkTypeFilter);
            Prompt.ShowMessage($"Generated {blockingTileClumpCount} blocking tile clumps for {linkCount} checked {linkTypeText} nav links across {changedSectionCount} map sections.");
        }
    }

    Dictionary<int, List<NavMeshLinkBlockingTileClumpModel>> ReplaceFilteredBlockingTileClumps(
        MapSection mapSection,
        Dictionary<int, List<NavMeshLinkBlockingTileClumpModel>> generatedBlockingTileClumpsByLink,
        NavMeshLinkTypeFilter linkTypeFilter)
    {
        if (linkTypeFilter == NavMeshLinkTypeFilter.All)
        {
            return generatedBlockingTileClumpsByLink;
        }

        Dictionary<int, List<NavMeshLinkBlockingTileClumpModel>> blockingTileClumpsByLink =
            new(mapSection.navMesh.blockingTileClumpsByLink);
        RemoveBlockingTileClumpsForLinkFilter(mapSection, blockingTileClumpsByLink, linkTypeFilter);

        foreach ((int linkKey, List<NavMeshLinkBlockingTileClumpModel> blockingTileClumps) in generatedBlockingTileClumpsByLink)
        {
            blockingTileClumpsByLink[linkKey] = blockingTileClumps;
        }

        return blockingTileClumpsByLink;
    }

    static void RemoveBlockingTileClumpsForLinkFilter(
        MapSection mapSection,
        Dictionary<int, List<NavMeshLinkBlockingTileClumpModel>> blockingTileClumpsByLink,
        NavMeshLinkTypeFilter linkTypeFilter)
    {
        NavMeshModel navMeshModel = mapSection.navMesh.ToModel();
        List<NavMeshNodeModel> nodes = navMeshModel.nodes;
        foreach (NavMeshNodeModel node in nodes)
        {
            foreach (int neighborId in node.neighbors)
            {
                if (neighborId < 0 || neighborId >= nodes.Count) continue;

                NavMeshNodeModel neighbor = nodes[neighborId];
                if (!ShouldCheckNavMeshLink(node.type, neighbor.type, linkTypeFilter)) continue;

                blockingTileClumpsByLink.Remove(NavMeshModel.GetLinkKey(node.id, neighbor.id));
            }
        }
    }

    static int CountNavMeshLinks(MapSection mapSection, NavMeshLinkTypeFilter linkTypeFilter)
    {
        int linkCount = 0;
        NavMeshModel navMeshModel = mapSection.navMesh.ToModel();
        List<NavMeshNodeModel> nodes = navMeshModel.nodes;
        foreach (NavMeshNodeModel node in nodes)
        {
            foreach (int neighborId in node.neighbors)
            {
                if (neighborId < 0 || neighborId >= nodes.Count) continue;

                NavMeshNodeModel neighbor = nodes[neighborId];
                if (ShouldCheckNavMeshLink(node.type, neighbor.type, linkTypeFilter))
                {
                    linkCount++;
                }
            }
        }

        return linkCount;
    }

    bool TryAutoGenerateBlockingTileClumpsForSelectedNavLinks(
        List<TileClumpModel> tileClumps,
        Dictionary<int, List<int>> topLeftTileIdToTileClumpIds,
        NavMeshLinkTypeFilter linkTypeFilter,
        out int changedSectionCount,
        out int linkCount,
        out int blockingTileClumpCount,
        out bool selectedLinksOnly)
    {
        changedSectionCount = 0;
        linkCount = 0;
        blockingTileClumpCount = 0;
        selectedLinksOnly = false;

        MapSection mapSection;
        if (!TryGetSelectedNavMeshDirectedLinks(out mapSection, out List<NavMeshDirectedLink> selectedLinks))
        {
            return false;
        }
        selectedLinksOnly = true;

        NavMesh before = mapSection.navMesh.Clone();
        Dictionary<int, List<NavMeshLinkBlockingTileClumpModel>> blockingTileClumpsByLink =
            new(mapSection.navMesh.blockingTileClumpsByLink);
        RemoveSelectedLinkBlockingTileClumps(blockingTileClumpsByLink, selectedLinks);

        Dictionary<int, List<NavMeshLinkBlockingTileClumpModel>> selectedBlockingTileClumpsByLink =
            GetBlockingTileClumpsByLink(
                mapSection,
                tileClumps,
                topLeftTileIdToTileClumpIds,
                linkTypeFilter,
                selectedLinks);

        foreach ((int linkKey, List<NavMeshLinkBlockingTileClumpModel> blockingTileClumps) in selectedBlockingTileClumpsByLink)
        {
            blockingTileClumpsByLink[linkKey] = blockingTileClumps;
        }

        mapSection.navMesh.SetBlockingTileClumpsByLink(blockingTileClumpsByLink);
        NavMesh after = mapSection.navMesh.Clone();

        changedSectionCount = 1;
        linkCount = selectedLinks.Count;
        blockingTileClumpCount = selectedBlockingTileClumpsByLink.Values.Sum(blockingTileClumps => blockingTileClumps.Count);
        mapSection.isDirty = true;
        undoManager?.AddUndoNode(
            () => mapSection.navMesh.ReplaceFrom(before),
            () => mapSection.navMesh.ReplaceFrom(after),
            null);
        mapSectionsSC.RefreshSelectedNavMeshDisplay();

        return true;
    }

    static void RemoveSelectedLinkBlockingTileClumps(
        Dictionary<int, List<NavMeshLinkBlockingTileClumpModel>> blockingTileClumpsByLink,
        List<NavMeshDirectedLink> selectedLinks)
    {
        foreach (NavMeshDirectedLink link in selectedLinks)
        {
            blockingTileClumpsByLink.Remove(NavMeshModel.GetLinkKey(link.startNodeId, link.endNodeId));
        }
    }

    Dictionary<int, List<NavMeshLinkBlockingTileClumpModel>> GetBlockingTileClumpsByLink(
        MapSection mapSection,
        List<TileClumpModel> tileClumps,
        Dictionary<int, List<int>> topLeftTileIdToTileClumpIds,
        NavMeshLinkTypeFilter linkTypeFilter,
        List<NavMeshDirectedLink>? selectedLinks = null)
    {
        Dictionary<int, List<NavMeshLinkBlockingTileClumpModel>> blockingTileClumpsByLink = [];
        NavMeshModel navMeshModel = mapSection.navMesh.ToModel();
        List<NavMeshNodeModel> nodes = navMeshModel.nodes;
        HashSet<int>? selectedLinkKeys = selectedLinks == null ? null : GetNavMeshDirectedLinkKeys(selectedLinks);
        int[,] baseTileIdGrid = mapSection.baseLayer.tileGrid;
        Tile[,] tileGrid = GetTileGrid(baseTileIdGrid);
        Dictionary<int, GeneratedTileClumpInstance> clumpInstances =
            CreateTileClumpInstanceCache(baseTileIdGrid, tileClumps, topLeftTileIdToTileClumpIds);
        Dictionary<int, bool[,]> crackedWallOpenings = GetCrackedWallOpenings(tileClumps);
        TilePathfinder landTileClumpIgnoringPathfinder = CreateMatchedTileClumpIgnoringPathfinder(clumpInstances, crackedWallOpenings, false);
        TilePathfinder waterTileClumpIgnoringPathfinder = CreateMatchedTileClumpIgnoringPathfinder(clumpInstances, crackedWallOpenings, true);
        TilePathfinder landStrictPathfinder = GetNonBlockingTileClumpPathfinder(false);
        TilePathfinder waterStrictPathfinder = GetNonBlockingTileClumpPathfinder(true);
        List<GridCoords> tileClumpIgnoringPath = [];
        List<GridCoords> strictPath = [];

        foreach (NavMeshNodeModel node in nodes)
        {
            foreach (int neighborId in node.neighbors)
            {
                if (neighborId < 0 || neighborId >= nodes.Count) continue;

                NavMeshNodeModel neighbor = nodes[neighborId];
                if (NavMeshNodeTypes.IsWhirlpoolJump(node.type, neighbor.type)) continue;
                int linkKey = NavMeshModel.GetLinkKey(node.id, neighbor.id);
                if (selectedLinkKeys != null && !selectedLinkKeys.Contains(linkKey)) continue;
                if (selectedLinkKeys == null && !ShouldCheckNavMeshLink(node.type, neighbor.type, linkTypeFilter)) continue;

                int maxVisitedNodes = 1024;
                bool isDestPitEntrance = IsPitEntranceNode(mapSection, neighbor);
                bool touchesWater = NavLinkTouchesWater(tileGrid, node.coords, neighbor.coords);
                TilePathfinder tileClumpIgnoringPathfinder = touchesWater ? waterTileClumpIgnoringPathfinder : landTileClumpIgnoringPathfinder;
                TilePathfinder strictPathfinder = touchesWater ? waterStrictPathfinder : landStrictPathfinder;
                tileClumpIgnoringPathfinder
                    .With(new TilePathfinderNoAllocCache(), isDestPitEntrance: isDestPitEntrance)
                    .FindBestPath(
                        tileClumpIgnoringPath,
                        tileGrid,
                        node.coords,
                        neighbor.coords,
                        maxVisitedNodes);

                strictPathfinder
                    .With(new TilePathfinderNoAllocCache(), isDestPitEntrance: isDestPitEntrance)
                    .FindBestPath(
                        strictPath,
                        tileGrid,
                        node.coords,
                        neighbor.coords,
                        maxVisitedNodes);
                if (!ShouldAddBlockingTileClumpDataForNavLink(tileClumpIgnoringPath.Count > 0, strictPath.Count > 0)) continue;

                // Paths leave out their start tile, but a node can sit on the clump itself (i.e. an entrance behind a cracked wall)
                List<NavMeshLinkBlockingTileClumpModel> blockingTileClumps = GetBlockingTileClumpsForPath([node.coords, .. tileClumpIgnoringPath], tileGrid, clumpInstances);
                DropAvoidableBlockingTileClumps(blockingTileClumps, clumpInstances, crackedWallOpenings, touchesWater, isDestPitEntrance, tileGrid, node.coords, neighbor.coords, maxVisitedNodes);
                if (blockingTileClumps.Count == 0) continue;

                blockingTileClumpsByLink[linkKey] = blockingTileClumps;
            }
        }

        return blockingTileClumpsByLink;
    }

    public TilePathfinder CreateMatchedTileClumpIgnoringPathfinderForGrid(int[,] baseTileIdGrid, bool allowWater)
    {
        List<TileClumpModel> tileClumps = tileClumpSC.ToModel();
        Dictionary<int, GeneratedTileClumpInstance> clumpInstances =
            CreateTileClumpInstanceCache(baseTileIdGrid, tileClumps, GetTopLeftTileIdToTileClumpIds(tileClumps));
        return CreateMatchedTileClumpIgnoringPathfinder(clumpInstances, GetCrackedWallOpenings(tileClumps), allowWater);
    }

    // crackedWallOpenings: see GetCrackedWallOpenings. onlyPassableClumps: if set, the only clump instances (tile clump id, top left) to
    // walk through, besides bushes, pots and doors
    static TilePathfinder CreateMatchedTileClumpIgnoringPathfinder(
        Dictionary<int, GeneratedTileClumpInstance> clumpInstances,
        Dictionary<int, bool[,]> crackedWallOpenings,
        bool allowWater,
        HashSet<(int tileClumpId, GridCoords topLeftCoords)>? onlyPassableClumps = null)
    {
        return new((Tile tile, GridCoords coords) =>
        {
            if (tile.hasPitTag || tile.hasNoPathTag) return false;
            if (tile.hasWaterTag) return allowWater;
            if (tile.hitboxMode == TileHitboxMode.None) return true;

            if (!clumpInstances.TryGetValue(coords.GetHashCode(), out GeneratedTileClumpInstance? clumpInstance)
                || clumpInstance == null
                || !BlockingTileClumpForNav(clumpInstance.tileClumpTypeForNav))
            {
                return false;
            }

            if (onlyPassableClumps != null
                && !NonBlockingTileClumpForNav(clumpInstance.tileClumpTypeForNav)
                && !onlyPassableClumps.Contains((clumpInstance.tileClumpId, clumpInstance.topLeftCoords)))
            {
                return false;
            }

            if (!crackedWallOpenings.TryGetValue(clumpInstance.tileClumpId, out bool[,]? opening)) return true;
            return opening[coords.i - clumpInstance.topLeftCoords.i, coords.j - clumpInstance.topLeftCoords.j];
        }, null, new TilePathfinderNoAllocCache());
    }

    // Cracked walls usually only open up in the middle, keeping solid edges, so a nav link path through one may only use the cells that are
    // walkable in the clump it opens into (its transform name, or its name without trailing digits plus "Open"). Mirrors the engine's TileClump.walkableOnceOpened.
    // Keyed by tile clump id. Walls whose open clump is missing or a different size aren't listed, so all their cells count
    Dictionary<int, bool[,]> GetCrackedWallOpenings(List<TileClumpModel> tileClumps)
    {
        Dictionary<string, TileClumpModel> tileClumpsByName = [];
        foreach (TileClumpModel tileClump in tileClumps) tileClumpsByName.TryAdd(tileClump.name, tileClump);

        Dictionary<int, bool[,]> openings = [];
        for (int tileClumpId = 0; tileClumpId < tileClumps.Count; tileClumpId++)
        {
            TileClumpModel tileClump = tileClumps[tileClumpId];
            TileClumpTypeForNav? type = PathfindingDataInitializer.GetTileClumpTypeForNav(tileClump.name);
            if (type != TileClumpTypeForNav.CrackedWall && type != TileClumpTypeForNav.SuperCrackedWall) continue;

            int rows = tileClump.tileIds.GetLength(0);
            int cols = tileClump.tileIds.GetLength(1);
            string openName = tileClump.transformTileClumpNameCsv.Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries).FirstOrDefault()
                ?? tileClump.name.TrimEnd('0', '1', '2', '3', '4', '5', '6', '7', '8', '9') + "Open";
            if (!tileClumpsByName.TryGetValue(openName, out TileClumpModel? opened)
                || opened.tileIds.GetLength(0) != rows || opened.tileIds.GetLength(1) != cols)
            {
                continue;
            }

            bool[,] opening = new bool[rows, cols];
            for (int k = 0; k < rows; k++)
            {
                for (int l = 0; l < cols; l++)
                {
                    opening[k, l] = tileset.GetTileById(opened.tileIds[k, l]).hitboxMode == TileHitboxMode.None;
                }
            }
            openings[tileClumpId] = opening;
        }

        return openings;
    }

    // The path through clumps goes straight through any in the way, including ones a bot can just walk around (i.e. a rock in a corridor
    // with room on both sides). Recorded, those would make the link need them cleared or liftable, so a bot that lifted the one that really
    // blocks (i.e. over a cave entrance) and then lost its glove couldn't get back out. A clump is dropped if there's still a path with it
    // solid, walking through only the clumps still recorded (every other clump stays solid, so the link never ends up with no path)
    static void DropAvoidableBlockingTileClumps(
        List<NavMeshLinkBlockingTileClumpModel> blockingTileClumps,
        Dictionary<int, GeneratedTileClumpInstance> clumpInstances,
        Dictionary<int, bool[,]> crackedWallOpenings,
        bool allowWater,
        bool isDestPitEntrance,
        Tile[,] tileGrid,
        GridCoords start,
        GridCoords end,
        int maxVisitedNodes)
    {
        if (blockingTileClumps.Count < 2) return;

        HashSet<(int tileClumpId, GridCoords topLeftCoords)> passableClumps = [];
        foreach (NavMeshLinkBlockingTileClumpModel blockingTileClump in blockingTileClumps)
        {
            passableClumps.Add((blockingTileClump.tileClumpId, blockingTileClump.topLeftCoords));
        }

        List<GridCoords> path = [];
        for (int n = blockingTileClumps.Count - 1; n >= 0; n--)
        {
            (int, GridCoords) clump = (blockingTileClumps[n].tileClumpId, blockingTileClumps[n].topLeftCoords);
            passableClumps.Remove(clump);
            CreateMatchedTileClumpIgnoringPathfinder(clumpInstances, crackedWallOpenings, allowWater, passableClumps)
                .With(new TilePathfinderNoAllocCache(), isDestPitEntrance: isDestPitEntrance)
                .FindBestPath(path, tileGrid, start, end, maxVisitedNodes);
            if (path.Count > 0)
            {
                blockingTileClumps.RemoveAt(n);
            }
            else
            {
                passableClumps.Add(clump);
            }
        }
    }

    static bool ShouldAddBlockingTileClumpDataForNavLink(bool tileClumpIgnoringPathFound, bool strictPathFound)
    {
        return tileClumpIgnoringPathFound && !strictPathFound;
    }

    static Dictionary<int, List<int>> GetTopLeftTileIdToTileClumpIds(List<TileClumpModel> tileClumps)
    {
        Dictionary<int, List<int>> topLeftTileIdToTileClumpIds = [];
        for (int tileClumpId = 0; tileClumpId < tileClumps.Count; tileClumpId++)
        {
            TileClumpModel tileClump = tileClumps[tileClumpId];
            if (tileClump.tileIds.GetLength(0) == 0 || tileClump.tileIds.GetLength(1) == 0) continue;
            if (PathfindingDataInitializer.GetTileClumpTypeForNav(tileClump.name) == null) continue;

            int topLeftTileId = tileClump.tileIds[0, 0];
            topLeftTileIdToTileClumpIds.GetOrCreate(topLeftTileId, () => []).Add(tileClumpId);
        }

        return topLeftTileIdToTileClumpIds;
    }

    public static Tile[,] GetTileGrid(int[,] tileIdGrid, Tileset tileset)
    {
        int rows = tileIdGrid.GetLength(0);
        int cols = tileIdGrid.GetLength(1);
        Tile[,] tileGrid = new Tile[rows, cols];

        for (int i = 0; i < rows; i++)
        {
            for (int j = 0; j < cols; j++)
            {
                tileGrid[i, j] = tileset.GetTileById(tileIdGrid[i, j]);
            }
        }

        return tileGrid;
    }

    static Dictionary<int, GeneratedTileClumpInstance> CreateTileClumpInstanceCache(
        int[,] tileGrid,
        List<TileClumpModel> tileClumps,
        Dictionary<int, List<int>> topLeftTileIdToTileClumpIds)
    {
        Dictionary<int, GeneratedTileClumpInstance> cache = [];

        for (int i = 0; i < tileGrid.GetLength(0); i++)
        {
            for (int j = 0; j < tileGrid.GetLength(1); j++)
            {
                if (!topLeftTileIdToTileClumpIds.TryGetValue(tileGrid[i, j], out List<int>? potentialClumpIds)) continue;

                foreach (int tileClumpId in potentialClumpIds)
                {
                    TileClumpModel tileClump = tileClumps[tileClumpId];
                    if (!TileClumpMatches(tileClump, tileGrid, i, j)) continue;
                    TileClumpTypeForNav? tileClumpTypeForNav = PathfindingDataInitializer.GetTileClumpTypeForNav(tileClump.name);
                    if (tileClumpTypeForNav == null) continue;

                    GeneratedTileClumpInstance instance = new(tileClumpId, tileClump.name, tileClumpTypeForNav.Value, new GridCoords(i, j));
                    for (int k = i; k < i + tileClump.tileIds.GetLength(0); k++)
                    {
                        for (int l = j; l < j + tileClump.tileIds.GetLength(1); l++)
                        {
                            cache[GridCoords.GetHashCode(k, l)] = instance;
                        }
                    }
                    break;
                }
            }
        }

        return cache;
    }

    static bool TileClumpMatches(TileClumpModel tileClump, int[,] tileGrid, int i, int j)
    {
        for (int k = 0; k < tileClump.tileIds.GetLength(0); k++)
        {
            for (int l = 0; l < tileClump.tileIds.GetLength(1); l++)
            {
                if (i + k >= tileGrid.GetLength(0) || j + l >= tileGrid.GetLength(1))
                {
                    return false;
                }

                if (tileClump.tileIds[k, l] != tileGrid[i + k, j + l])
                {
                    return false;
                }
            }
        }

        return true;
    }

    static List<NavMeshLinkBlockingTileClumpModel> GetBlockingTileClumpsForPath(
        List<GridCoords> path,
        Tile[,] tileGrid,
        Dictionary<int, GeneratedTileClumpInstance> clumpInstances)
    {
        List<NavMeshLinkBlockingTileClumpModel> blockingTileClumps = [];
        HashSet<(int tileClumpId, GridCoords topLeftCoords)> addedClumps = [];

        foreach (GridCoords pathCoords in path)
        {
            for (int iOffset = 0; iOffset <= 1; iOffset++)
            {
                for (int jOffset = 0; jOffset <= 1; jOffset++)
                {
                    int i = pathCoords.i + iOffset;
                    int j = pathCoords.j + jOffset;
                    if (i < 0 || i >= tileGrid.GetLength(0) || j < 0 || j >= tileGrid.GetLength(1)) continue;

                    Tile tile = tileGrid[i, j];
                    if (!clumpInstances.TryGetValue(GridCoords.GetHashCode(i, j), out GeneratedTileClumpInstance? clumpInstance)
                        || clumpInstance == null)
                    {
                        continue;
                    }
                    if (!ShouldAddBlockingTileClumpToNavLink(tile, clumpInstance)) continue;
                    if (!addedClumps.Add((clumpInstance.tileClumpId, clumpInstance.topLeftCoords))) continue;

                    blockingTileClumps.Add(new NavMeshLinkBlockingTileClumpModel(
                        clumpInstance.tileClumpId,
                        clumpInstance.tileClumpName,
                        clumpInstance.topLeftCoords));
                }
            }
        }

        return blockingTileClumps;
    }

    static bool ShouldAddBlockingTileClumpToNavLink(Tile tile, GeneratedTileClumpInstance clumpInstance)
    {
        return tile.hitboxMode != TileHitboxMode.None
            && BlockingTileClumpForNav(clumpInstance.tileClumpTypeForNav)
            && !NonBlockingTileClumpForNav(clumpInstance.tileClumpTypeForNav);
    }

    record GeneratedTileClumpInstance(int tileClumpId, string tileClumpName, TileClumpTypeForNav tileClumpTypeForNav, GridCoords topLeftCoords);
}
