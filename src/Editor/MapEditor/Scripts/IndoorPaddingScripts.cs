using Editor;
using Shared;

namespace MapEditor;

public partial class State
{
    // Defaults follow the indoor padding guideline in the map editor docs (mapmaking/guidelines_and_tips.html)
    const int DefaultPadCount = 2;
    const int DefaultBottomPadCount = 1;

    // Pads an indoor section with ceiling rows, so the camera can scroll up far enough that the HUD covers ceiling instead of the room's top wall
    [Script("padtop", "Pad top of current map section with ceiling rows, up to N (default 2). Usage: padtop [N]", "Map Sections")]
    public void PadTopScript(string[] args)
    {
        if (TryParsePadArgs(args, [DefaultPadCount], out int[] counts)) PadWithCeilingRows(counts[0], 0);
    }

    [Script("padbottom", "Pad bottom of current map section with ceiling rows, up to N (default 1). Usage: padbottom [N]", "Map Sections")]
    public void PadBottomScript(string[] args)
    {
        if (TryParsePadArgs(args, [DefaultBottomPadCount], out int[] counts)) PadWithCeilingRows(0, counts[0]);
    }

    [Script("padboth", "Pad top and bottom of current map section with ceiling rows, up to TOP and BOTTOM (default 2 and 1). Usage: padboth [TOP] [BOTTOM]", "Map Sections")]
    public void PadBothScript(string[] args)
    {
        if (TryParsePadArgs(args, [DefaultPadCount, DefaultBottomPadCount], out int[] counts)) PadWithCeilingRows(counts[0], counts[1]);
    }

    [Script("padleft", "Pad left of current map section with ceiling columns, up to N (default 2). Usage: padleft [N]", "Map Sections")]
    public void PadLeftScript(string[] args)
    {
        if (TryParsePadArgs(args, [DefaultPadCount], out int[] counts)) PadWithCeilingCols(counts[0], 0);
    }

    [Script("padright", "Pad right of current map section with ceiling columns, up to N (default 2). Usage: padright [N]", "Map Sections")]
    public void PadRightScript(string[] args)
    {
        if (TryParsePadArgs(args, [DefaultPadCount], out int[] counts)) PadWithCeilingCols(0, counts[0]);
    }

    static bool TryParsePadArgs(string[] args, int[] defaults, out int[] counts)
    {
        counts = [.. defaults];
        int maxArgs = defaults.Length;
        if (args.Length > maxArgs)
        {
            Prompt.ShowError($"Expected at most {maxArgs} count(s).");
            return false;
        }
        for (int k = 0; k < args.Length; k++)
        {
            if (!int.TryParse(args[k], out counts[k]) || counts[k] < 0)
            {
                Prompt.ShowError($"Count \"{args[k]}\" must be a whole number, 0 or more.");
                return false;
            }
        }
        return true;
    }

    void PadWithCeilingRows(int minTopRows, int minBottomRows)
    {
        MapSection mapSection = mapSectionsSC.selectedMapSection;
        int[,] firstGrid = mapSection.firstLayer.tileGrid;
        int rows = mapSection.rowCount;
        int cols = mapSection.colCount;

        int? ceilingTileId = PickCeilingTileId(firstGrid);
        if (ceilingTileId == null)
        {
            Prompt.ShowError("Couldn't pick a ceiling tile: the section's edges are all transparent.");
            return;
        }

        int topCount = CountCeilingLines(mapSection, ceilingTileId.Value, 0, 1, false);
        int bottomCount = CountCeilingLines(mapSection, ceilingTileId.Value, rows - 1, -1, false);
        int topAdd = Math.Max(0, minTopRows - topCount);
        int bottomAdd = Math.Max(0, minBottomRows - bottomCount);
        if (topAdd == 0 && bottomAdd == 0)
        {
            Prompt.ShowMessage($"Already has {topCount} ceiling rows on top and {bottomCount} on bottom (ceiling tile {ceilingTileId}).");
            return;
        }

        context.ApplyCodeCommit(new(RedrawFlag.All, mapSectionsSC.redrawTarget), mapSectionsSC.defaultDirtyFlag, () =>
        {
            int TS = mapSectionsSC.TS;
            if (bottomAdd > 0) mapSection.Resize(rows + bottomAdd, cols, TS, false);
            if (topAdd > 0) mapSection.Resize(rows + bottomAdd + topAdd, cols, TS, true);

            int newRows = mapSection.rowCount;
            for (int i = newRows - bottomAdd; i < newRows; i++)
            {
                FillCeilingRow(mapSection, ceilingTileId.Value, i, i - 1, true);
            }
            for (int i = topAdd - 1; i >= 0; i--)
            {
                FillCeilingRow(mapSection, ceilingTileId.Value, i, i + 1, false);
            }
            mapSection.QueueOnPropertyChanged(nameof(mapSection.displaySize));
        });

        Prompt.ShowMessage($"Added {topAdd} ceiling rows on top (had {topCount}) and {bottomAdd} on bottom (had {bottomCount}), using ceiling tile {ceilingTileId}.");
    }

