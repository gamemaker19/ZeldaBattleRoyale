using Editor;
using Shared;

namespace MapEditor;

public partial class State
{
    [Script("trim", "Trim transparent edges of current map section", "Map Sections")]
    public void TrimMapSection(string[] args)
    {
        MapSection mapSection = mapSectionsSC.selectedMapSection;
        int rows = mapSection.rowCount;
        int cols = mapSection.colCount;

        int minI = int.MaxValue, maxI = -1, minJ = int.MaxValue, maxJ = -1;
        foreach (MapSectionLayer layer in mapSection.layers)
        {
            for (int i = 0; i < rows; i++)
            {
                for (int j = 0; j < cols; j++)
                {
                    if (layer.tileGrid[i, j] == Tile.TransparentTileId) continue;
                    minI = Math.Min(minI, i);
                    maxI = Math.Max(maxI, i);
                    minJ = Math.Min(minJ, j);
                    maxJ = Math.Max(maxJ, j);
                }
            }
        }

        if (maxI == -1)
        {
            Prompt.ShowError("Map section is entirely transparent.");
            return;
        }

        int newRows = maxI - minI + 1;
        int newCols = maxJ - minJ + 1;
        if (newRows == rows && newCols == cols)
        {
            Prompt.ShowMessage("No transparent edges to trim.");
            return;
        }

        context.ApplyCodeCommit(new(RedrawFlag.All, mapSectionsSC.redrawTarget), mapSectionsSC.defaultDirtyFlag, () =>
        {
            mapSectionsSC.ResizeMapSectionCommit(rows - minI, cols - minJ, true);
            mapSectionsSC.ResizeMapSectionCommit(newRows, newCols, false);
        });

        Prompt.ShowMessage($"Trimmed from {rows}x{cols} to {newRows}x{newCols} (top {minI}, left {minJ}, bottom {rows - 1 - maxI}, right {cols - 1 - maxJ}).");
    }
}
