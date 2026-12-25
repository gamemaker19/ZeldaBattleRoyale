using Editor;
using Pathfinding;
using Shared;

namespace MapEditor;

public partial class State
{
    /*
    Validates manually-authored nav mesh links across map sections with one or two layers.

    Only manual node <-> manual node links are checked. For each link, the script tile-pathfinds from the start node to
    the neighbor node using the map section's base tile grid.

    Links with generated blocking tile clump data use the broader blockingTileClumpPathfinder, because those saved clumps
    are expected to explain initially-blocked routes. Links without generated blocking tile clump data use
    nonBlockingTileClumpPathfinder, so pots, bushes, signs, doors, and other intentionally non-blocking clumps do not fail
    the link. Any checked link with no tile path is reported. Manual nodes with no outgoing links are also reported.

    This deliberately skips map sections with more than two layers because nodes do not have layers. Nodes not having layers
    was a design decision conciously made that hugely simplifies and expedites node management but
    comes at the cost of increased manual linking effort and more manual validation. We allow map sections with two layers
    because in those cases, the second layer is assumed to be just door coverings and such which don't have blocking tiles.
    */
    [Script("vmn", "Validate manual node links", "Validation")]
    public void ValidateManualNavMeshLinksScript(string[] args)
    {
        PathfindingDataInitializer.InitTileClumpTypesForNav(tileset.idToTile, tileClumpSC.ToModel());

        List<string> validationIssues = [];
        int checkedLinkCount = 0;
        int skippedSectionCount = 0;

        foreach (MapSection mapSection in mapSectionsSC.mapSections)
        {
            if (mapSection.layers.Count - mapSection.baseLayerIndex > 2)
            {
                skippedSectionCount++;
                continue;
            }

            checkedLinkCount += ValidateManualNavMeshLinks(mapSection, validationIssues);
        }

        if (validationIssues.Count == 0)
        {
            string skippedText = skippedSectionCount == 0
                ? ""
                : $" Skipped {skippedSectionCount} section(s) with more than two layers.";
            Prompt.ShowMessage($"No manual nav mesh link validation issues across {checkedLinkCount} checked link(s).{skippedText}");
            return;
        }

        Prompt.ShowScrollableMessage(
            "Manual nav mesh link validation failed:\n\n" + string.Join("\n", validationIssues),
            "Manual nav mesh link validation failed");
    }

    int ValidateManualNavMeshLinks(MapSection mapSection, List<string> validationIssues)
    {
        int checkedLinkCount = 0;
        NavMeshModel navMeshModel = mapSection.navMesh.ToModel();
        List<NavMeshNodeModel> nodes = navMeshModel.nodes;
        Tile[,] tileGrid = GetTileGrid(mapSection.baseLayer.tileGrid, tileset);
        List<GridCoords> path = [];

        foreach (NavMeshNodeModel node in nodes)
        {
            if (node.type != NavMeshNodeType.Default) continue;

            // A bot that reaches a node with no way out (e.g. via a one-way ledge drop link) gets stuck there
            if (node.neighbors.Count == 0)
            {
                validationIssues.Add($"Section '{mapSection.name}': node {node.id} ({FormatGridCoords(node.coords)}) has no outgoing links.");
                continue;
            }

            foreach (int neighborId in node.neighbors)
            {
                if (neighborId < 0 || neighborId >= nodes.Count) continue;

                NavMeshNodeModel neighbor = nodes[neighborId];
                if (neighbor.type != NavMeshNodeType.Default) continue;

                checkedLinkCount++;

                bool hasBlockingTileClumpData = HasBlockingTileClumpData(mapSection.navMesh, node.id, neighbor.id);
                bool touchesWater = NavLinkTouchesWater(tileGrid, node.coords, neighbor.coords);
                GetPathfinderForNavLink(hasBlockingTileClumpData, touchesWater)
                    .With(new TilePathfinderNoAllocCache())
                    .FindBestPath(
                        path,
                        tileGrid,
                        node.coords,
                        neighbor.coords,
                        int.MaxValue);

                if (path.Count != 0) continue;

                if (!touchesWater)
                {
                    GetPathfinderForNavLink(hasBlockingTileClumpData, true)
                        .With(new TilePathfinderNoAllocCache())
                        .FindBestPath(path, tileGrid, node.coords, neighbor.coords, int.MaxValue);
                    if (path.Count != 0)
                    {
                        validationIssues.Add(FormatManualNavMeshLinkIssue(mapSection, node, neighbor, WaterBetweenLandNodesIssue));
                        continue;
                    }
                }

                string clumpModeText = hasBlockingTileClumpData
                    ? "blocking and non-blocking tile clumps ignored"
                    : "only non-blocking tile clumps ignored";
                validationIssues.Add(FormatManualNavMeshLinkIssue(mapSection, node, neighbor, $"is not traversable ({clumpModeText})"));
            }
        }

        return checkedLinkCount;
    }

    TilePathfinder GetPathfinderForNavLink(bool hasBlockingTileClumpData, bool allowWater)
    {
        return hasBlockingTileClumpData
            ? GetBlockingTileClumpPathfinder(allowWater)
            : GetNonBlockingTileClumpPathfinder(allowWater);
    }

    static bool HasBlockingTileClumpData(NavMesh navMesh, int startNodeId, int endNodeId)
    {
        return navMesh.blockingTileClumpsByLink.TryGetValue(
                NavMeshModel.GetLinkKey(startNodeId, endNodeId),
                out List<NavMeshLinkBlockingTileClumpModel>? blockingTileClumps)
            && blockingTileClumps.Count > 0;
    }

    static string FormatManualNavMeshLinkIssue(
        MapSection mapSection,
        NavMeshNodeModel startNode,
        NavMeshNodeModel endNode,
        string message)
    {
        return $"Section '{mapSection.name}': node {startNode.id} ({FormatGridCoords(startNode.coords)}) -> node {endNode.id} ({FormatGridCoords(endNode.coords)}) {message}.";
    }

    static string FormatGridCoords(GridCoords coords)
    {
        return $"{coords.i},{coords.j}";
    }
}
