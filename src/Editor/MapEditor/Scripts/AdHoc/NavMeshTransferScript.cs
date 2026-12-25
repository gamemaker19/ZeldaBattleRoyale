// Copies the manual (Default) nav mesh nodes and their links from one map section to another by position, e.g. light world -> dark world.
// Node ids aren't preserved, and entrance/chest nodes and blocking tile clump data are not carried over.
//
// enm (export): writes the selected map section's manual nodes to nav_mesh_export.json on the desktop.
// inm (import): replaces the selected map section's manual nodes with the ones in that file, in one undoable commit.
using Editor;
using Shared;

namespace MapEditor;

public record NavMeshTransferNode(GridCoords coords, List<int> neighbors);
public record NavMeshTransferData(string sourceSection, List<NavMeshTransferNode> nodes);

public partial class State
{
    FilePath navMeshTransferPath => PathConstants.debugFolderPath.AppendFile("nav_mesh_export.json");

    [Script("enm", "Export manual nav mesh nodes of selected map section", "Nav Mesh")]
    public void ExportNavMeshNodes(string[] args)
    {
        MapSection mapSection = mapSectionsSC.selectedMapSection;
        List<NavMeshNode> manualNodes = mapSection.navMesh.nodes.Where(node => node.type == NavMeshNodeType.Default).ToList();
        if (manualNodes.Count == 0)
        {
            Prompt.ShowError($"No manual nav mesh nodes in \"{mapSection.name}\".");
            return;
        }

        Dictionary<NavMeshNode, int> nodeToIndex = [];
        for (int i = 0; i < manualNodes.Count; i++)
        {
            nodeToIndex[manualNodes[i]] = i;
        }

        List<NavMeshTransferNode> exported = [];
        int linkCount = 0;
        foreach (NavMeshNode node in manualNodes)
        {
            List<int> neighbors = [];
            foreach (NavMeshNode neighbor in node.neighbors)
            {
                if (nodeToIndex.TryGetValue(neighbor, out int neighborIndex)) neighbors.Add(neighborIndex);
            }
            linkCount += neighbors.Count;
            exported.Add(new NavMeshTransferNode(node.coords, neighbors));
        }

        JsonHelpers.SerializeToJsonFile(navMeshTransferPath, new NavMeshTransferData(mapSection.name, exported));
        Prompt.ShowMessage($"Exported {exported.Count} nav mesh node(s) and {linkCount} directed link(s) from \"{mapSection.name}\" to {navMeshTransferPath.fullPath}");
    }

    [Script("inm", "Import manual nav mesh nodes into selected map section (replaces existing manual nodes)", "Nav Mesh")]
    public void ImportNavMeshNodes(string[] args)
    {
        if (!navMeshTransferPath.Exists())
        {
            Prompt.ShowError($"File not found: {navMeshTransferPath.fullPath}");
            return;
        }
        NavMeshTransferData data = JsonHelpers.DeserializeJsonFile<NavMeshTransferData>(navMeshTransferPath);

        MapSection mapSection = mapSectionsSC.selectedMapSection;
        NavMeshNode?[] indexToNode = new NavMeshNode?[data.nodes.Count];
        HashSet<GridCoords> usedCoords = [];
        List<NavMeshNode> newNodes = [];
        int outOfBoundsCount = 0;
        int duplicateCount = 0;
        for (int i = 0; i < data.nodes.Count; i++)
        {
            GridCoords coords = data.nodes[i].coords;
            if (coords.i < 0 || coords.i >= mapSection.rowCount || coords.j < 0 || coords.j >= mapSection.colCount)
            {
                outOfBoundsCount++;
                continue;
            }
            if (!usedCoords.Add(coords))
            {
                duplicateCount++;
                continue;
            }

            NavMeshNode node = new(coords);
            indexToNode[i] = node;
            newNodes.Add(node);
        }

        int linkCount = 0;
        for (int i = 0; i < data.nodes.Count; i++)
        {
            NavMeshNode? node = indexToNode[i];
            if (node == null) continue;
            foreach (int neighborIndex in data.nodes[i].neighbors)
            {
                if (neighborIndex < 0 || neighborIndex >= indexToNode.Length) continue;
                NavMeshNode? neighbor = indexToNode[neighborIndex];
                if (neighbor == null || neighbor == node || node.neighbors.Contains(neighbor)) continue;
                node.neighbors.Add(neighbor);
                linkCount++;
            }
        }

        int removedCount = mapSection.navMesh.nodes.Count;
        context.ApplyCodeCommit(RedrawData.ToolingAll, [], () =>
        {
            NavMesh before = mapSection.navMesh.Clone();
            mapSection.navMesh.ReplaceManualNodes(newNodes);
            NavMesh after = mapSection.navMesh.Clone();

            mapSection.isDirty = true;
            showNavMesh = true;
            undoManager?.AddUndoNode(
                () => mapSection.navMesh.ReplaceFrom(before),
                () => mapSection.navMesh.ReplaceFrom(after),
                null);
        });

        string skippedText = outOfBoundsCount > 0 || duplicateCount > 0
            ? $"\nSkipped {outOfBoundsCount} out-of-bounds and {duplicateCount} duplicate-position node(s)."
            : "";
        string autogenText = mapSection.navMesh.autogenNodes.Count > 0
            ? "\nThis section has entrance/chest nodes whose links to the old manual nodes were removed. Rerun aga to relink them."
            : "";
        Prompt.ShowMessage($"Replaced {removedCount} manual nav mesh node(s) in \"{mapSection.name}\" with {newNodes.Count} node(s) and {linkCount} directed link(s) from \"{data.sourceSection}\".{skippedText}{autogenText}");
    }
}
