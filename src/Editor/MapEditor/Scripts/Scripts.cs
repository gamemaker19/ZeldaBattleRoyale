using Editor;
using Shared;
using System.Drawing;

namespace MapEditor;

public partial class State
{
    [Script("ss", "Show scripts", "General")]
    public void ShowScriptsScript(string[] args)
    {
        ShowScripts();
    }

    public void ShowScripts()
    {
        scriptManager.ShowScripts();
    }

    [Script("sgc", "Select grid coords", "Selection")]
    public void SelectGridCoordsScript(string[] args)
    {
        if (!TryParseGridCoordsCsv(args, out List<GridCoords> gridCoords, out string errorMessage))
        {
            Prompt.ShowError(errorMessage);
            return;
        }

        List<GridCoords> outOfBoundsGridCoords = gridCoords
            .Where(gridCoords => !lastSelectedSectionsSC.InBounds(gridCoords))
            .ToList();
        if (outOfBoundsGridCoords.Count > 0)
        {
            Prompt.ShowSelectableError($"Grid coords out of bounds for section '{lastSelectedSectionsSC.selectedMapSection.name}': {string.Join(", ", outOfBoundsGridCoords)}");
            return;
        }

        context.ApplyCodeCommit(new(RedrawFlag.Tooling, lastSelectedSectionsSC.redrawTarget), [], () =>
        {
            lastSelectedSectionsSC.selectedTileCoords.Replace(gridCoords);
        });
        lastSelectedSectionsSC.canvas.CenterScrollToPos(gridCoords[0].j * tileset.tileSize, gridCoords[0].i * tileset.tileSize);
    }

    private static bool TryParseGridCoordsCsv(string[] args, out List<GridCoords> gridCoords, out string errorMessage)
    {
        gridCoords = [];
        errorMessage = "";

        string csv = string.Join(",", args).Trim();
        if (csv.Unset())
        {
            errorMessage = "Usage: sgc i,j[,i,j...]";
            return false;
        }

        string[] parts = csv.Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);
        if (parts.Length == 0 || parts.Length % 2 != 0)
        {
            errorMessage = "Grid coords must be comma-separated i,j pairs.";
            return false;
        }

        for (int index = 0; index < parts.Length; index += 2)
        {
            if (!int.TryParse(parts[index], out int i) || !int.TryParse(parts[index + 1], out int j))
            {
                errorMessage = "Grid coords must be comma-separated i,j pairs.";
                return false;
            }

            gridCoords.Add(new GridCoords(i, j));
        }

