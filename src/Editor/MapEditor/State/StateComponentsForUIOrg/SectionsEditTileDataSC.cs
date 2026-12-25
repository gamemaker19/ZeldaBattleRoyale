using Editor;
using Shared;
using System.Drawing;
using System.Text.RegularExpressions;
using System.Windows.Input;

namespace MapEditor;

// Contains state component code related to the "Edit Tiles" editor mode, focused on hotkeys that manipulate tile/tileset-related data
public partial class SectionsSC
{
    public void AddEditTileDataModeHotkeys(HotkeyManager hotkeyManager)
    {
        hotkeyManager.AddHotkeys([
            new HotkeyConfig(Key.S, () => ChangeSelectedTileHitboxCommit(TileHitboxMode.FullTile)),
            new HotkeyConfig(Key.D, () => ChangeSelectedTileHitboxCommit(TileHitboxMode.None)),
            new HotkeyConfig(Key.A, () => ChangeSelectedTileAboveIdIsSameCommit(true, null)),
            new HotkeyConfig(Key.Z, () => ChangeSelectedTileAboveIdIsSameCommit(false, null)),
            new HotkeyConfig(Key.OemPlus, () => AddTileVariationCommit()),
            new HotkeyConfig(Key.G, () => state.tileAnimationSC.AddTileAnimationCommit()),
            new HotkeyConfig(Key.T, () => state.tileClumpSC.AddTileClumpCommit()),
            new HotkeyConfig(Key.R, () => ChangeSelectedDropTilesCommit(true)),
            new HotkeyConfig(Key.F, () => ChangeSelectedDropTilesCommit(false)),
            new HotkeyConfig(Key.Q, () => AppendLastTileTagsCommit()),
            new HotkeyConfig(Key.W, () => ClearSelectedTileTagsCommit()),

            new HotkeyConfig(Key.NumPad7, () => NumpadDirCommit(-1, -1)),
            new HotkeyConfig(Key.NumPad8, () => NumpadDirCommit(0, -1)),
            new HotkeyConfig(Key.NumPad9, () => NumpadDirCommit(1, -1)),
            new HotkeyConfig(Key.NumPad4, () => NumpadDirCommit(-1, 0)),
            new HotkeyConfig(Key.NumPad6, () => NumpadDirCommit(1, 0)),
            new HotkeyConfig(Key.NumPad1, () => NumpadDirCommit(-1, 1)),
            new HotkeyConfig(Key.NumPad2, () => NumpadDirCommit(0, 1)),
            new HotkeyConfig(Key.NumPad3, () => NumpadDirCommit(1, 1)),
        ], MapEditorMode.EditTileData);
    }

    public void ChangeSelectedDropTilesCommit(bool addDropTiles)
    {
        if (selectedTileCoords.Count < 1)
        {
            Prompt.ShowError("Select 1 or more tiles");
            return;
        }

        DropData currentDropData = selectedMapSection.dropData.Normalized();
        HashSet<int> dropTileCoordHashes = new(currentDropData.dropTileCoordHashes);
        HashSet<int> fluteDropTileCoordHashes = new(currentDropData.fluteDropTileCoordHashes);
        bool changed = false;

        // Adding makes the tiles regular drop tiles, and removing clears both kinds, keeping the regular and flute-only sets disjoint
        foreach (GridCoords selectedTileCoord in selectedTileCoords)
        {
            if (!InBounds(selectedTileCoord))
            {
                continue;
            }

            int coordHash = selectedTileCoord.GetHashCode();
            changed = fluteDropTileCoordHashes.Remove(coordHash) || changed;
            changed = addDropTiles
                ? dropTileCoordHashes.Add(coordHash) || changed
                : dropTileCoordHashes.Remove(coordHash) || changed;
        }

        if (!changed)
        {
            return;
        }

        context.ApplyCodeCommit(RedrawData.ToolingAll, defaultDirtyFlag, () =>
        {
            selectedMapSection.dropData = currentDropData with
            {
                dropTileCoordHashes = dropTileCoordHashes,
                fluteDropTileCoordHashes = fluteDropTileCoordHashes
            };
            state.showDropTiles = true;
        });
    }

