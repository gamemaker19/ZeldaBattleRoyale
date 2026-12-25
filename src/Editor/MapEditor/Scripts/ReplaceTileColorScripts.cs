using Editor;
using Shared;
using System.Drawing;

namespace MapEditor;

public partial class State
{
    [Script("rtc", "Replace tile colors of selected tiles in all sections, clumps and animations (usage: rtc 010101,020202 030303,040404)", "Tiles")]
    public void ReplaceTileColors(string[] args)
    {
        Dictionary<int, Color> rgbToNewColor = [];
        foreach (string arg in args)
        {
            string[] pieces = arg.Split(',');
            if (pieces.Length != 2)
            {
                Prompt.ShowError($"Invalid color pair \"{arg}\". Usage: rtc 010101,020202 030303,040404");
                return;
            }

            try
            {
                Color oldColor = Helpers.HexStringToColor(pieces[0]);
                Color newColor = Helpers.HexStringToColor(pieces[1]);
                rgbToNewColor[oldColor.ToArgb()] = newColor;
            }
            catch (Exception e) when (e is ArgumentException or FormatException)
            {
                Prompt.ShowError($"Invalid color pair \"{arg}\": {e.Message}");
                return;
            }
        }

        if (rgbToNewColor.Count == 0)
        {
            Prompt.ShowError("Provide at least one color pair. Usage: rtc 010101,020202 030303,040404");
            return;
        }

        SectionsSC sectionsSC = lastSelectedSectionsSC;
        if (sectionsSC.selectedTileCoords.Count == 0)
        {
            Prompt.ShowError("Please select tiles to replace colors of.");
            return;
        }

        HashSet<int> selectedTileIds = [];
        foreach (MapSectionLayer layer in sectionsSC.selectedMapSection.layers)
        {
            if (!layer.isSelected) continue;
            foreach (GridCoords coords in sectionsSC.selectedTileCoords)
            {
                int tileId = layer.tileGrid[coords.i, coords.j];
                if (tileId != Tile.TransparentTileId) selectedTileIds.Add(tileId);
            }
        }

        int newTileCount = 0;
        int substitutionCount = 0;
        bool changedForeignKeyRefs = false;
        Dictionary<int, int> tileIdsToReplace = [];
        context.ApplyCodeCommit(new(RedrawFlag.Diffs, RedrawTarget.All), [], () =>
        {
            HashSet<DirtyFlag> dirtyFlags = [];
            foreach (int oldTileId in selectedTileIds)
            {
                Tile oldTile = tileset.GetTileById(oldTileId);
                Color[,] colors = tileset.GetColorsFromTileHash(oldTile.hash, true);
                bool changed = false;
                for (int y = 0; y < colors.GetLength(0); y++)
                {
                    for (int x = 0; x < colors.GetLength(1); x++)
                    {
                        Color color = colors[y, x];
                        if (color.A == 0) continue;
                        if (rgbToNewColor.TryGetValue(Color.FromArgb(color.R, color.G, color.B).ToArgb(), out Color newColor))
                        {
                            colors[y, x] = Color.FromArgb(color.A, newColor.R, newColor.G, newColor.B);
                            changed = true;
                        }
                    }
                }
                if (!changed) continue;

                string newHash = tileset.GetTileHashFromColors(colors);
                if (newHash == oldTile.hash) continue;

                Tile? newTile = tileset.GetFirstTileByHash(newHash);
                if (newTile == null)
                {
                    newTile = tilesetSC.AddNewTile(newHash);
                    tilesetSC.ChangeTile([new Tile
                    {
                        id = newTile.id,
                        hash = newHash,
                        hitboxMode = oldTile.hitboxMode,
                        tags = oldTile.tags,
                        tileAboveId = oldTile.tileAboveId,
                        tileAboveIdIsSame = oldTile.tileAboveIdIsSame,
                        zIndexMaskColor = oldTile.zIndexMaskColor,
                    }]);
                    newTileCount++;
                    dirtyFlags.Add(DirtyFlag.Tile);
                }

                if (newTile.id != oldTileId) tileIdsToReplace[oldTileId] = newTile.id;
            }

            if (tileIdsToReplace.Count == 0) return new ExtraCommitData(null, dirtyFlags);

            // Single pass with the full mapping so chains (A->B, B->C) don't cascade A into C
            foreach ((MapSection mapSection, SectionsSC _) in GetAllSectionsWithSectionsSC())
            {
                foreach (MapSectionLayer layer in mapSection.layers)
                {
                    List<TileInstance> changes = [];
                    for (int i = 0; i < layer.tileGrid.GetLength(0); i++)
                    {
                        for (int j = 0; j < layer.tileGrid.GetLength(1); j++)
                        {
                            if (tileIdsToReplace.TryGetValue(layer.tileGrid[i, j], out int newTileId))
                            {
                                changes.Add(new TileInstance(i, j, newTileId));
                            }
                        }
                    }
                    if (changes.Count == 0) continue;

                    layer.ChangeTileGrid(changes);
                    substitutionCount += changes.Count;
                    if (!mapSection.isDirty) mapSection.isDirty = true;
                }
            }

            HashSet<DirtyFlag> replaceRefDirtyFlags = tileset.ReplaceTileForeignKeyRefs(tileIdsToReplace, this);
            changedForeignKeyRefs = replaceRefDirtyFlags.Count > 0;
            dirtyFlags.UnionWith(replaceRefDirtyFlags);
            return new ExtraCommitData(null, dirtyFlags);
        });

        // IMPROVE make foreign key ref changes undoable (tile clump ids are a raw array) instead of nuking undo
        if (changedForeignKeyRefs)
        {
            undoManager?.Nuke();
        }

        string foreignKeyMessage = changedForeignKeyRefs ? " ATTENTION: tile id references in other data models (clumps, animations, etc) changed. Undo history has been cleared." : "";
        Prompt.ShowMessage($"Recolored {tileIdsToReplace.Count} of {selectedTileIds.Count} selected tiles ({newTileCount} new). Replaced {substitutionCount} cells across all sections.{foreignKeyMessage}");
    }
}
