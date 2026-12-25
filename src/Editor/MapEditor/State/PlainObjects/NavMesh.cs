using Shared;

namespace MapEditor;

public class NavMeshNode
{
    public GridCoords coords;
    public List<NavMeshNode> neighbors = [];
    public NavMeshNodeType type;
    public string? entranceName;
    public GridCoords? chestCoords;

    public NavMeshNode(GridCoords coords, NavMeshNodeType type = NavMeshNodeType.Default, string? entranceName = null, GridCoords? chestCoords = null)
    {
        this.coords = coords;
        this.type = type;
        this.entranceName = entranceName;
        this.chestCoords = chestCoords;
    }
}

public class NavMesh
{
    public List<NavMeshNode> nodes = [];
    public List<NavMeshNode> autogenNodes = [];
    public Dictionary<int, List<NavMeshLinkBlockingTileClumpModel>> blockingTileClumpsByLink = [];
    public IEnumerable<NavMeshNode> AllNodes => nodes.Concat(autogenNodes);

    public NavMesh(NavMeshModel? model)
    {
        if (model == null) return;

        blockingTileClumpsByLink = CloneBlockingTileClumpsByLink(model.blockingTileClumpsByLink);
        Dictionary<int, NavMeshNode> idToNode = [];
        foreach (NavMeshNodeModel nodeModel in model.nodes)
        {
            string? entranceName = nodeModel.type == NavMeshNodeType.Entrance ? nodeModel.entranceName : null;
            GridCoords? chestCoords = nodeModel.type == NavMeshNodeType.Chest ? nodeModel.chestCoords : null;
            NavMeshNode node = new(nodeModel.coords, nodeModel.type, entranceName, chestCoords);
            idToNode[nodeModel.id] = node;
            GetListForNode(node).Add(node);
        }

        foreach (NavMeshNodeModel nodeModel in model.nodes)
        {
            NavMeshNode node = idToNode[nodeModel.id];
            foreach (int neighborId in nodeModel.neighbors)
            {
                if (idToNode.TryGetValue(neighborId, out NavMeshNode? neighbor))
                {
                    node.neighbors.Add(neighbor);
                }
            }
        }
    }

    public NavMeshModel ToModel()
    {
        Dictionary<NavMeshNode, int> nodeToId = [];
        List<NavMeshNodeModel> nodeModels = [];

        List<NavMeshNode> allNodes = AllNodes.ToList();

        for (int i = 0; i < allNodes.Count; i++)
        {
            nodeToId[allNodes[i]] = i;
        }

        for (int i = 0; i < allNodes.Count; i++)
        {
            NavMeshNode node = allNodes[i];
            List<int> neighborIds = [];

            foreach (NavMeshNode neighbor in node.neighbors)
            {
                if (!nodeToId.TryGetValue(neighbor, out int neighborId))
                {
                    throw new InvalidOperationException("Nav mesh node has a neighbor that is not in the nav mesh.");
                }

                neighborIds.Add(neighborId);
            }

            string? entranceName = node.type == NavMeshNodeType.Entrance ? node.entranceName : null;
            GridCoords? chestCoords = node.type == NavMeshNodeType.Chest ? node.chestCoords : null;
            nodeModels.Add(new NavMeshNodeModel(i, node.type, node.coords, neighborIds, entranceName: entranceName, chestCoords: chestCoords));
        }

        return new NavMeshModel(
            nodeModels,
            blockingTileClumpsByLink.Count == 0 ? null : CloneBlockingTileClumpsByLink(blockingTileClumpsByLink));
    }

    public NavMesh Clone()
    {
        return new NavMesh(ToModel());
    }

    public void ReplaceFrom(NavMesh navMesh)
    {
        NavMesh clone = navMesh.Clone();
        nodes = clone.nodes;
        autogenNodes = clone.autogenNodes;
        blockingTileClumpsByLink = clone.blockingTileClumpsByLink;
    }

    public bool HasNodeAt(GridCoords coords)
    {
        return AllNodes.Any(node => node.coords.Equals(coords));
    }

    public bool AddNode(GridCoords coords)
    {
        if (HasNodeAt(coords)) return false;

        Dictionary<(NavMeshNode, NavMeshNode), List<NavMeshLinkBlockingTileClumpModel>> blockingTileClumpsByNodePair = GetBlockingTileClumpsByNodePair();
        nodes.Add(new NavMeshNode(coords));
        SetBlockingTileClumpsByNodePair(blockingTileClumpsByNodePair);
        return true;
    }