        return true;
    }

    [Script("sts", "Show tile selection size", "Selection")]
    public void ShowTileSelectionSizeScript(string[] args)
    {
        SectionsSC sectionsSC = lastSelectedSectionsSC;
        GridRect? selectionGridRect = sectionsSC.GetSelectionGridRect();
        if (selectionGridRect == null)
        {
            Prompt.ShowError("Select at least one tile.");
            return;
        }

        GridRect rect = selectionGridRect.Value;
        Prompt.ShowMessage(
            $"Selected tile rect size: {rect.cols} x {rect.rows}\n" +
            $"Bounds: {FormatGridCoords(new GridCoords(rect.i1, rect.j1))} to {FormatGridCoords(new GridCoords(rect.i2, rect.j2))}\n" +
            $"Selected tiles: {sectionsSC.selectedTileCoords.Count}");
    }

    [Script("fl", "Flatten layers", "Map Sections")]
    public void FlattenLayersScript(string[] args)
    {
        SectionsSC sectionsSC = lastSelectedSectionsSC;
        MapSection mapSection = sectionsSC.selectedMapSection;
        if (mapSection.layers.Count < 2)
        {
            Prompt.ShowError("Section already has only one layer.");
            return;
        }

        List<TileInstance> flattenedTiles = [];
        for (int i = 0; i < mapSection.rowCount; i++)
        {
            for (int j = 0; j < mapSection.colCount; j++)
            {
                for (int layerIndex = mapSection.layers.Count - 1; layerIndex >= 0; layerIndex--)
                {
                    int tileId = mapSection.layers[layerIndex].tileGrid[i, j];
                    if (tileId != Tile.TransparentTileId)
                    {
                        flattenedTiles.Add(new TileInstance(i, j, tileId));
                        break;
                    }
                }
            }
        }

        context.ApplyCodeCommit(new(RedrawFlag.All, sectionsSC.redrawTarget), sectionsSC.defaultDirtyFlag, () =>
        {
            MapSectionLayer baseLayer = mapSection.firstLayer;
            baseLayer.ChangeTileGrid(flattenedTiles);
            for (int layerIndex = mapSection.layers.Count - 1; layerIndex >= 1; layerIndex--)
            {
                mapSection.RemoveLayer(layerIndex);
            }
            mapSection.baseLayerIndex = 0;
            mapSection.SelectLayerOnly(baseLayer);
        });
    }

    // Already runs before every save, but you can run it in a script to test it manually at any time
    [Script("v", "Validate", "Validation")]
    public void ValidateBeforeSaveScript(string[] args)
    {
        if (ValidateBeforeSave(out bool shownWarning) && !shownWarning)
        {
            Prompt.ShowMessage("No validation errors");
        }
    }

    // For if you need to save everything (to test the save code, or if dirty and enabling save button isn't working due to some bug)
    [Script("fs", "Force Save All", "General")]
    public void ForceSaveAllScript(string[] args)
    {
        ForceSaveAll();
        Prompt.ShowMessage("Done");
    }

    // Exports the selected tiles to a PNG image file of your choosing.
    [Script("ef", "Export selected tiles to image file (selected layers only, drawn bottom to top)", "Import/Export")]
    public void ExportTilesAsImageFile(string[] args)
    {
        lastSelectedSectionsSC.TilePixelsExportHelper(false, false);
    }

    [Script("es", "Export selected section to image file (selected layers only, drawn bottom to top)", "Import/Export")]
    public void ExportSectionAsImageFile(string[] args)
    {
        lastSelectedSectionsSC.ExportSectionAsImageFile();
    }

    // Imports tiles from a PNG image into the selected cell coordinate as the top left position.
    [Script("if", "Import tiles from image file", "Import/Export")]
    public void ImportTilesAsImageFile(string[] args)
    {
        string filePath = Prompt.SelectFile("Select image file to import", "", "png");
        if (!filePath.IsSet()) return;
        using Bitmap bitmap = BitmapHelpers.CreateBitmapFromFile(FilePath.New(filePath));
        lastSelectedSectionsSC.TilePixelsImportHelper(bitmap);
    }

    [Script("chests", "Count chests and big chests on the current map", "Map Sections")]
    public void CountChestsScript(string[] args)
    {
        int chestCount = 0;
        int bigChestCount = 0;
        foreach (MapSection mapSection in mapSectionsSC.mapSections)
        {
            foreach ((GridCoords _, TileClump clump) in FindClosedChests(mapSection))
            {
                if (IsBigChestClump(clump)) bigChestCount++;
                else chestCount++;
            }
        }
        Prompt.ShowMessage($"Chests: {chestCount}\nBig chests: {bigChestCount}\nTotal: {chestCount + bigChestCount}");
    }

    [Script("stg", "Snap to grid coords", "Navigation")]
    public void SnapToZone(string[] args)
    {
        if (args.Length == 0)
        {
            TextInputDialog dialog = new("Snap to grid coords", "Grid coords:", GetSnapToGridCoordsClipboardDefaultAnswer());
            if (dialog.ShowDialog() != true)
            {
                return;
            }

            args = dialog.Answer.Split(' ', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);
        }

        if (!TryParseSnapToGridCoordsArgs(args, out GridCoords coords, out string? mapSectionName))
        {
            Prompt.ShowError("Usage: stg i j OR stg i,j OR stg i,j,mapSection");
            return;
        }

        if (!TryGetSnapToGridCoordsTarget(mapSectionName, out SectionsSC sectionsSC, out MapSection mapSection))
        {
            Prompt.ShowError($"Map section not found: {mapSectionName}");
            return;
        }

        if (!IsGridCoordsInBounds(mapSection, coords))
        {
            Prompt.ShowSelectableError($"Grid coords out of bounds for section '{mapSection.name}': {coords}");
            return;
        }

        context.ApplyCodeCommit(new(RedrawFlag.Tooling, sectionsSC.redrawTarget), [], () =>
        {
            sectionsSC.selectedMapSection = mapSection;
            sectionsSC.selectedTileCoords.Replace([coords]);
        });
        sectionsSC.canvas.CenterScrollToPos(coords.j * tileset.tileSize, coords.i * tileset.tileSize);
    }

    static string GetSnapToGridCoordsClipboardDefaultAnswer()
    {
        try
        {
            if (!System.Windows.Clipboard.ContainsText())
            {
                return "";
            }

            string text = System.Windows.Clipboard.GetText().Trim();
            return IsSnapToGridCoordsClipboardFormat(text) ? text : "";
        }
        catch
        {
            return "";
        }
    }

    static bool IsSnapToGridCoordsClipboardFormat(string text)
    {
        string[] parts = text.Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);
        return parts.Length == 3
            && int.TryParse(parts[0], out _)
            && int.TryParse(parts[1], out _)
            && parts[2].IsSet();
    }

    static bool TryParseSnapToGridCoordsArgs(string[] args, out GridCoords coords, out string? mapSectionName)
    {
        coords = new GridCoords(0, 0);
        mapSectionName = null;

        string csv = string.Join(",", args).Trim();
        string[] parts = csv.Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);
        if (parts.Length != 2 && parts.Length != 3)
        {
            return false;
        }

        if (!int.TryParse(parts[0], out int i) || !int.TryParse(parts[1], out int j))
        {
            return false;
        }

        coords = new GridCoords(i, j);
        mapSectionName = parts.Length == 3 ? parts[2] : null;
        return mapSectionName == null || mapSectionName.IsSet();
    }

    bool TryGetSnapToGridCoordsTarget(string? mapSectionName, out SectionsSC sectionsSC, out MapSection mapSection)
    {
        sectionsSC = mapSectionsSC;
        mapSection = mapSectionsSC.selectedMapSection;
        if (mapSectionName == null)
        {
            return true;
        }

        if (TryGetMapSectionByName(mapSectionsSC, mapSectionName, out mapSection))
        {
            sectionsSC = mapSectionsSC;
            return true;
        }

        if (TryGetMapSectionByName(scratchSectionsSC, mapSectionName, out mapSection))
        {
            sectionsSC = scratchSectionsSC;
            return true;
        }

        return false;
    }

    static bool TryGetMapSectionByName(SectionsSC sectionsSC, string mapSectionName, out MapSection mapSection)
    {
        foreach (MapSection candidate in sectionsSC.mapSections)
        {
            if (candidate.name == mapSectionName)
            {
                mapSection = candidate;
                return true;
            }
        }

        mapSection = sectionsSC.selectedMapSection;
        return false;
    }

    static bool IsGridCoordsInBounds(MapSection mapSection, GridCoords coords)
    {
        return coords.i >= 0
            && coords.i < mapSection.rowCount
            && coords.j >= 0
            && coords.j < mapSection.colCount;
    }
}