    public List<Tile> GetSelectedClonedTiles()
    {
        List<Tile> selectedTiles = [];
        foreach (GridCoords selectedTileCoord in selectedTileCoords)
        {
            int selectedTileId = GetTopTileId(selectedTileCoord.i, selectedTileCoord.j);
            if (selectedTileId == Tile.TransparentTileId) continue;
            Tile selectedTile = state.tileset.GetClonedTileById(selectedTileId);
            selectedTiles.Add(selectedTile);
        }

        return selectedTiles;
    }

    public void ChangeSelectedTileHitboxCommit(TileHitboxMode newHitbox)
    {
        List<Tile> selectedClonedTiles = GetSelectedClonedTiles();
        if (selectedClonedTiles.Count == 0)
        {
            Prompt.ShowError("No tiles selected.");
            return;
        }
        context.ApplyCodeCommit(RedrawData.ToolingAll, DirtyFlag.Tile, () =>
        {
            List<Tile> newTile = [];
            foreach (Tile selectedTile in selectedClonedTiles)
            {
                if (selectedTile.hitboxMode != newHitbox)
                {
                    selectedTile.hitboxMode = newHitbox;
                    newTile.Add(selectedTile);
                }
            }
            if (state.tilesetSC.ChangeTile(newTile))
            {
                state.showTileHitboxes = true;
            }
        });
    }

    void NumpadDirCommit(int dx, int dy)
    {
        if (state.editTileDataNumpadMode == EditTileDataNumpadMode.Ledge)
        {
            ChangeSelectedTileDirTagCommit("ledge", dx, dy);
        }
        else if (state.editTileDataNumpadMode == EditTileDataNumpadMode.Slope)
        {
            ChangeSelectedTileDirTagCommit("slope", dx, dy);
        }
        else
        {
            TileHitboxMode? hitboxMode = (dx, dy) switch
            {
                (-1, -1) => TileHitboxMode.DiagTopLeft,
                (1, -1) => TileHitboxMode.DiagTopRight,
                (-1, 1) => TileHitboxMode.DiagBotLeft,
                (1, 1) => TileHitboxMode.DiagBotRight,
                _ => null,
            };
            if (hitboxMode != null) ChangeSelectedTileHitboxCommit(hitboxMode.Value);
        }
    }

    // Replaces any existing directional tags of the same kind with the one for this direction
    public void ChangeSelectedTileDirTagCommit(string tagPrefix, int dx, int dy)
    {
        List<Tile> selectedClonedTiles = GetSelectedClonedTiles();
        if (selectedClonedTiles.Count == 0)
        {
            Prompt.ShowError("No tiles selected.");
            return;
        }

        string newTag = dirTileTags.First(dirTag => dirTag.tag.StartsWith(tagPrefix) && dirTag.dx == dx && dirTag.dy == dy).tag;
        HashSet<string> tagsToReplace = dirTileTags.Where(dirTag => dirTag.tag.StartsWith(tagPrefix)).Select(dirTag => dirTag.tag).ToHashSet();

        context.ApplyCodeCommit(RedrawData.ToolingAll, DirtyFlag.Tile, () =>
        {
            List<Tile> newTiles = [];
            foreach (Tile selectedTile in selectedClonedTiles)
            {
                List<string> tags = Tile.ParseTagsCsv(selectedTile.tags).Where(tag => !tagsToReplace.Contains(tag)).ToList();
                tags.Add(newTag);
                string newTags = string.Join(",", tags);
                if (selectedTile.tags != newTags)
                {
                    selectedTile.tags = newTags;
                    newTiles.Add(selectedTile);
                }
            }
            if (state.tilesetSC.ChangeTile(newTiles))
            {
                state.selectedCellSC.RefreshSelectedTileDisplay();
            }
        });
    }

    // The last non-empty tags typed into the selected tile's Tags box, which the append hotkey prefers over the clipboard
    static string[] lastSetTileTags = [];

    public static void RememberLastSetTileTags(string? tags)
    {
        string[] parsedTags = Tile.ParseTagsCsv(tags);
        if (parsedTags.Length > 0) lastSetTileTags = parsedTags;
    }

