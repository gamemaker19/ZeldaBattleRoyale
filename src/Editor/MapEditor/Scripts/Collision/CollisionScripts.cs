using Editor;
using Shared;
using System.Windows.Input;

namespace MapEditor;

public record MapMarker(List<GridCoords> tiles, string label);

public partial class State
{
    // Only shown in the map canvas, never saved. Not updated by edits made after the script that set them ran
    public Dictionary<MapSection, List<MapMarker>> mapSectionToMarkers = [];

    [Script("voob", "Validate that characters can't get out of bounds without an entrance, and mark where they can (cmk clears the marks)", "Validation")]
    public void ValidateOutOfBoundsScript(string[] args)
    {
        Dictionary<MapSection, List<MapMarker>> sectionToMarkers = [];
        List<string> issues = [];
        List<string> uncheckedSectionNames = [];
        foreach ((MapSection mapSection, _, ReachableAreaFinder reachableArea) in GetReachableAreas())
        {
            if (!reachableArea.hasSeeds) uncheckedSectionNames.Add(mapSection.name);

            List<MapMarker> markers = [];
            foreach (ReachableAreaExit exit in reachableArea.exits)
            {
                string exitText = exit.isVoid ? "onto empty tiles" : "past the edge";
                markers.Add(new MapMarker(exit.tiles, $"Gets out {exitText}"));
                string jumpText = "";
                if (exit.jumps.Count > 0)
                {
                    GridCoords jumpFrom = exit.jumps.Last().from;
                    markers.Add(new MapMarker([jumpFrom], "Ledge jump that leads out"));
                    jumpText = $", after a ledge jump from {FormatMarkerCoords(jumpFrom, mapSection)}";
                }
                issues.Add($"{FormatMarkerCoords(exit.coords, mapSection)}: gets out {exitText}{jumpText}");
            }
            if (markers.Count > 0) sectionToMarkers[mapSection] = markers;
        }
        SetMapMarkers(sectionToMarkers);

        string uncheckedText = uncheckedSectionNames.Count == 0 ? ""
            : $"\n\nNot checked, since they have no usable nav node or entrance to start from: {string.Join(", ", uncheckedSectionNames)}";
        if (issues.Count == 0)
        {
            Prompt.ShowMessage("No ways out of bounds found." + uncheckedText);
            return;
        }
        Prompt.ShowScrollableMessage($"{issues.Count} way(s) out of bounds, marked on the map. Ctrl+G jumps to coords:\n\n{string.Join("\n", issues)}{uncheckedText}", "Ways out of bounds");
    }

    [Script("fmc", "Find tiles that might be missing collision, and mark them for you to look over (cmk clears the marks)", "Validation")]
    public void FindMissingCollisionScript(string[] args)
    {
        List<(MapSection mapSection, MapSectionModel model, ReachableAreaFinder reachableArea)> reachableAreas = GetReachableAreas();
        MissingCollisionFinder finder = new(reachableAreas.SelectList(area => area.model), tileset);
        Dictionary<MapSection, List<MapMarker>> sectionToMarkers = [];
        List<string> lines = [];
        foreach ((MapSection mapSection, MapSectionModel model, ReachableAreaFinder reachableArea) in reachableAreas)
        {
            List<MissingCollisionSuspect> suspects = finder.Find(model, reachableArea.reachableTiles);
            if (suspects.Count == 0) continue;
            sectionToMarkers[mapSection] = suspects.SelectList(suspect => new MapMarker(suspect.tiles, suspect.reason));
            lines.AddRange(suspects.Select(suspect => $"{FormatMarkerCoords(suspect.tiles[0], mapSection)}: {suspect.reason} ({suspect.tiles.Count} tile(s))"));
        }
        SetMapMarkers(sectionToMarkers);

        if (lines.Count == 0)
        {
            Prompt.ShowMessage("Nothing looks like it's missing collision.");
            return;
        }
        Prompt.ShowScrollableMessage($"{lines.Count} place(s) might be missing collision, marked on the map. Many can be fine as they are. Ctrl+G jumps to coords:\n\n{string.Join("\n", lines)}",
            "Possible missing collision");
    }

    [Script("cmk", "Clear the marks voob and fmc put on the map", "Validation")]
    public void ClearMapMarkersScript(string[] args)
    {
        SetMapMarkers([]);
    }

    void SetMapMarkers(Dictionary<MapSection, List<MapMarker>> sectionToMarkers)
    {
        mapSectionToMarkers = sectionToMarkers;
        Redraw(RedrawData.ToolingAll);
    }

    List<(MapSection mapSection, MapSectionModel model, ReachableAreaFinder reachableArea)> GetReachableAreas()
    {
        // Takes several seconds on a big map
        Mouse.OverrideCursor = Cursors.Wait;
        try
        {
            List<TileClumpModel> tileClumps = tileClumpSC.ToModel();
            return mapSectionsSC.mapSections.SelectList(mapSection =>
            {
                MapSectionModel model = mapSection.ToModel();
                return (mapSection, model, new ReachableAreaFinder(model, tileset.idToTile, tileClumps));
            });
        }
        finally
        {
            Mouse.OverrideCursor = null;
        }
    }

    // What Ctrl+G takes
    static string FormatMarkerCoords(GridCoords coords, MapSection mapSection) => $"{coords},{mapSection.name}";
}