    // New columns are plain ceiling on the first layer and empty on the others
    void PadWithCeilingCols(int minLeftCols, int minRightCols)
    {
        MapSection mapSection = mapSectionsSC.selectedMapSection;
        int rows = mapSection.rowCount;
        int cols = mapSection.colCount;

        int? ceilingTileId = PickCeilingTileId(mapSection.firstLayer.tileGrid);
        if (ceilingTileId == null)
        {
            Prompt.ShowError("Couldn't pick a ceiling tile: the section's edges are all transparent.");
            return;
        }

        int leftCount = CountCeilingLines(mapSection, ceilingTileId.Value, 0, 1, true);
        int rightCount = CountCeilingLines(mapSection, ceilingTileId.Value, cols - 1, -1, true);
        int leftAdd = Math.Max(0, minLeftCols - leftCount);
        int rightAdd = Math.Max(0, minRightCols - rightCount);
        if (leftAdd == 0 && rightAdd == 0)
        {
            Prompt.ShowMessage($"Already has {leftCount} ceiling columns on the left and {rightCount} on the right (ceiling tile {ceilingTileId}).");
            return;
        }

        context.ApplyCodeCommit(new(RedrawFlag.All, mapSectionsSC.redrawTarget), mapSectionsSC.defaultDirtyFlag, () =>
        {
            int TS = mapSectionsSC.TS;
            if (rightAdd > 0) mapSection.Resize(rows, cols + rightAdd, TS, false);
            if (leftAdd > 0) mapSection.Resize(rows, cols + rightAdd + leftAdd, TS, true);

            int newCols = mapSection.colCount;
            List<TileInstance> newTiles = [];
            for (int i = 0; i < rows; i++)
            {
                for (int j = 0; j < leftAdd; j++) newTiles.Add(new TileInstance(i, j, ceilingTileId.Value));
                for (int j = newCols - rightAdd; j < newCols; j++) newTiles.Add(new TileInstance(i, j, ceilingTileId.Value));
            }
            mapSection.firstLayer.ChangeTileGrid(newTiles);
            mapSection.QueueOnPropertyChanged(nameof(mapSection.displaySize));
        });

        Prompt.ShowMessage($"Added {leftAdd} ceiling columns on the left (had {leftCount}) and {rightAdd} on the right (had {rightCount}), using ceiling tile {ceilingTileId}.");
    }

    // The corner tile if at least 3 corners agree, otherwise the most common tile on the section's edges
    static int? PickCeilingTileId(int[,] grid)
    {
        int rows = grid.GetLength(0);
        int cols = grid.GetLength(1);
        int[] corners = [grid[0, 0], grid[0, cols - 1], grid[rows - 1, 0], grid[rows - 1, cols - 1]];
        foreach (int corner in corners)
        {
            if (corner != Tile.TransparentTileId && corners.Count(c => c == corner) >= 3) return corner;
        }

        Dictionary<int, int> counts = [];
        for (int i = 0; i < rows; i++)
        {
            for (int j = 0; j < cols; j++)
            {
                if (i != 0 && i != rows - 1 && j != 0 && j != cols - 1) continue;
                if (grid[i, j] == Tile.TransparentTileId) continue;
                counts[grid[i, j]] = counts.GetValueOrDefault(grid[i, j]) + 1;
            }
        }
        return counts.Count > 0 ? counts.MaxBy(pair => pair.Value).Key : null;
    }

    // Counts rows (or columns) inward from an edge whose visible tiles are all ceiling. Looks at the topmost visible tile, so a doorway
    // covered by ceiling on a layer above still counts
    int CountCeilingLines(MapSection mapSection, int ceilingTileId, int edge, int step, bool isCols)
    {
        int lineCount = isCols ? mapSection.colCount : mapSection.rowCount;
        int lineLength = isCols ? mapSection.rowCount : mapSection.colCount;
        int count = 0;
        for (int line = edge; line >= 0 && line < lineCount; line += step)
        {
            bool isCeilingLine = true;
            for (int k = 0; k < lineLength; k++)
            {
                int tileId = isCols ? GetTopVisibleTileId(mapSection, k, line) : GetTopVisibleTileId(mapSection, line, k);
                if (tileId != ceilingTileId)
                {
                    isCeilingLine = false;
                    break;
                }
            }
            if (!isCeilingLine) break;
            count++;
        }
        return count;
    }

    int GetTopVisibleTileId(MapSection mapSection, int i, int j)
    {
        for (int layerIndex = mapSection.layers.Count - 1; layerIndex >= 0; layerIndex--)
        {
            int tileId = mapSection.layers[layerIndex].tileGrid[i, j];
            if (tileId != Tile.TransparentTileId && !tileset.GetTileById(tileId).HasTag(TileTag.Invisible)) return tileId;
        }
        return Tile.TransparentTileId;
    }

    // Matches the neighboring row so going through a doorway looks the same: the first layer keeps its invisible tiles (and on the bottom,
    // transparent ones too), the second layer copies whatever it has
    void FillCeilingRow(MapSection mapSection, int ceilingTileId, int row, int neighborRow, bool keepTransparent)
    {
        int cols = mapSection.colCount;
        int[,] firstGrid = mapSection.firstLayer.tileGrid;
        List<TileInstance> firstLayerTiles = [];
        for (int j = 0; j < cols; j++)
        {
            int neighborTileId = firstGrid[neighborRow, j];
            bool keepNeighbor = (keepTransparent && neighborTileId == Tile.TransparentTileId) || tileset.GetTileById(neighborTileId).HasTag(TileTag.Invisible);
            firstLayerTiles.Add(new TileInstance(row, j, keepNeighbor ? neighborTileId : ceilingTileId));
        }
        mapSection.firstLayer.ChangeTileGrid(firstLayerTiles);

        if (mapSection.layers.Count < 2) return;
        MapSectionLayer secondLayer = mapSection.layers[1];
        List<TileInstance> secondLayerTiles = [];
        for (int j = 0; j < cols; j++)
        {
            secondLayerTiles.Add(new TileInstance(row, j, secondLayer.tileGrid[neighborRow, j]));
        }
        secondLayer.ChangeTileGrid(secondLayerTiles);
    }
}
