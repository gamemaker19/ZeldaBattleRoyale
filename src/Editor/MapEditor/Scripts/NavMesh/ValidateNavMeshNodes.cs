using Editor;
using Shared;

namespace MapEditor;

public partial class State
{
    [Script("vnn", "Validate nav mesh nodes", "Validation")]
    public void ValidateNavMeshNodesScript(string[] args)
    {
        List<string> validationIssues = [];
        int checkedNodeCount = 0;

        foreach (MapSection mapSection in mapSectionsSC.mapSections)
        {
            checkedNodeCount += ValidateStackedNavMeshNodes(mapSection, validationIssues);
        }

        if (validationIssues.Count == 0)
        {
            Prompt.ShowMessage($"No stacked nav mesh nodes across {checkedNodeCount} checked node(s).");
            return;
        }

        Prompt.ShowScrollableMessage(
            "Stacked nav mesh nodes found:\n\n" + string.Join("\n", validationIssues),
            "Stacked nav mesh nodes found");
    }

    int ValidateStackedNavMeshNodes(MapSection mapSection, List<string> validationIssues)
    {
        NavMeshModel navMeshModel = mapSection.navMesh.ToModel();
        List<NavMeshNodeModel> nodes = navMeshModel.nodes;

        foreach (IGrouping<GridCoords, NavMeshNodeModel> group in nodes.GroupBy(node => node.coords))
        {
            if (group.Count() <= 1) continue;

            validationIssues.Add(FormatStackedNavMeshNodeIssue(mapSection, group.Key, group.ToList()));
        }

        return nodes.Count;
    }

    static string FormatStackedNavMeshNodeIssue(MapSection mapSection, GridCoords coords, List<NavMeshNodeModel> nodes)
    {
        return $"Section '{mapSection.name}': {nodes.Count} nav mesh nodes at {FormatGridCoords(coords)}: {string.Join(", ", nodes.Select(FormatNavMeshNodeForStackedValidation))}.";
    }

    static string FormatNavMeshNodeForStackedValidation(NavMeshNodeModel node)
    {
        return $"node {node.id} ({node.type})";
    }
}
