using Editor;
using Shared;
using System.Drawing;

namespace MapEditor;

public partial class State
{
    // ===================== TUNABLES =====================
    // Max average per-channel color difference (0-255) between a map tile and an animation frame for it to count as a match.
    // 0 = exact match only. Raise if tiles that should match are skipped; lower if wrong tiles get turned into animations.
    // A script arg overrides this for one run, e.g. "ata 30".
    const float AtaMaxAvgColorDiff = 1;
    // ====================================================

    // Selected scratch tiles define the pool of tile animations. Each non-animated tile in the current map section is replaced with
    // the closest-matching frame from that pool, if within the max color diff.
    [Script("ata", "Assign closest tile animations from scratch selection", "Tiles")]
    public void AssignTileAnimationsFromScratchSelection(string[] args)
    {
        float maxAvgDiff = AtaMaxAvgColorDiff;
        if (args.Length >= 1 && !float.TryParse(args[0], out maxAvgDiff))
        {
            Prompt.ShowError($"Usage: ata [maxAvgColorDiff (0-255, default {AtaMaxAvgColorDiff})]");
            return;
        }

        if (scratchSectionsSC.selectedTileCoords.Count == 0)
        {
            Prompt.ShowError("No scratch section tiles selected.");
            return;
        }

        HashSet<int> poolAnimIds = [];
        foreach (GridCoords coords in scratchSectionsSC.selectedTileCoords)
        {
            int? animId = tileAnimationSC.GetTileAnimationId(scratchSectionsSC.GetTopTile(coords.i, coords.j));
            if (animId != null) poolAnimIds.Add(animId.Value);
        }

        List<(int tileId, Color[,] colors)> poolFrames = [];
        foreach (TileAnimation tileAnim in tileAnimationSC.tileAnimations)
        {
            if (!poolAnimIds.Contains(tileAnim.id)) continue;
            foreach (int tileId in tileAnim.tileIds)
            {
                poolFrames.Add((tileId, tileset.GetColorsFromTileHash(tileset.GetTileById(tileId).hash, false)));
            }
        }

        if (poolFrames.Count == 0)
        {
            Prompt.ShowError("None of the selected scratch tiles are part of a tile animation.");
            return;
        }

        MapSection mapSection = mapSectionsSC.selectedMapSection;
        Dictionary<int, int?> tileIdToBestFrameId = [];
        Dictionary<MapSectionLayer, List<TileInstance>> changes = [];
        int changedCount = 0;
        int noMatchCount = 0;

        foreach (MapSectionLayer layer in mapSection.layers)
        {
            List<TileInstance> layerChanges = [];
            for (int i = 0; i < layer.tileGrid.GetLength(0); i++)
            {
                for (int j = 0; j < layer.tileGrid.GetLength(1); j++)
                {
                    int tileId = layer.tileGrid[i, j];
                    if (tileId == Tile.TransparentTileId) continue;

                    if (!tileIdToBestFrameId.TryGetValue(tileId, out int? bestFrameId))
                    {
                        bestFrameId = FindClosestAnimFrame(tileset.GetTileById(tileId), poolFrames, maxAvgDiff);
                        tileIdToBestFrameId[tileId] = bestFrameId;
                    }

                    if (bestFrameId == null)
                    {
                        noMatchCount++;
                        continue;
                    }
                    if (bestFrameId.Value == tileId) continue;

                    layerChanges.Add(new TileInstance(i, j, bestFrameId.Value));
                    changedCount++;
                }
            }
            if (layerChanges.Count > 0) changes[layer] = layerChanges;
        }

        if (changes.Count > 0)
        {
            context.ApplyCodeCommit(new(RedrawFlag.All, mapSectionsSC.redrawTarget), mapSectionsSC.defaultDirtyFlag, () =>
            {
                foreach ((MapSectionLayer layer, List<TileInstance> layerChanges) in changes)
                {
                    layer.ChangeTileGrid(layerChanges);
                }
            });
        }

        Prompt.ShowMessage($"Assigned tile animations to {changedCount} tile(s) using {poolAnimIds.Count} animation(s). {noMatchCount} non-animated tile(s) had no match within threshold {maxAvgDiff}.");
    }

    // Returns null for tiles that are already animated or have no frame within the threshold
    int? FindClosestAnimFrame(Tile tile, List<(int tileId, Color[,] colors)> poolFrames, float maxAvgDiff)
    {
        if (tileAnimationSC.GetTileAnimationId(tile) != null) return null;

        Color[,] tileColors = tileset.GetColorsFromTileHash(tile.hash, false);
        int? bestFrameId = null;
        float bestDiff = float.MaxValue;
        foreach ((int frameTileId, Color[,] frameColors) in poolFrames)
        {
            float diff = GetAvgColorDiff(tileColors, frameColors);
            if (diff < bestDiff)
            {
                bestDiff = diff;
                bestFrameId = frameTileId;
            }
        }

        return bestDiff <= maxAvgDiff ? bestFrameId : null;
    }

    // Average per-channel absolute difference (0-255). Transparent pixels compare by alpha only, since their RGB is meaningless.
    static float GetAvgColorDiff(Color[,] a, Color[,] b)
    {
        long total = 0;
        int w = a.GetLength(0);
        int h = a.GetLength(1);
        for (int x = 0; x < w; x++)
        {
            for (int y = 0; y < h; y++)
            {
                Color ca = a[x, y];
                Color cb = b[x, y];
                if (ca.A == 0 || cb.A == 0)
                {
                    total += Math.Abs(ca.A - cb.A) * 4;
                    continue;
                }
                total += Math.Abs(ca.R - cb.R) + Math.Abs(ca.G - cb.G) + Math.Abs(ca.B - cb.B) + Math.Abs(ca.A - cb.A);
            }
        }
        return total / (float)(w * h * 4);
    }
}
