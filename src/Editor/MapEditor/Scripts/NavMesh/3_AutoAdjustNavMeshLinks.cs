using Editor;
using Pathfinding;
using Shared;

namespace MapEditor;

public partial class State
{
    public TilePathfinder blockingTileClumpPathfinder => GetBlockingTileClumpPathfinder(false);

    public TilePathfinder GetBlockingTileClumpPathfinder(bool allowWater) => new((Tile tile, GridCoords coords) =>
    {
        if (tile.hasPitTag || tile.hasNoPathTag) return false;
        if (tile.hasWaterTag) return allowWater;

        return tile.hitboxMode == TileHitboxMode.None || BlockingTileClumpForNav(tile.tileClumpTypeForNav);
    }, null, new TilePathfinderNoAllocCache());

    static bool BlockingTileClumpForNav(TileClumpTypeForNav tileClumpType)
    {
        return tileClumpType == TileClumpTypeForNav.Door
            || tileClumpType == TileClumpTypeForNav.LightRock
            || tileClumpType == TileClumpTypeForNav.HeavyRock
            || tileClumpType == TileClumpTypeForNav.RockPile
            || tileClumpType == TileClumpTypeForNav.CrackedWall
            || tileClumpType == TileClumpTypeForNav.SuperCrackedWall
            || tileClumpType == TileClumpTypeForNav.Stake
            || tileClumpType == TileClumpTypeForNav.Pot
            || tileClumpType == TileClumpTypeForNav.Bush;
    }

    const int AutoAdjustNavMeshLinkMaxVisitedTiles = 1024;

    /*
    - Loops thru all special <-> special and normal <-> special node connections
    - Attempt to tile pathfind from one to the other (both ways), ignoring tile clumps like bushes and rocks (uses blockingTileClumpPathfinder)
    - If either direction fails to find a path within 1024 attempts, remove that direction link
    */
    [Script("agn3", "Auto-adjust nav links", "Nav Mesh")]
    public void AutoAdjustNavMeshLinks(string[] args)
    {
        if (!TryParseNavMeshLinkTypeFilter(args, "agn3", out NavMeshLinkTypeFilter linkTypeFilter, out string errorMessage))
        {
            Prompt.ShowError(errorMessage);
            return;
        }

        AutoAdjustNavMeshLinks(true, linkTypeFilter);
    }

    public void AutoAdjustNavMeshLinks(bool showPrompt, NavMeshLinkTypeFilter linkTypeFilter = NavMeshLinkTypeFilter.SpecialRelated)
    {
        PathfindingDataInitializer.InitTileClumpTypesForNav(tileset.idToTile, tileClumpSC.ToModel());

        Dictionary<MapSection, List<NavMeshDirectedLink>> sectionToLinksToRemove = [];
        int checkedLinkCount = 0;
        int removedLinkCount = 0;
        bool selectedLinksOnly = false;

        if (TryGetSelectedNavMeshDirectedLinks(out MapSection selectedMapSection, out List<NavMeshDirectedLink> selectedLinks))
        {
            selectedLinksOnly = true;
            List<NavMeshDirectedLink> linksToRemove = GetUnpathableNavMeshLinksToRemove(
                selectedMapSection,
                selectedLinks,
                out checkedLinkCount);
            removedLinkCount += linksToRemove.Count;

            if (linksToRemove.Count > 0)
            {
                sectionToLinksToRemove[selectedMapSection] = linksToRemove;
            }
        }
        else
        {
            foreach (MapSection mapSection in mapSectionsSC.mapSections)
            {
                List<NavMeshDirectedLink> linksToRemove = GetUnpathableNavMeshLinksToRemove(
                    mapSection,
                    GetFilteredNavMeshDirectedLinks(mapSection, linkTypeFilter),
                    out int sectionCheckedLinkCount);
                checkedLinkCount += sectionCheckedLinkCount;

                if (linksToRemove.Count == 0) continue;

                sectionToLinksToRemove[mapSection] = linksToRemove;
                removedLinkCount += linksToRemove.Count;
            }
        }

        int changedSectionCount = 0;
        context.ApplyCodeCommit(RedrawData.ToolingAll, [], () =>
        {
            foreach ((MapSection mapSection, List<NavMeshDirectedLink> linksToRemove) in sectionToLinksToRemove)
            {
                NavMesh before = mapSection.navMesh.Clone();
                bool changed = false;

                foreach (NavMeshDirectedLink link in linksToRemove)
                {
                    changed |= RemoveNavMeshDirectedLink(mapSection.navMesh, link.startNode, link.endNode);
                }

                if (!changed) continue;

                NavMesh after = mapSection.navMesh.Clone();
                changedSectionCount++;
                mapSection.isDirty = true;
                undoManager?.AddUndoNode(
                    () => mapSection.navMesh.ReplaceFrom(before),
                    () => mapSection.navMesh.ReplaceFrom(after),
                    null);
            }

            if (changedSectionCount > 0)
            {
                showNavMesh = true;
                mapSectionsSC.RefreshSelectedNavMeshDisplay();
            }
        });

        if (showPrompt)
        {
            string linkTypeText = selectedLinksOnly ? "selected" : GetNavMeshLinkTypeFilterText(linkTypeFilter);
            Prompt.ShowMessage($"Removed {removedLinkCount} of {checkedLinkCount} checked {linkTypeText} nav mesh links across {changedSectionCount} map sections.");
        }
    }