    public void AppendLastTileTagsCommit()
    {
        string[] tagsToAppend = lastSetTileTags;
        if (tagsToAppend.Length == 0)
        {
            tagsToAppend = System.Windows.Clipboard.ContainsText() ? Tile.ParseTagsCsv(System.Windows.Clipboard.GetText()) : [];
            if (tagsToAppend.Length == 0)
            {
                Prompt.ShowError("No tile tag set yet and clipboard does not contain a tile tag.");
                return;
            }
            List<string> invalidTags = TileTags.GetInvalidTags(string.Join(",", tagsToAppend));
            if (invalidTags.Count > 0)
            {
                Prompt.ShowError($"Invalid tile tag(s) in clipboard: {string.Join(", ", invalidTags)}\n\nAllowed tags:\n{TileTags.displayTileTags}");
                return;
            }
        }
        TransformSelectedTileTagsCommit(tags =>
        {
            List<string> tagList = Tile.ParseTagsCsv(tags).ToList();
            tagList.AddRange(tagsToAppend.Where(tag => !tagList.Contains(tag)).Distinct());
            return string.Join(",", tagList);
        });
    }

    public void ClearSelectedTileTagsCommit()
    {
        TransformSelectedTileTagsCommit(_ => "");
    }

    void TransformSelectedTileTagsCommit(Func<string?, string> getNewTags)
    {
        List<Tile> selectedClonedTiles = GetSelectedClonedTiles();
        if (selectedClonedTiles.Count == 0)
        {
            Prompt.ShowError("No tiles selected.");
            return;
        }
        context.ApplyCodeCommit(RedrawData.ToolingAll, DirtyFlag.Tile, () =>
        {
            List<Tile> newTiles = [];
            foreach (Tile selectedTile in selectedClonedTiles)
            {
                string newTags = getNewTags(selectedTile.tags);
                if ((selectedTile.tags ?? "") != newTags)
                {
                    selectedTile.tags = newTags;
                    newTiles.Add(selectedTile);
                }
            }
            if (state.tilesetSC.ChangeTile(newTiles))
            {
                state.selectedCellSC.RefreshSelectedTileDisplay();
            }
        });
    }

    public void ChangeSelectedTileTagsCommit(string newTag, Action additionalAction)
    {
        List<Tile> selectedClonedTiles = GetSelectedClonedTiles();
        if (selectedClonedTiles.Count == 0)
        {
            Prompt.ShowError("No tiles selected.");
            return;
        }
        context.ApplyCodeCommit(RedrawData.ToolingAll, DirtyFlag.Tile, () =>
        {
            List<Tile> newTiles = [];
            foreach (Tile selectedTile in selectedClonedTiles)
            {
                if (selectedTile.tags != newTag)
                {
                    selectedTile.tags = newTag;
                    newTiles.Add(selectedTile);
                }
            }
            if (state.tilesetSC.ChangeTile(newTiles))
            {
                additionalAction.Invoke();
            }
        });
    }

    public void ChangeColorMaskCommit(string colorMask, Action additionalAction)
    {
        List<Tile> selectedClonedTiles = GetSelectedClonedTiles();
        if (selectedClonedTiles.Count == 0)
        {
            Prompt.ShowError("No tiles selected.");
            return;
        }
        else if (colorMask.IsSet() && !Regex.IsMatch(colorMask, "^#?[A-Fa-f0-9]{6}$"))
        {
            Prompt.ShowError("Must be a valid hex color.", "Validation Error");
            return;
        }

        context.ApplyCodeCommit(RedrawData.ToolingAll, DirtyFlag.Tile, () =>
        {
            List<Tile> newTiles = [];
            foreach (Tile selectedTile in selectedClonedTiles)
            {
                if (selectedTile.zIndexMaskColor != colorMask)
                {
                    selectedTile.zIndexMaskColor = colorMask;
                    if (colorMask.IsSet())
                    {
                        selectedTile.tileAboveId = null;
                        selectedTile.tileAboveIdIsSame = false;
                    }
                    newTiles.Add(selectedTile);
                }
            }
            if (state.tilesetSC.ChangeTile(newTiles))
            {
                additionalAction.Invoke();
                state.showTileZIndices = true;
            }
        });
    }

