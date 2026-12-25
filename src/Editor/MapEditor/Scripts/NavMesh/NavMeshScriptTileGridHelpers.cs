using Shared;

namespace MapEditor;

public partial class State
{
    bool TryGetSelectedNavMeshDirectedLinks(out MapSection mapSection, out List<NavMeshDirectedLink> links)
    {
        mapSection = mapSectionsSC.selectedMapSection;
        links = [];

        if (mapSectionsSC.isScratch)
        {
            return false;
        }

        List<NavMeshNode> selectedNodes = GetSelectedNavMeshNodesInSelectionOrder(mapSection, mapSectionsSC.selectedTileCoords);
        if (selectedNodes.Count != 2)
        {
            return false;
        }

        NavMeshNode node1 = selectedNodes[0];
        NavMeshNode node2 = selectedNodes[1];
        List<NavMeshNode> allNodes = mapSection.navMesh.AllNodes.ToList();
        int node1Id = allNodes.IndexOf(node1);
        int node2Id = allNodes.IndexOf(node2);
        if (node1Id == -1 || node2Id == -1)
        {
            return false;
        }

        AddSelectedNavMeshDirectedLinkIfExists(links, node1, node2, node1Id, node2Id);
        AddSelectedNavMeshDirectedLinkIfExists(links, node2, node1, node2Id, node1Id);
        return links.Count > 0;
    }

    static void AddSelectedNavMeshDirectedLinkIfExists(
        List<NavMeshDirectedLink> links,
        NavMeshNode startNode,
        NavMeshNode endNode,
        int startNodeId,
        int endNodeId)
    {
        if (startNode.neighbors.Contains(endNode))
        {
            links.Add(new NavMeshDirectedLink(startNode, endNode, startNodeId, endNodeId));
        }
    }

    static HashSet<int> GetNavMeshDirectedLinkKeys(List<NavMeshDirectedLink> links)
    {
        HashSet<int> linkKeys = [];
        foreach (NavMeshDirectedLink link in links)
        {
            linkKeys.Add(NavMeshModel.GetLinkKey(link.startNodeId, link.endNodeId));
        }

        return linkKeys;
    }

    record NavMeshDirectedLink(NavMeshNode startNode, NavMeshNode endNode, int startNodeId, int endNodeId);
}