    List<NavMeshDirectedLink> GetUnpathableNavMeshLinksToRemove(
        MapSection mapSection,
        List<NavMeshDirectedLink> linksToCheck,
        out int checkedLinkCount)
    {
        checkedLinkCount = 0;
        List<NavMeshDirectedLink> linksToRemove = [];
        int[,] baseTileIdGrid = mapSection.baseLayer.tileGrid;
        Tile[,] tileGrid = GetTileGrid(baseTileIdGrid);
        List<GridCoords> path = [];
        TilePathfinder landPathfinder = GetBlockingTileClumpPathfinder(false);
        TilePathfinder waterPathfinder = GetBlockingTileClumpPathfinder(true);

        foreach (NavMeshDirectedLink link in linksToCheck)
        {
            NavMeshNode node = link.startNode;
            NavMeshNode neighbor = link.endNode;
            if (NavMeshNodeTypes.IsWhirlpoolJump(node.type, neighbor.type)) continue;

            checkedLinkCount++;
            bool isDestPitEntrance = IsPitEntranceNode(mapSection, neighbor);
            TilePathfinder pathfinder = NavLinkTouchesWater(tileGrid, node.coords, neighbor.coords) ? waterPathfinder : landPathfinder;
            pathfinder
                .With(new TilePathfinderNoAllocCache(), isDestPitEntrance: isDestPitEntrance)
                .FindBestPath(
                    path,
                    tileGrid,
                    node.coords,
                    neighbor.coords,
                    AutoAdjustNavMeshLinkMaxVisitedTiles);

            if (path.Count == 0)
            {
                linksToRemove.Add(link);
            }
        }

        return linksToRemove;
    }

    static List<NavMeshDirectedLink> GetFilteredNavMeshDirectedLinks(
        MapSection mapSection,
        NavMeshLinkTypeFilter linkTypeFilter)
    {
        List<NavMeshDirectedLink> links = [];
        List<NavMeshNode> allNodes = mapSection.navMesh.AllNodes.ToList();
        Dictionary<NavMeshNode, int> nodeToId = [];
        for (int nodeId = 0; nodeId < allNodes.Count; nodeId++)
        {
            nodeToId[allNodes[nodeId]] = nodeId;
        }

        foreach (NavMeshNode node in allNodes)
        {
            foreach (NavMeshNode neighbor in node.neighbors)
            {
                if (!ShouldCheckNavMeshLink(node.type, neighbor.type, linkTypeFilter)) continue;
                if (!nodeToId.TryGetValue(neighbor, out int neighborId)) continue;

                links.Add(new NavMeshDirectedLink(node, neighbor, nodeToId[node], neighborId));
            }
        }

        return links;
    }

    static bool RemoveNavMeshDirectedLink(NavMesh navMesh, NavMeshNode startNode, NavMeshNode endNode)
    {
        bool removed = startNode.neighbors.Remove(endNode);
        if (removed)
        {
            navMesh.RemoveBlockingTileClumpsForLink(startNode, endNode);
        }

        return removed;
    }

    public enum NavMeshLinkTypeFilter
    {
        SpecialRelated,
        NormalOnly,
        All
    }

    static bool TryParseNavMeshLinkTypeFilter(
        string[] args,
        string scriptName,
        out NavMeshLinkTypeFilter linkTypeFilter,
        out string errorMessage)
    {
        linkTypeFilter = NavMeshLinkTypeFilter.SpecialRelated;
        errorMessage = "";

        if (args.Length == 0)
        {
            return true;
        }

        if (args.Length == 1 && IsNormalNavMeshLinkTypeFilterArg(args[0]))
        {
            linkTypeFilter = NavMeshLinkTypeFilter.NormalOnly;
            return true;
        }

        if (args.Length == 1 && IsSpecialNavMeshLinkTypeFilterArg(args[0]))
        {
            return true;
        }

        if (args.Length == 1 && string.Equals(args[0], "all", StringComparison.OrdinalIgnoreCase))
        {
            linkTypeFilter = NavMeshLinkTypeFilter.All;
            return true;
        }

        errorMessage = $"Usage: {scriptName} [normal|special|all]";
        return false;
    }

    static bool IsNormalNavMeshLinkTypeFilterArg(string arg)
    {
        return string.Equals(arg, "normal", StringComparison.OrdinalIgnoreCase)
            || string.Equals(arg, "normal-normal", StringComparison.OrdinalIgnoreCase)
            || string.Equals(arg, "default", StringComparison.OrdinalIgnoreCase)
            || string.Equals(arg, "default-default", StringComparison.OrdinalIgnoreCase);
    }

    static bool IsSpecialNavMeshLinkTypeFilterArg(string arg)
    {
        return string.Equals(arg, "special", StringComparison.OrdinalIgnoreCase)
            || string.Equals(arg, "special-related", StringComparison.OrdinalIgnoreCase);
    }

    static bool ShouldCheckNavMeshLink(
        NavMeshNodeType startNodeType,
        NavMeshNodeType endNodeType,
        NavMeshLinkTypeFilter linkTypeFilter)
    {
        return linkTypeFilter switch
        {
            NavMeshLinkTypeFilter.NormalOnly => startNodeType == NavMeshNodeType.Default && endNodeType == NavMeshNodeType.Default,
            NavMeshLinkTypeFilter.All => true,
            _ => startNodeType != NavMeshNodeType.Default || endNodeType != NavMeshNodeType.Default,
        };
    }

    static string GetNavMeshLinkTypeFilterText(NavMeshLinkTypeFilter linkTypeFilter)
    {
        return linkTypeFilter switch
        {
            NavMeshLinkTypeFilter.NormalOnly => "normal-normal",
            NavMeshLinkTypeFilter.All => "all",
            _ => "special-related",
        };
    }
}