    public void ChangeSelectedTileAboveIdCommit(int? tileAboveId, Action additionalAction)
    {
        List<Tile> selectedClonedTiles = GetSelectedClonedTiles();
        if (selectedClonedTiles.Count == 0)
        {
            Prompt.ShowError("No tiles selected.");
            return;
        }
        else if (tileAboveId != null && !tileset.idToTile.ContainsKey(tileAboveId.Value))
        {
            Prompt.ShowError($"Tile ID \"{tileAboveId}\" does not exist.", "Validation error");
            return;
        }
        else if (tileAboveId == Tile.TransparentTileId)
        {
            Prompt.ShowError("Cannot set tile above to the empty (transparent) tile.", "Validation error");
            return;
        }

        context.ApplyCodeCommit(RedrawData.ToolingAll, DirtyFlag.Tile, () =>
        {
            List<Tile> newTiles = [];
            foreach (Tile selectedTile in selectedClonedTiles)
            {
                if (selectedTile.tileAboveId != tileAboveId)
                {
                    selectedTile.tileAboveId = tileAboveId;
                    if (tileAboveId != null)
                    {
                        selectedTile.zIndexMaskColor = null;
                        selectedTile.tileAboveIdIsSame = false;
                    }
                    newTiles.Add(selectedTile);
                }
            }
            if (state.tilesetSC.ChangeTile(newTiles))
            {
                additionalAction.Invoke();
                state.showTileZIndices = true;
            }
        });
    }

    public void ChangeSelectedTileAboveIdIsSameCommit(bool tileAboveIdIsSame, Action? additionalAction)
    {
        List<Tile> selectedClonedTiles = GetSelectedClonedTiles();
        if (selectedClonedTiles.Count == 0)
        {
            Prompt.ShowError("No tiles selected.");
            return;
        }

        context.ApplyCodeCommit(RedrawData.ToolingAll, DirtyFlag.Tile, () =>
        {
            List<Tile> newTiles = [];
            foreach (Tile selectedTile in selectedClonedTiles)
            {
                if (selectedTile.tileAboveIdIsSame != tileAboveIdIsSame)
                {
                    selectedTile.tileAboveIdIsSame = tileAboveIdIsSame;
                    if (tileAboveIdIsSame)
                    {
                        selectedTile.zIndexMaskColor = null;
                        selectedTile.tileAboveId = null;
                    }
                    newTiles.Add(selectedTile);
                }
            }
            if (state.tilesetSC.ChangeTile(newTiles))
            {
                additionalAction?.Invoke();
                state.showTileZIndices = true;
            }
        });
    }

    public void AddTileVariationCommit()
    {
        if (selectedTileCoords.Count < 1)
        {
            Prompt.ShowError("Select 1 or more tiles");
            return;
        }
        MapSectionLayer? selectedLayer = GetSelectedLayer();
        if (selectedLayer == null)
        {
            Prompt.ShowError("Multiple layers selected. Select one layer only.");
            return;
        }

        foreach (GridCoords tc in selectedTileCoords)
        {
            Tile tile = tileset.GetTileById(selectedLayer.tileGrid[tc.i, tc.j]);
            if (tile.id == Tile.TransparentTileId)
            {
                Prompt.ShowError("Please select non-transparent tiles");
                return;
            }
        }

        context.ApplyCodeCommit(new(RedrawFlag.Diffs, RedrawTarget.All), [DirtyFlag.Map, DirtyFlag.Scratch, DirtyFlag.Tile], () =>
        {
            // Only clone each unique selected hash once, because the use case of this is the user just quickly
            // grabbing a clump that could have dups but they don't want each one to be a new cloned tile
            Dictionary<string, Tile> hashToNewTile = [];
            List<TileInstance> newTileInstances = [];
            foreach (GridCoords tc in selectedTileCoords)
            {
                Tile tile = tileset.GetTileById(selectedLayer.tileGrid[tc.i, tc.j]);
                if (!hashToNewTile.TryGetValue(tile.hash, out Tile? newTile))
                {
                    newTile = tilesetSC.AddNewTile(tile.hash);
                    hashToNewTile[tile.hash] = newTile;
                }
                newTileInstances.Add(new TileInstance(tc.i, tc.j, newTile.id));
            }

            selectedLayer.ChangeTileGrid(newTileInstances, true);

            Prompt.ShowMessage("Added " + hashToNewTile.Count + " tile variations");
        });
    }

