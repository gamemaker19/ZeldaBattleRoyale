using Editor;
using Pathfinding;
using Shared;
using System.Windows.Input;

namespace MapEditor;

public partial class State
{
    public List<GridCoords> pathfinderPathToDraw = [];
    public SectionsSC? pathfinderPathSectionsSC;
    public MapSection? pathfinderPathMapSection;
    public List<NavMeshNode> nodePathfinderPath = [];
    public SectionsSC? nodePathfinderPathSectionsSC;
    public MapSection? nodePathfinderPathMapSection;

    TilePathfinder defaultPathfinder => new((Tile tile, GridCoords coords) =>
    {
        if (tile.hasPitTag || tile.hasNoPathTag || tile.hasWaterTag) return false;
        return tile.hitboxMode == TileHitboxMode.None;
    }, null, new TilePathfinderNoAllocCache());
    public TilePathfinder nonBlockingTileClumpPathfinder => GetNonBlockingTileClumpPathfinder(false);

    // With avoidHazards, paths steer clear of spikes and cactus like the engine's bot pathfinding
    public TilePathfinder GetNonBlockingTileClumpPathfinder(bool allowWater, bool avoidHazards = false) => new((Tile tile, GridCoords coords) =>
    {
        if (tile.hasPitTag || tile.hasNoPathTag) return false;
        if (tile.hasWaterTag) return allowWater;
        return tile.hitboxMode == TileHitboxMode.None
            || NonBlockingTileClumpForNav(tile.tileClumpTypeForNav);
    }, !avoidHazards ? null : (tileGrid, coords) => BotTileHazards.IsNearHazard(tileGrid, coords) ? BotTileHazards.PathfindingCostMultiplier : 1, new TilePathfinderNoAllocCache());

    // Nav links only cross water when one of their nodes is in it, which bots take only if they can swim (the engine checks a link's
    // destination tiles). Two land nodes linked across water aren't supported: their paths treat water as a wall, so agn3 removes
    // such links and export fails on them. Put nodes in the water to make swim routes
    public const string WaterBetweenLandNodesIssue = "crosses water between two land nodes, which isn't supported (add a nav node in the water)";

    public static bool NavLinkTouchesWater(Tile[,] tileGrid, GridCoords startCoords, GridCoords endCoords)
    {
        return NavNodeTouchesWater(tileGrid, startCoords) || NavNodeTouchesWater(tileGrid, endCoords);
    }

    // Nodes stand on the 2x2 tiles from their coords, like the engine's destination check
    public static bool NavNodeTouchesWater(Tile[,] tileGrid, GridCoords coords)
    {
        for (int i = coords.i; i <= coords.i + 1; i++)
        {
            for (int j = coords.j; j <= coords.j + 1; j++)
            {
                if (i < 0 || i >= tileGrid.GetLength(0) || j < 0 || j >= tileGrid.GetLength(1)) continue;
                if (tileGrid[i, j]?.hasWaterTag == true) return true;
            }
        }
        return false;
    }

    static bool NonBlockingTileClumpForNav(TileClumpTypeForNav tileClumpType)
    {
        return tileClumpType == TileClumpTypeForNav.Pot
            || tileClumpType == TileClumpTypeForNav.Bush
            || tileClumpType == TileClumpTypeForNav.Door;
    }

    public void AddScriptHotkeys(HotkeyManager hotkeyManager)
    {
        hotkeyManager.AddHotkeys([
            new HotkeyConfig(Key.P, () => FindBestPathBetweenSelectedTilesScript([])),
            new HotkeyConfig(Key.O, () => FindBestPathBetweenSelectedNodesScript([])),
            new HotkeyConfig(Key.G, HotkeyModifier.Control, () => SnapToZone([])),
        ], null);
    }

