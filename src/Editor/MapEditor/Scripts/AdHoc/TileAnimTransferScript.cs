// Transfers tile animations between workspaces whose tiles are palette variants of each other (e.g. light world -> dark world).
// Tile animations reference tile ids, which differ per workspace, so they can't be copied directly. Instead, both workspaces keep a
// scratch section named "scratch_tile_anims" with the same tiles at the same cell positions (only colors differ).
//
// etap (export): scans scratch_tile_anims in the current workspace. For every non-transparent tile that's part of a tile animation,
// writes that animation to tile_anims_export.json on the desktop, with each frame stored as the (layer, i, j) cell where that frame's
// tile first appears in the section, plus the duration. Animations with a frame tile not present in the section are skipped and reported.
//
// itap (import): reads that JSON in the target workspace, looks up the tile id at each frame's cell in its own scratch_tile_anims, and
// creates the animations from those ids in one undoable commit. Animations are skipped (and reported) if a cell is out of bounds or
// transparent, frames resolve to duplicate tiles, or a tile is already in an existing animation.
using Editor;
using Shared;

namespace MapEditor;

public record TileAnimTransferCell(int layer, int i, int j);
public record TileAnimTransferAnim(int sourceId, List<TileAnimTransferCell> frames, int? duration);
public record TileAnimTransferData(List<TileAnimTransferAnim> animations);

public partial class State
{
    const string TileAnimScratchSectionName = "scratch_tile_anims";
    FilePath tileAnimTransferPath => PathConstants.debugFolderPath.AppendFile("tile_anims_export.json");

    MapSection? GetTileAnimScratchSection()
    {
        MapSection? section = scratchSectionsSC.mapSections.FirstOrDefault(ms => ms.name == TileAnimScratchSectionName);
        if (section == null) Prompt.ShowError($"Scratch section \"{TileAnimScratchSectionName}\" not found.");
        return section;
    }

    [Script("etap", "Export tile animations by scratch_tile_anims positions", "Import/Export")]
    public void ExportTileAnimsByPosition(string[] args)
    {
        MapSection? section = GetTileAnimScratchSection();
        if (section == null) return;

        Dictionary<int, TileAnimTransferCell> tileIdToFirstCell = [];
        HashSet<int> animIds = [];
        for (int layerIndex = 0; layerIndex < section.layers.Count; layerIndex++)
        {
            int[,] grid = section.layers[layerIndex].tileGrid;
            for (int i = 0; i < grid.GetLength(0); i++)
            {
                for (int j = 0; j < grid.GetLength(1); j++)
                {
                    int tileId = grid[i, j];
                    if (tileId == Tile.TransparentTileId) continue;
                    tileIdToFirstCell.TryAdd(tileId, new TileAnimTransferCell(layerIndex, i, j));
                    int? animId = tileAnimationSC.GetTileAnimationId(tileset.GetTileById(tileId));
                    if (animId != null) animIds.Add(animId.Value);
                }
            }
        }

        List<TileAnimTransferAnim> exported = [];
        List<int> skippedIds = [];
        foreach (TileAnimation tileAnim in tileAnimationSC.tileAnimations.Where(ta => animIds.Contains(ta.id)).OrderBy(ta => ta.id))
        {
            List<TileAnimTransferCell> frames = [];
            foreach (int tileId in tileAnim.tileIds)
            {
                if (!tileIdToFirstCell.TryGetValue(tileId, out TileAnimTransferCell? cell)) break;
                frames.Add(cell);
            }

            if (frames.Count != tileAnim.tileIds.Count)
            {
                skippedIds.Add(tileAnim.id);
                continue;
            }
            exported.Add(new TileAnimTransferAnim(tileAnim.id, frames, tileAnim.ToModel().duration));
        }

        if (exported.Count == 0)
        {
            Prompt.ShowError($"No exportable tile animations found in \"{TileAnimScratchSectionName}\".");
            return;
        }

        JsonHelpers.SerializeToJsonFile(tileAnimTransferPath, new TileAnimTransferData(exported));

        string skippedText = skippedIds.Count > 0
            ? $"\nSkipped {skippedIds.Count} animation(s) with frames missing from the section: {string.Join(", ", skippedIds)}"
            : "";
        Prompt.ShowMessage($"Exported {exported.Count} tile animation(s) to {tileAnimTransferPath.fullPath}{skippedText}");
    }

    [Script("itap", "Import tile animations by scratch_tile_anims positions", "Import/Export")]
    public void ImportTileAnimsByPosition(string[] args)
    {
        MapSection? section = GetTileAnimScratchSection();
        if (section == null) return;

        if (!tileAnimTransferPath.Exists())
        {
            Prompt.ShowError($"File not found: {tileAnimTransferPath.fullPath}");
            return;
        }
        TileAnimTransferData data = JsonHelpers.DeserializeJsonFile<TileAnimTransferData>(tileAnimTransferPath);

        HashSet<int> usedTileIds = tileAnimationSC.tileAnimations.SelectMany(ta => ta.tileIds).ToHashSet();
        List<(List<int> tileIds, int? duration)> toCreate = [];
        List<string> skipReasons = [];

        foreach (TileAnimTransferAnim anim in data.animations)
        {
            List<int> tileIds = [];
            string? skipReason = null;
            foreach (TileAnimTransferCell cell in anim.frames)
            {
                if (cell.layer < 0 || cell.layer >= section.layers.Count ||
                    cell.i < 0 || cell.i >= section.rowCount || cell.j < 0 || cell.j >= section.colCount)
                {
                    skipReason = $"cell (layer {cell.layer}, {cell.i}, {cell.j}) out of bounds";
                    break;
                }
                int tileId = section.layers[cell.layer].tileGrid[cell.i, cell.j];
                if (tileId == Tile.TransparentTileId)
                {
                    skipReason = $"cell (layer {cell.layer}, {cell.i}, {cell.j}) is transparent";
                    break;
                }
                tileIds.Add(tileId);
            }

            if (skipReason == null && tileIds.Distinct().Count() != tileIds.Count)
            {
                skipReason = "frames resolve to duplicate tiles";
            }
            if (skipReason == null && tileIds.Any(usedTileIds.Contains))
            {
                skipReason = "tile(s) already in an existing animation";
            }

            if (skipReason != null)
            {
                skipReasons.Add($"Source animation {anim.sourceId}: {skipReason}");
                continue;
            }

            usedTileIds.UnionWith(tileIds);
            toCreate.Add((tileIds, anim.duration));
        }

        if (toCreate.Count > 0)
        {
            context.ApplyCodeCommit(RedrawData.ToolingAll, DirtyFlag.TileAnimation, () =>
            {
                int nextId = tileAnimationSC.currentTileAnimationId + 1;
                foreach ((List<int> tileIds, int? duration) in toCreate)
                {
                    tileAnimationSC.tileAnimations.Add(new TileAnimation(context, new TileAnimationModel(nextId++, tileIds, duration)));
                }
                showTileAnimations = true;
            });
        }

        const int maxShown = 20;
        string skippedText = skipReasons.Count > 0
            ? $"\nSkipped {skipReasons.Count}:\n{string.Join("\n", skipReasons.Take(maxShown))}" +
              (skipReasons.Count > maxShown ? $"\n...and {skipReasons.Count - maxShown} more" : "")
            : "";
        Prompt.ShowMessage($"Imported {toCreate.Count} of {data.animations.Count} tile animation(s).{skippedText}");
    }
}