    static readonly (string tag, int dx, int dy)[] dirTileTags =
    [
        (TileTag.LedgeLeft, -1, 0), (TileTag.LedgeRight, 1, 0), (TileTag.LedgeUp, 0, -1), (TileTag.LedgeDown, 0, 1),
        (TileTag.LedgeUpLeft, -1, -1), (TileTag.LedgeUpRight, 1, -1), (TileTag.LedgeDownLeft, -1, 1), (TileTag.LedgeDownRight, 1, 1),
        (TileTag.SlopeLeft, -1, 0), (TileTag.SlopeRight, 1, 0), (TileTag.SlopeUp, 0, -1), (TileTag.SlopeDown, 0, 1),
        (TileTag.SlopeUpLeft, -1, -1), (TileTag.SlopeUpRight, 1, -1), (TileTag.SlopeDownLeft, -1, 1), (TileTag.SlopeDownRight, 1, 1),
    ];

    static readonly string[] slopeTileTags = dirTileTags.Where(dirTag => dirTag.tag.StartsWith("slope")).Select(dirTag => dirTag.tag).ToArray();

    void DrawTileTagDirArrow(Drawer drawer, Tile tile, int x1, int y1)
    {
        string[] tags = Tile.ParseTagsCsv(tile.tags);
        foreach ((string tag, int dx, int dy) in dirTileTags)
        {
            if (!tags.Contains(tag)) continue;

            float len = MathF.Sqrt((dx * dx) + (dy * dy));
            float ux = dx / len;
            float uy = dy / len;
            float cx = x1 + (TS / 2f);
            float cy = y1 + (TS / 2f);
            float halfShaft = TS * 0.35f;
            float headLen = TS * 0.3f;
            float thickness = 2f / zoom;
            float endX = cx + (ux * halfShaft);
            float endY = cy + (uy * halfShaft);

            drawer.DrawLine(cx - (ux * halfShaft), cy - (uy * halfShaft), endX, endY, Color.White, thickness);
            foreach (float angle in (float[])[MathF.PI * 0.75f, -MathF.PI * 0.75f])
            {
                float headX = (ux * MathF.Cos(angle)) - (uy * MathF.Sin(angle));
                float headY = (ux * MathF.Sin(angle)) + (uy * MathF.Cos(angle));
                drawer.DrawLine(endX, endY, endX + (headX * headLen), endY + (headY * headLen), Color.White, thickness);
            }
            return;
        }
    }