    [Script("path", "Find best path between selected tiles", "Pathfinding")]
    public void FindBestPathBetweenSelectedTilesScript(string[] args)
    {
        if (!TryParseOptionalBoolArg(args, "accountForNonBushAndPotTileClumps", out bool accountForNonBushAndPotTileClumps, out string errorMessage))
        {
            Prompt.ShowError(errorMessage);
            return;
        }

        if (mapSectionsSC.selectedTileCoords.Count != 2)
        {
            return;
        }

        GridCoords start = mapSectionsSC.selectedTileCoords[0];
        GridCoords end = mapSectionsSC.selectedTileCoords[1];
        // If multiple layers are selected, use the lowest one
        int[,]? intTileGrid = mapSectionsSC.selectedMapSection.layers.FirstOrDefault(l => l.isSelected)?.tileGrid;
        if (intTileGrid == null) return;

        TilePathfinder pathfinder = accountForNonBushAndPotTileClumps
            ? nonBlockingTileClumpPathfinder
            : defaultPathfinder;

        Tile[,] tileGrid = GetTileGrid(intTileGrid);
        List<GridCoords> path = [];
        long perfStart = System.Diagnostics.Stopwatch.GetTimestamp();
        pathfinder.FindBestPath(path, tileGrid, start, end, int.MaxValue);
        double durationMs = (System.Diagnostics.Stopwatch.GetTimestamp() - perfStart) * 1000d / System.Diagnostics.Stopwatch.Frequency;
        Logger.Log($"Pathfinding took {durationMs:0.###} ms");

        if (path.Count == 0)
        {
            ClearPathfinderPath(mapSectionsSC);
            Prompt.ShowMessage("Could not find a path.");
            return;
        }

        ShowPathfinderPath(path, mapSectionsSC);
    }

    public void ShowPathfinderPath(List<GridCoords> path, SectionsSC sectionsSC)
    {
        pathfinderPathToDraw = new List<GridCoords>(path);
        pathfinderPathSectionsSC = sectionsSC;
        pathfinderPathMapSection = sectionsSC.selectedMapSection;
        Redraw(new(RedrawFlag.Tooling, sectionsSC.redrawTarget));
    }

    public void ClearPathfinderPath(SectionsSC sectionsSC)
    {
        pathfinderPathToDraw = [];
        pathfinderPathSectionsSC = null;
        pathfinderPathMapSection = null;
        Redraw(new(RedrawFlag.Tooling, sectionsSC.redrawTarget));
    }

    static bool TryParseOptionalBoolArg(string[] args, string argName, out bool value, out string errorMessage)
    {
        value = false;
        errorMessage = "";

        if (args.Length == 0)
        {
            return true;
        }

        if (args.Length > 1 || !bool.TryParse(args[0], out value))
        {
            errorMessage = $"Usage: path [{argName}: true|false]";
            return false;
        }

        return true;
    }

    [Script("npath", "Find best path between selected nav mesh nodes", "Pathfinding")]
    public void FindBestPathBetweenSelectedNodesScript(string[] args)
    {
        if (mapSectionsSC.isScratch)
        {
            return;
        }

        List<NavMeshNode> selectedNodes = GetSelectedNavMeshNodesInSelectionOrder(mapSectionsSC.selectedMapSection, mapSectionsSC.selectedTileCoords);
        if (selectedNodes.Count != 2)
        {
            return;
        }

        NodePathfinder.PathfindingResult result = new NodePathfinder(new NodePathfinderNoAllocCache()).FindBestPathTimed(selectedNodes[0], selectedNodes[1]);
        Logger.Log($"Node pathfinding took {result.durationMs:0.###} ms");

        if (result.path.Count == 0)
        {
            nodePathfinderPath = [];
            nodePathfinderPathSectionsSC = null;
            nodePathfinderPathMapSection = null;
            Redraw(new(RedrawFlag.Tooling, mapSectionsSC.redrawTarget));
            Prompt.ShowMessage("Could not find a node path.");
            return;
        }

        nodePathfinderPath = ReferenceEquals(result.path[0], selectedNodes[0])
            ? result.path
            : [selectedNodes[0], .. result.path];
        nodePathfinderPathSectionsSC = mapSectionsSC;
        nodePathfinderPathMapSection = mapSectionsSC.selectedMapSection;
        Redraw(new(RedrawFlag.Tooling, mapSectionsSC.redrawTarget));
    }

    static List<NavMeshNode> GetSelectedNavMeshNodesInSelectionOrder(MapSection mapSection, IEnumerable<GridCoords> selectedTileCoords)
    {
        List<NavMeshNode> selectedNodes = [];
        foreach (GridCoords selectedTileCoord in selectedTileCoords)
        {
            selectedNodes.AddRange(mapSection.navMesh.AllNodes.Where(node => node.coords.Equals(selectedTileCoord)));
        }

        return selectedNodes;
    }

    Tile[,] GetTileGrid(int[,] tileIdGrid)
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
}
