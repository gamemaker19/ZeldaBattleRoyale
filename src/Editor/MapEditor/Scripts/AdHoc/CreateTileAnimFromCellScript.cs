using Editor;
using Shared;

namespace MapEditor;

public partial class State
{
    // Builds a tile animation starting at the single selected cell, taking each next frame from jOffset tiles to the right
    // (negative goes left) on the same layer as the clicked cell's top tile.
    [Script("cta", "Create tile animation from selected cell: cta <jOffset> <frameCount> [duration]", "Tiles")]
    public void CreateTileAnimFromCell(string[] args)
    {
        const string usage = "Usage: cta <jOffset> <frameCount> [duration]";
        int? duration = null;
        if (args.Length < 2 ||
            !int.TryParse(args[0], out int jOffset) || jOffset == 0 ||
            !int.TryParse(args[1], out int frameCount) || frameCount < 2 ||
            (args.Length >= 3 && !TryParseDuration(args[2], out duration)))
        {
            Prompt.ShowError(usage);
            return;
        }

        SectionsSC sectionsSC = lastSelectedSectionsSC;
        if (sectionsSC.selectedTileCoords.Count != 1)
        {
            Prompt.ShowError("Select a single cell.");
            return;
        }

        GridCoords start = sectionsSC.selectedTileCoords[0];
        if (sectionsSC.GetTopTileId(start.i, start.j) == Tile.TransparentTileId)
        {
            Prompt.ShowError("Selected cell is transparent.");
            return;
        }

        MapSection section = sectionsSC.selectedMapSection;
        MapSectionLayer layer = section.layers[sectionsSC.GetTopTileLayer(start.i, start.j)];
        List<int> tileIds = [];
        for (int frame = 0; frame < frameCount; frame++)
        {
            int j = start.j + frame * jOffset;
            if (j < 0 || j >= section.colCount)
            {
                Prompt.ShowSelectableError($"Frame {frame + 1} at column {j} is out of bounds.");
                return;
            }
            int tileId = layer.tileGrid[start.i, j];
            if (tileId == Tile.TransparentTileId)
            {
                Prompt.ShowSelectableError($"Frame {frame + 1} at column {j} is transparent.");
                return;
            }
            tileIds.Add(tileId);
        }

        if (tileIds.Distinct().Count() != tileIds.Count)
        {
            Prompt.ShowError("Frames resolve to duplicate tiles.");
            return;
        }
        if (tileAnimationSC.tileAnimations.Any(ta => ta.tileIds.Intersect(tileIds).Any()))
        {
            Prompt.ShowError("Tile id(s) already used in existing animation.");
            return;
        }

        context.ApplyCodeCommit(RedrawData.ToolingAll, DirtyFlag.TileAnimation, () =>
        {
            TileAnimation newTileAnim = new(context, new TileAnimationModel(tileAnimationSC.currentTileAnimationId + 1, tileIds, duration));
            tileAnimationSC.tileAnimations.Add(newTileAnim);
            tileAnimationSC.selectedTileAnimation = newTileAnim;
            showTileAnimations = true;
        });
    }

    static bool TryParseDuration(string arg, out int? duration)
    {
        duration = null;
        if (!int.TryParse(arg, out int parsed) || parsed <= 0) return false;
        duration = parsed;
        return true;
    }
}