    public bool MoveNode(NavMeshNode node, GridCoords newCoords)
    {
        if (HasNodeAt(newCoords)) return false;

        node.coords = newCoords;
        return true;
    }

    // Link keys are built from node ids, which are list positions and shift when nodes are added or removed,
    // so key blocking tile clump data by node references across such changes
    Dictionary<(NavMeshNode, NavMeshNode), List<NavMeshLinkBlockingTileClumpModel>> GetBlockingTileClumpsByNodePair()
    {
        Dictionary<(NavMeshNode, NavMeshNode), List<NavMeshLinkBlockingTileClumpModel>> blockingTileClumpsByNodePair = [];
        Dictionary<NavMeshNode, int> nodeToId = GetNodeToId();
        foreach ((NavMeshNode node, int nodeId) in nodeToId)
        {
            foreach (NavMeshNode neighbor in node.neighbors)
            {
                if (!nodeToId.TryGetValue(neighbor, out int neighborId)) continue;
                if (!blockingTileClumpsByLink.TryGetValue(NavMeshModel.GetLinkKey(nodeId, neighborId), out List<NavMeshLinkBlockingTileClumpModel>? blockingTileClumps)) continue;

                blockingTileClumpsByNodePair[(node, neighbor)] = blockingTileClumps;
            }
        }

        return blockingTileClumpsByNodePair;
    }

    void SetBlockingTileClumpsByNodePair(Dictionary<(NavMeshNode, NavMeshNode), List<NavMeshLinkBlockingTileClumpModel>> blockingTileClumpsByNodePair)
    {
        blockingTileClumpsByLink = [];
        Dictionary<NavMeshNode, int> nodeToId = GetNodeToId();
        foreach (((NavMeshNode node, NavMeshNode neighbor), List<NavMeshLinkBlockingTileClumpModel> blockingTileClumps) in blockingTileClumpsByNodePair)
        {
            if (!node.neighbors.Contains(neighbor)) continue;
            if (!nodeToId.TryGetValue(node, out int nodeId) || !nodeToId.TryGetValue(neighbor, out int neighborId)) continue;

            blockingTileClumpsByLink[NavMeshModel.GetLinkKey(nodeId, neighborId)] = blockingTileClumps;
        }
    }

    Dictionary<NavMeshNode, int> GetNodeToId()
    {
        Dictionary<NavMeshNode, int> nodeToId = [];
        int nodeId = 0;
        foreach (NavMeshNode node in AllNodes)
        {
            nodeToId[node] = nodeId++;
        }

        return nodeToId;
    }

    public void ReplaceAutogenNodes(List<NavMeshNode> newAutogenNodes)
    {
        Dictionary<int, List<NavMeshLinkBlockingTileClumpModel>> manualLinkBlockingTileClumps =
            GetBlockingTileClumpsForManualLinks();
        HashSet<NavMeshNode> manualNodes = new(nodes);
        foreach (NavMeshNode node in nodes)
        {
            node.neighbors.RemoveAll(neighbor => neighbor.type != NavMeshNodeType.Default || !manualNodes.Contains(neighbor));
        }

        autogenNodes.Clear();
        autogenNodes.AddRange(newAutogenNodes);
        blockingTileClumpsByLink = manualLinkBlockingTileClumps;
    }

    Dictionary<int, List<NavMeshLinkBlockingTileClumpModel>> GetBlockingTileClumpsForManualLinks()
    {
        Dictionary<int, List<NavMeshLinkBlockingTileClumpModel>> manualLinkBlockingTileClumps = [];
        Dictionary<NavMeshNode, int> manualNodeToId = [];
        for (int i = 0; i < nodes.Count; i++)
        {
            manualNodeToId[nodes[i]] = i;
        }

        for (int i = 0; i < nodes.Count; i++)
        {
            NavMeshNode node = nodes[i];
            if (node.type != NavMeshNodeType.Default) continue;

            foreach (NavMeshNode neighbor in node.neighbors)
            {
                if (neighbor.type != NavMeshNodeType.Default
                    || !manualNodeToId.TryGetValue(neighbor, out int neighborId))
                {
                    continue;
                }

                int linkKey = NavMeshModel.GetLinkKey(i, neighborId);
                if (!blockingTileClumpsByLink.TryGetValue(linkKey, out List<NavMeshLinkBlockingTileClumpModel>? blockingTileClumps)) continue;

                manualLinkBlockingTileClumps[linkKey] = CloneBlockingTileClumps(blockingTileClumps);
            }
        }

        return manualLinkBlockingTileClumps;
    }