    public bool DrawHighlightedTiles(Drawer drawer, HashSet<int> processedCoords)
    {
        if (!state.showTileHitboxes && !state.showTileZIndices && state.showTilesWithTagsText.Unset() && !state.showTileAnimations && !state.showTileClumps && !state.showDropTiles && !state.showSameTiles && state.showRarelyUsedTilesCount == 0)
        {
            return false;
        }

        int?[,] selectedTileGrid = GetSelectedTileIdGrids(true).GetTop();
        int?[,] otherSelectedTileGrid = otherSectionsSC!.GetSelectedTileIdGrids(true).GetTop();
        string[] tagsToHighlight = Tile.ParseTagsCsv(state.showTilesWithTagsText);

        List<MyRect> tileClumpRectsToDraw = [];
        List<MyRect> tileClumpSubsecsToDraw = [];
        List<MyRect> selTileClumpRectsToDraw = [];

        int rowCount = selectedMapSection.rowCount;
        int colCount = selectedMapSection.colCount;

        for (int i = 0; i < rowCount; i++)
        {
            int y1 = i * TS;
            int y2 = (i + 1) * TS;
            for (int j = 0; j < colCount; j++)
            {
                int x1 = j * TS;
                int x2 = (j + 1) * TS;

                if (!(x2 > scrollX && y2 > scrollY && x1 < scrollX + canvas.canvasWidth && y1 < scrollY + canvas.canvasHeight))
                {
                    continue;
                }

                if (processedCoords.Contains(GridCoords.GetHashCode(i, j)))
                {
                    continue;
                }

                processedCoords.Add(GridCoords.GetHashCode(i, j));

                MyRect rect = new MyRect(x1, y1, x2, y2);
                Tile tile = state.tileset.GetTileById(GetTopTileId(i, j));
                if (state.showTileHitboxes && tile.hitboxMode != TileHitboxMode.None)
                {
                    TileShapeToDraw? shape = tile.GetHitboxShapeToDraw(i, j, tileset);
                    if (shape?.rect != null)
                    {
                        drawer.DrawRect(shape.rect.Value, Color.Blue, null, 0, 0.5f, offX: -0.5f, offY: -0.5f);
                    }
                    else if (shape?.shape != null)
                    {
                        drawer.DrawPolygon(shape.shape, true, Color.Blue, null, alpha: 0.5f, offX: -0.5f, offY: -0.5f);
                    }
                }

                if (state.showTileZIndices)
                {
                    if (!string.IsNullOrEmpty(tile.zIndexMaskColor) || tile.tileAboveId.HasValue || tile.tileAboveIdIsSame)
                    {
                        drawer.DrawRect(rect, Color.Yellow, null, 0, 0.5f, offX: -0.5f, offY: -0.5f);
                    }
                }

                if (state.showTileAnimations)
                {
                    if (state.tileAnimationSC.GetTileAnimationId(tile) != null)
                    {
                        drawer.DrawRect(rect, Color.Pink, null, 0, 0.5f, offX: -0.5f, offY: -0.5f);
                    }
                }

                if (state.showTileClumps)
                {
                    HashSet<TileClump>? clumps = state.tileClumpSC.GetPotentialTileClumps(tile);
                    if (clumps != null)
                    {
                        foreach (TileClump clump in clumps)
                        {
                            if (clump.CheckIfClumpMatches((i, j) => GetTopTileId(i, j), selectedMapSection.rowCount, selectedMapSection.colCount, i, j))
                            {
                                MyRect clumpRect = MyRect.CreateWH(j * TS, i * TS, clump.cols * TS, clump.rows * TS);
                                if (clump == state.tileClumpSC.selectedTileClump)
                                {
                                    selTileClumpRectsToDraw.Add(clumpRect);
                                }
                                else
                                {
                                    tileClumpRectsToDraw.Add(clumpRect);
                                }

                                foreach (TileClumpSubsection subsection in clump.subsections)
                                {
                                    foreach (GridCoords cell in subsection.cells)
                                    {
                                        tileClumpSubsecsToDraw.Add(cell.AddIJ(i, j).GetRect(TS));
                                    }
                                }

                                break;
                            }
                        }
                    }
                }

                if (state.showDropTiles)
                {
                    int dropCoordHash = GridCoords.GetHashCode(i, j);
                    if (selectedMapSection.dropData.dropTileCoordHashes.Contains(dropCoordHash))
                    {
                        drawer.DrawRect(rect, Color.Cyan, null, 0, 0.45f, offX: -0.5f, offY: -0.5f);
                    }
                    else if (selectedMapSection.dropData.fluteDropTileCoordHashes.Contains(dropCoordHash))
                    {
                        drawer.DrawRect(rect, Color.MediumPurple, null, 0, 0.45f, offX: -0.5f, offY: -0.5f);
                    }
                }

                if (tagsToHighlight.Length > 0 && tile.ContainsAnyTag(tagsToHighlight))
                {
                    Color tagColor = tile.ContainsAnyTag(slopeTileTags) ? Color.HotPink : Color.Red;
                    drawer.DrawRect(rect, tagColor, null, 0, 0.5f, offX: -0.5f, offY: -0.5f);
                    DrawTileTagDirArrow(drawer, tile, x1, y1);
                }

                if (state.showSameTiles)
                {
                    if (selectedTileGrid.Any(tileId => tileId == tile.id) || otherSelectedTileGrid.Any(tileId => tileId == tile.id))
                    {
                        drawer.DrawRect(rect, Color.GreenYellow, null, 0, 0.5f, offX: -0.5f, offY: -0.5f);
                    }
                }

                if (state.showRarelyUsedTilesCount > 0 && tile.id > 0 && state.tileToCountForSrScript[tile] <= state.showRarelyUsedTilesCount)
                {
                    drawer.DrawRect(rect, Color.Magenta, null, 0, 0.5f, offX: -0.5f, offY: -0.5f);
                    drawer.DrawText(state.tileToCountForSrScript[tile].ToString(), j * TS, (i * TS) + (TS), Color.Black, null, 12);
                }
            }
        }

        // Draw here to fix a bug where z-index isn't consistent with other highlighted tile colors
        drawer.DrawRects(tileClumpRectsToDraw, Color.Salmon, null, 0, 0.5f, offX: -0.5f, offY: -0.5f);
        drawer.DrawRects(selTileClumpRectsToDraw, Color.Lime, null, 0, 0.5f, offX: -0.5f, offY: -0.5f);
        drawer.DrawRects(tileClumpSubsecsToDraw, Color.Red, null, 0, 0.25f, offX: -0.5f, offY: -0.5f);

        return true;
    }
}