    public bool RemoveNodesAt(HashSet<GridCoords> coordsToRemove)
    {
        List<NavMeshNode> nodesToRemove = nodes.Where(node => coordsToRemove.Contains(node.coords)).ToList();
        if (nodesToRemove.Count == 0) return false;

        Dictionary<(NavMeshNode, NavMeshNode), List<NavMeshLinkBlockingTileClumpModel>> blockingTileClumpsByNodePair = GetBlockingTileClumpsByNodePair();
        HashSet<NavMeshNode> nodesToRemoveHash = new(nodesToRemove);
        foreach (NavMeshNode node in AllNodes)
        {
            node.neighbors.RemoveAll(nodesToRemoveHash.Contains);
        }

        nodes.RemoveAll(nodesToRemoveHash.Contains);
        SetBlockingTileClumpsByNodePair(blockingTileClumpsByNodePair);
        return true;
    }

    // Shifts everything with the section's tiles, then removes nodes left outside the new bounds along with their links
    public void Resize(int rowShift, int colShift, int rowCount, int colCount)
    {
        Dictionary<(NavMeshNode, NavMeshNode), List<NavMeshLinkBlockingTileClumpModel>> blockingTileClumpsByNodePair = GetBlockingTileClumpsByNodePair();
        foreach (NavMeshNode node in AllNodes)
        {
            node.coords = node.coords.AddIJ(rowShift, colShift);
            node.chestCoords = node.chestCoords?.AddIJ(rowShift, colShift);
        }
        foreach (List<NavMeshLinkBlockingTileClumpModel> blockingTileClumps in blockingTileClumpsByNodePair.Values)
        {
            for (int k = 0; k < blockingTileClumps.Count; k++)
            {
                blockingTileClumps[k] = blockingTileClumps[k] with { topLeftCoords = blockingTileClumps[k].topLeftCoords.AddIJ(rowShift, colShift) };
            }
        }

        HashSet<NavMeshNode> outOfBounds = AllNodes
            .Where(node => node.coords.i < 0 || node.coords.j < 0 || node.coords.i >= rowCount || node.coords.j >= colCount)
            .ToHashSet();
        foreach (NavMeshNode node in AllNodes)
        {
            node.neighbors.RemoveAll(outOfBounds.Contains);
        }
        nodes.RemoveAll(outOfBounds.Contains);
        autogenNodes.RemoveAll(outOfBounds.Contains);
        SetBlockingTileClumpsByNodePair(blockingTileClumpsByNodePair);
    }

    public void ReplaceManualNodes(List<NavMeshNode> newNodes)
    {
        Dictionary<(NavMeshNode, NavMeshNode), List<NavMeshLinkBlockingTileClumpModel>> blockingTileClumpsByNodePair = GetBlockingTileClumpsByNodePair();
        HashSet<NavMeshNode> oldNodes = new(nodes);
        foreach (NavMeshNode node in autogenNodes)
        {
            node.neighbors.RemoveAll(oldNodes.Contains);
        }

        nodes = [.. newNodes];
        SetBlockingTileClumpsByNodePair(blockingTileClumpsByNodePair);
    }

    public List<NavMeshNode> GetNodesAt(HashSet<GridCoords> coords)
    {
        return AllNodes.Where(node => coords.Contains(node.coords)).ToList();
    }

    public bool Connect(NavMeshNode node1, NavMeshNode node2)
    {
        if (node1 == node2) return false;

        bool changed = false;
        if (!node1.neighbors.Contains(node2))
        {
            node1.neighbors.Add(node2);
            changed = true;
        }
        if (!node2.neighbors.Contains(node1))
        {
            node2.neighbors.Add(node1);
            changed = true;
        }

        return changed;
    }

    public bool ConnectOneWay(NavMeshNode startNode, NavMeshNode endNode)
    {
        if (startNode == endNode || startNode.neighbors.Contains(endNode)) return false;

        startNode.neighbors.Add(endNode);
        return true;
    }

    public bool Disconnect(NavMeshNode node1, NavMeshNode node2)
    {
        bool removedFromNode1 = node1.neighbors.Remove(node2);
        bool removedFromNode2 = node2.neighbors.Remove(node1);
        if (removedFromNode1)
        {
            RemoveBlockingTileClumpsForLink(node1, node2);
        }
        if (removedFromNode2)
        {
            RemoveBlockingTileClumpsForLink(node2, node1);
        }
        return removedFromNode1 || removedFromNode2;
    }

    public bool RemoveBlockingTileClumpsForLink(NavMeshNode startNode, NavMeshNode endNode)
    {
        if (!TryGetNodeId(startNode, out int startNodeId) || !TryGetNodeId(endNode, out int endNodeId))
        {
            return false;
        }

        return blockingTileClumpsByLink.Remove(NavMeshModel.GetLinkKey(startNodeId, endNodeId));
    }

    bool TryGetNodeId(NavMeshNode nodeToFind, out int nodeId)
    {
        nodeId = 0;
        foreach (NavMeshNode node in AllNodes)
        {
            if (ReferenceEquals(node, nodeToFind))
            {
                return true;
            }

            nodeId++;
        }

        nodeId = -1;
        return false;
    }

    public void SetBlockingTileClumpsByLink(Dictionary<int, List<NavMeshLinkBlockingTileClumpModel>> newBlockingTileClumpsByLink)
    {
        blockingTileClumpsByLink = CloneBlockingTileClumpsByLink(newBlockingTileClumpsByLink);
    }

    private List<NavMeshNode> GetListForNode(NavMeshNode node)
    {
        return node.type == NavMeshNodeType.Default ? nodes : autogenNodes;
    }

    private static Dictionary<int, List<NavMeshLinkBlockingTileClumpModel>> CloneBlockingTileClumpsByLink(
        Dictionary<int, List<NavMeshLinkBlockingTileClumpModel>>? source)
    {
        Dictionary<int, List<NavMeshLinkBlockingTileClumpModel>> clone = [];
        if (source == null) return clone;

        foreach ((int linkKey, List<NavMeshLinkBlockingTileClumpModel> blockingTileClumps) in source)
        {
            clone[linkKey] = CloneBlockingTileClumps(blockingTileClumps);
        }

        return clone;
    }

    private static List<NavMeshLinkBlockingTileClumpModel> CloneBlockingTileClumps(
        List<NavMeshLinkBlockingTileClumpModel> source)
    {
        List<NavMeshLinkBlockingTileClumpModel> clone = [];
        foreach (NavMeshLinkBlockingTileClumpModel blockingTileClump in source)
        {
            clone.Add(new NavMeshLinkBlockingTileClumpModel(
                blockingTileClump.tileClumpId,
                blockingTileClump.tileClumpName,
                blockingTileClump.topLeftCoords));
        }

        return clone;
    }

    public static NavMesh GenerateFromMapSections(List<MapSectionModel> mapSections, Dictionary<int, Tile> idToTile)
    {
        NavMesh navMesh = new(null);

        foreach (MapSectionModel mapSection in mapSections)
        {
            Dictionary<GridCoords, NavMeshNode> coordsToNode = [];

            for (int i = 0; i < mapSection.rowCount; i++)
            {
                for (int j = 0; j < mapSection.colCount; j++)
                {
                    if (!IsWalkable(mapSection, idToTile, i, j)) continue;

                    GridCoords coords = new(i, j);
                    NavMeshNode node = new(coords);
                    coordsToNode[coords] = node;
                    navMesh.nodes.Add(node);
                }
            }

            foreach ((GridCoords coords, NavMeshNode node) in coordsToNode)
            {
                AddNeighborIfExists(node, coordsToNode, coords.AddIJ(-1, 0));
                AddNeighborIfExists(node, coordsToNode, coords.AddIJ(1, 0));
                AddNeighborIfExists(node, coordsToNode, coords.AddIJ(0, -1));
                AddNeighborIfExists(node, coordsToNode, coords.AddIJ(0, 1));
            }
        }

        return navMesh;
    }

    private static bool IsWalkable(MapSectionModel mapSection, Dictionary<int, Tile> idToTile, int i, int j)
    {
        for (int layerIndex = mapSection.baseLayerIndex; layerIndex < mapSection.layers.Count; layerIndex++)
        {
            int tileId = mapSection.layers[layerIndex].tileGrid[i, j];
            if (tileId == Tile.TransparentTileId) continue;

            Tile tile = idToTile[tileId];
            if (tile.hitboxMode != TileHitboxMode.None)
            {
                return false;
            }
        }

        return true;
    }

    private static void AddNeighborIfExists(NavMeshNode node, Dictionary<GridCoords, NavMeshNode> coordsToNode, GridCoords neighborCoords)
    {
        if (coordsToNode.TryGetValue(neighborCoords, out NavMeshNode? neighbor))
        {
            node.neighbors.Add(neighbor);
        }
    }
}
