using Editor;
using Shared;
using System.Collections.Concurrent;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Windows;
using System.Windows.Input;

namespace MapEditor;

// Contains state component code related to the "Paint Tiles" editor mode.
// The tile paint mode is focused on painting (placing, erasing, moving, floodfill, etc) of tiles. It's a more "artistic" mode meant to craft game worlds visually.
public partial class SectionsSC
{
    static SelectedTileIdGrids? lastSelectedTileIdGridForClipboard;
    public static void ClearClipboard() => lastSelectedTileIdGridForClipboard = null;

    public void AddPaintTileModeHotkeys(HotkeyManager hotkeyManager)
    {
        hotkeyManager.AddHotkeys([
            new HotkeyConfig(Key.C, () => ToggleTilePlaceMode(false)),
            new HotkeyConfig(Key.X, () => ToggleTilePlaceMode(true)),
            new HotkeyConfig(Key.D, () => EraseSelectedTilesCommit(false)),
            new HotkeyConfig(Key.F, () => ChangeToEraseTool()),
            new HotkeyConfig(Key.G, () => ChangeToFillTool()),
            new HotkeyConfig(Key.R, () => state.toggleResizeTiles = !state.toggleResizeTiles),
            new HotkeyConfig(Key.A, () => state.toggleAdditiveSelect = !state.toggleAdditiveSelect),
            new HotkeyConfig(Key.Escape, ChangeToDefaultToolIfNotAlready),
            new HotkeyConfig(Key.C, HotkeyModifier.Control, () => CopyTiles()),
            new HotkeyConfig(Key.X, HotkeyModifier.Control, () => CutTiles()),
            new HotkeyConfig(Key.V, HotkeyModifier.Control, () => PasteTilesCommit()),
            new HotkeyConfig(Key.V, HotkeyModifier.Shift, () => PasteAndMergeTiles(false)),
            new HotkeyConfig(Key.V, HotkeyModifier.ControlShift, () => PasteAndMergeTiles(true)),
            new HotkeyConfig(Key.Q, () => ChangeLayerIndexCommit(-1)),
            new HotkeyConfig(Key.E, () => ChangeLayerIndexCommit(1)),
            new HotkeyConfig(Key.Q, HotkeyModifier.Control, () => MoveSelectedTilesToLayerBelowCommit()),
            new HotkeyConfig(Key.E, HotkeyModifier.Control, () => MoveSelectedTilesToLayerAboveCommit()),
            new HotkeyConfig(Key.W, ToggleShowAllLayers),
            new HotkeyConfig(Key.L, ToggleUnselectedLayersDrawOrder),
            new HotkeyConfig(Key.H, () => FlipSelectionCommit(true)),
            new HotkeyConfig(Key.T, () => FlipSelectionCommit(false)),
            new HotkeyConfig(Key.NumPad7, () => SetPlaceToolAlignment(-1, -1)),
            new HotkeyConfig(Key.NumPad8, () => SetPlaceToolAlignment(-1, 0)),
            new HotkeyConfig(Key.NumPad9, () => SetPlaceToolAlignment(-1, 1)),
            new HotkeyConfig(Key.NumPad4, () => SetPlaceToolAlignment(0, -1)),
            new HotkeyConfig(Key.NumPad5, () => SetPlaceToolAlignment(0, 0)),
            new HotkeyConfig(Key.NumPad6, () => SetPlaceToolAlignment(0, 1)),
            new HotkeyConfig(Key.NumPad1, () => SetPlaceToolAlignment(1, -1)),
            new HotkeyConfig(Key.NumPad2, () => SetPlaceToolAlignment(1, 0)),
            new HotkeyConfig(Key.NumPad3, () => SetPlaceToolAlignment(1, 1)),
        ], MapEditorMode.PaintTile);
    }

    #region tile paint tools radio buttons
    public bool selectTileToolChecked
    {
        get => tool is SelectTool;
        set { if (value) ChangeToDefaultTool(); }
    }

    public bool placeTileToolChecked
    {
        get => tool is PlaceTileTool;
        set
        {
            if (!value) return;
            SelectedTileIdGrids tilesToPlace = state.lastSelectedSectionsSC.GetSelectedTileIdGrids(true);
            if (tilesToPlace.IsEmpty())
            {
                Prompt.ShowError("No tiles selected, or all selections were blank tiles. Please select at least one non-blank tile to place.");
                return;
            }
            ChangeToPlaceTool(tilesToPlace);
        }
    }

    public bool eraseTileToolChecked
    {
        get => tool is EraseTileTool;
        set { if (value) ChangeToEraseTool(); }
    }

    public bool fillTileToolChecked
    {
        get => tool is FillTileTool;
        set
        {
            if (!value) return;
            ChangeToFillTool();
        }
    }

    public void OnPaintToolRadioPropertyChangeds()
    {
        OnPropertyChanged(nameof(selectTileToolChecked));
        OnPropertyChanged(nameof(placeTileToolChecked));
        OnPropertyChanged(nameof(eraseTileToolChecked));
        OnPropertyChanged(nameof(fillTileToolChecked));
    }
    #endregion

    public void ToggleShowAllLayers()
    {
        context.ApplyCodeCommit(new(RedrawFlag.Container, redrawTarget), [], () =>
        {
            foreach (MapSectionLayer layer in selectedMapSection.layers)
            {
                layer.isSelected = true;
            }
        });
    }

    public void ToggleUnselectedLayersDrawOrder()
    {
        unselectedLayersBelowSelected = !unselectedLayersBelowSelected;
        Redraw(RedrawFlag.Container);
        Prompt.ShowMessage(unselectedLayersBelowSelected
            ? "Unselected layers now draw below the selected layer(s)."
            : "Unselected layers now draw in layer order (upper layers on top).", "Unselected Layers Draw Order");
    }

    public void ToggleTilePlaceMode(bool isMove)
    {
        if (tool is not PlaceTileTool)
        {
            SelectedTileIdGrids tilesToPlace = GetSelectedTileIdGrids(true);
            if (tilesToPlace.IsEmpty()) return;
            if (isMove)
            {
                EraseSelectedTilesCommit(true);
            }
            ChangeToPlaceTool(tilesToPlace);
        }
        else
        {
            ChangeToDefaultTool();
        }
    }

    public void ChangeToDefaultToolIfNotAlready()
    {
        if (tool is not SelectTool)
        {
            ChangeToDefaultTool();
        }
    }

    public void ChangeToPlaceTool(SelectedTileIdGrids tilesToPlace)
    {
        if (tilesToPlace.IsEmpty()) return;
        PlaceTileTool mapCanvasPlaceTileTool = new(CreatePreviewTilesDrawer(tilesToPlace), tilesToPlace);
        ChangeTool(mapCanvasPlaceTileTool);
    }

    public void ChangeToEraseTool()
    {
        ChangeTool(new EraseTileTool());
    }

    public void ChangeToFillTool()
    {
        // The fill tile may be selected in either canvas, since selecting in one clears the other's selection
        int?[,] selectedTileIds = state.lastSelectedSectionsSC.GetSelectedTileIdGrids(false).GetTop();
        if (selectedTileIds.Length == 0 || selectedTileIds.Any(id => id == null))
        {
            Prompt.ShowError("Select a tile or full rectangle of tiles to fill with first. Then click a tile to replace it and all connected tiles of the same type, tiling the selection as a repeating pattern.");
            return;
        }

        int[,] fillPattern = new int[selectedTileIds.GetLength(0), selectedTileIds.GetLength(1)];
        for (int i = 0; i < fillPattern.GetLength(0); i++)
        {
            for (int j = 0; j < fillPattern.GetLength(1); j++)
            {
                fillPattern[i, j] = selectedTileIds[i, j]!.Value;
            }
        }
        ChangeTool(new FillTileTool(fillPattern));
    }

    public void SetPlaceToolAlignment(int vertical, int horizontal)
    {
        if (tool is PlaceTileTool placeTileTool)
        {
            placeTileTool.SetAlignment(vertical, horizontal, canvas);
        }
    }

    // Fills the box spanning both placements (including the full brush at each end), overwriting everything in it.
    // The brush is tiled relative to the "from" placement so the pattern continues seamlessly from it.
    public void BoxPlaceTilesCommit(GridCoords from, GridCoords to, SelectedTileIdGrids tileIdsToPlace)
    {
        int rows = tileIdsToPlace.rows;
        int cols = tileIdsToPlace.cols;
        if (rows == 0 || cols == 0) return;

        int minI = Math.Min(from.i, to.i);
        int minJ = Math.Min(from.j, to.j);
        int boxRows = Math.Max(from.i, to.i) + rows - minI;
        int boxCols = Math.Max(from.j, to.j) + cols - minJ;

        Dictionary<int, int?[,]> layerToBoxTileIdGrid = [];
        foreach ((int layerIndex, int?[,] tileIdGrid) in tileIdsToPlace.layerToTileIdGrid)
        {
            int?[,] boxTileIdGrid = new int?[boxRows, boxCols];
            for (int i = 0; i < boxRows; i++)
            {
                for (int j = 0; j < boxCols; j++)
                {
                    int brushI = ((minI + i - from.i) % rows + rows) % rows;
                    int brushJ = ((minJ + j - from.j) % cols + cols) % cols;
                    boxTileIdGrid[i, j] = tileIdGrid[brushI, brushJ] ?? Tile.TransparentTileId;
                }
            }
            layerToBoxTileIdGrid[layerIndex] = boxTileIdGrid;
        }

        PlaceTilesCommit(minI, minJ, new SelectedTileIdGrids(layerToBoxTileIdGrid), false, placeTransparentTiles: true);
    }

    public void PlaceTilesCommit(int destI, int destJ, SelectedTileIdGrids tileIdsToPlace, bool selectPlaced, bool placeTransparentTiles = false)
    {
        if (tileIdsToPlace.IsEmpty()) return;

        context.ApplyCodeCommit(new(RedrawFlag.Diffs, redrawTarget), defaultDirtyFlag, () =>
        {
            Action? postSelectTilesAction = null;
            foreach ((int index, int?[,] tileIdGrid) in tileIdsToPlace.layerToTileIdGrid)
            {
                MapSectionLayer? layer = selectedMapSection.layers.SafeGet(index);

                // If we copied from a single layer and are pasting to a single layer, just paste to that layer
                if (tileIdsToPlace.singleLayer && selectedMapSection.GetSelectedLayer() != null)
                {
                    layer = selectedMapSection.GetSelectedLayer();
                }

                if (layer == null)
                {
                    // IMPROVE a more elegant way of handling this for usability
                    Prompt.ShowMessage($"Layer {index} does not exist on destination canvas. Not copying.");
                    continue;
                }

                List<GridCoords> gridCoordsToSelect = new List<GridCoords>();
                List<TileInstance> tileInstances = [];
                for (int i = 0; i < tileIdGrid.GetLength(0); i++)
                {
                    for (int j = 0; j < tileIdGrid.GetLength(1); j++)
                    {
                        var destCoords = new GridCoords(destI + i, destJ + j);
                        if (!InBounds(destCoords)) continue;

                        int? tileIdToPlace = tileIdGrid[i, j];
                        if (tileIdToPlace != null && (placeTransparentTiles || tileIdToPlace != Tile.TransparentTileId))
                        {
                            tileInstances.Add(new TileInstance(destCoords.i, destCoords.j, tileIdToPlace.Value));
                            gridCoordsToSelect.Add(destCoords);
                        }
                    }
                }
                if (tileInstances.Count == 0) continue;
                if (layer.ChangeTileGrid(tileInstances, selectPlaced) && selectPlaced)
                {
                    postSelectTilesAction = () =>
                    {
                        selectedTileCoords.Replace(gridCoordsToSelect);
                    };
                }
            }

            postSelectTilesAction?.Invoke();
        });
    }

    public void CutTiles()
    {
        TilePixelsExportHelper(true, true);
    }

    public void CopyTiles()
    {
        TilePixelsExportHelper(false, true);
    }

    public void TilePixelsExportHelper(bool cut, bool toClipboard)
    {
        if (selectedTileCoords.Count == 0) return;

        (int minI, int maxI, int minJ, int maxJ) = GetMinMaxSelectionIJs();

        Bitmap? tileClumpBitmap = GetAllLayersBitmap(minI, maxI, minJ, maxJ, Color.Transparent, selectedLayersOnly: !toClipboard, skipInvisibleTiles: !toClipboard);

        lastSelectedTileIdGridForClipboard = GetSelectedTileIdGrids(false);
        if (lastSelectedTileIdGridForClipboard.IsEmpty() || tileClumpBitmap == null)
        {
            lastSelectedTileIdGridForClipboard = null;
            Prompt.ShowError("All tiles selected were transparent");
            return;
        }

        if (toClipboard)
        {
            BitmapHelpers.SetBitmapToClipboard(tileClumpBitmap, magentaBgColor ? Color.Magenta : Color.White);
            if (cut) EraseSelectedTilesCommit(true);
        }
        else
        {
            FilePath savePath = PathConstants.debugFolderPath.AppendFile(Guid.NewGuid().ToString(), "png");
            BitmapHelpers.SaveBitmapToDisk(tileClumpBitmap, savePath);
            MessageBox.Show("Successfully saved to " + savePath.fullPath);
        }

        tileClumpBitmap.Dispose();
    }

    public void PasteTilesCommit()
    {
        using Bitmap? bitmap = BitmapHelpers.GetBitmapFromClipboard(out bool isCopiedFromThisProcess);
        if (bitmap == null)
        {
            Prompt.ShowError("No image detected in clipboard");
            return;
        }

        if (isCopiedFromThisProcess && lastSelectedTileIdGridForClipboard != null)
        {
            if (!ClearClipboardIfStale())
            {
                // FYI this DOES place transparent tiles unlike some of the other tile copy/paste options
                PlaceTilesCommit(selectedTileCoords[0].i, selectedTileCoords[0].j, lastSelectedTileIdGridForClipboard, true, true);
            }
        }
        else
        {
            TilePixelsImportHelper(bitmap);
        }
    }

    // Copied tile ids can be removed from the tileset after copying (undo, tile cleanup, etc)
    bool ClearClipboardIfStale()
    {
        if (lastSelectedTileIdGridForClipboard == null || !lastSelectedTileIdGridForClipboard.HasMissingTileIds(tileset)) return false;
        lastSelectedTileIdGridForClipboard = null;
        Prompt.ShowError("Copied tiles no longer exist in the tileset (removed since they were copied). Copy them again.");
        return true;
    }

    public void TilePixelsImportHelper(Bitmap bitmap)
    {
        if (selectedTileCoords.Count != 1)
        {
            Prompt.ShowError("Please select one cell where you will import an image.");
            return;
        }

        MapSectionLayer? selectedLayer = GetSelectedLayer();
        if (selectedLayer == null)
        {
            // IMPROVE reconsider generic wording. Also the wording could be tailored to specific scenarios
            // For example, in this case it could say "Multiple layers selected. Select one layer only that you want to paste the clipboard/file image to."
            Prompt.ShowError("Multiple layers selected. Select one layer only.");
            return;
        }

        int TS = tileset.TS;
        if (bitmap.Width % TS != 0 || bitmap.Height % TS != 0)
        {
            Prompt.ShowError("Image dimensions must be a multiple of " + TS);
            return;
        }

        if (bitmap.Width == 0 || bitmap.Height == 0)
        {
            Prompt.ShowError("Image has 0 width or height");
            return;
        }

        var lockedBitmap = new LockedBitmap(bitmap);
        lockedBitmap.LockBits();

        var importGridTileHashes = new string[bitmap.Height / TS, bitmap.Width / TS];

        for (int y = 0; y < bitmap.Height; y += TS)
        {
            for (int x = 0; x < bitmap.Width; x += TS)
            {
                string tileHash = tileset.GetTileHash(lockedBitmap, x, y);
                importGridTileHashes[y / TS, x / TS] = tileHash;
            }
        }

        int newTileCount = 0;
        (int minI, int minJ) = GetMinSelectionIJs();

        context.ApplyCodeCommit(new(RedrawFlag.Diffs, redrawTarget), [], () =>
        {
            HashSet<DirtyFlag> dirtyFlags = [defaultDirtyFlag];
            List<GridCoords> newSelectedTileCoords = [];
            ConcurrentDictionary<string, Tile?> cache = [];
            PaletteData paletteData = new PaletteData(state);

            for (int i = minI; i < minI + importGridTileHashes.GetLength(0); i++)
            {
                for (int j = minJ; j < minJ + importGridTileHashes.GetLength(1); j++)
                {
                    string newTileHash = importGridTileHashes[i - minI, j - minJ];
                    Tile? newTile = tileset.GetFirstTileByHash(newTileHash);
                    if (newTile == null)
                    {
                        newTile = tilesetSC.AddNewTile(newTileHash);
                        newTileCount++;
                        dirtyFlags.Add(DirtyFlag.Tile);
                    }

                    selectedLayer.ChangeTileGrid([new TileInstance(i, j, newTile.id)]);
                    newSelectedTileCoords.Add(new GridCoords(i, j));
                }
            }
            selectedTileCoords.Replace(newSelectedTileCoords);
            return new ExtraCommitData(null, dirtyFlags);
        });

        if (newTileCount > 0)
        {
            Prompt.ShowMessage("Imported " + newTileCount + " new tiles");
        }
    }

    public void ExportSectionAsImageFile()
    {
        Bitmap? sectionBitmap = GetAllLayersBitmap(0, selectedMapSection.rowCount - 1, 0, selectedMapSection.colCount - 1, Color.Transparent, true, skipInvisibleTiles: true);
        if (sectionBitmap == null) return;

        FilePath savePath = PathConstants.debugFolderPath.AppendFile(selectedMapSection.name.Replace('/', '_'), "png");
        BitmapHelpers.SaveBitmapToDisk(sectionBitmap, savePath);
        sectionBitmap.Dispose();
        Prompt.ShowMessage("Successfully saved to " + savePath.fullPath);
    }

    // All layers of a whole section as the game shows it, drawn bottom to top, with transparent areas left transparent
    public Bitmap? GetWholeSectionBitmap(MapSection mapSection)
    {
        return GetAllLayersBitmap(0, mapSection.rowCount - 1, 0, mapSection.colCount - 1, Color.Transparent, false, mapSection, skipInvisibleTiles: true);
    }

    // skipInvisibleTiles is for image exports, which should match the game, where invisible tiles export as transparent
    private Bitmap? GetAllLayersBitmap(int minI, int maxI, int minJ, int maxJ, Color transparentBgColor, bool selectedLayersOnly = false, MapSection? mapSection = null, bool skipInvisibleTiles = false)
    {
        Bitmap? bitmap = null;
        foreach (MapSectionLayer layer in (mapSection ?? selectedMapSection).layers)
        {
            if (selectedLayersOnly && !layer.isSelected) continue;
            if (bitmap == null)
            {
                bitmap = GetTileClumpBitmap(layer.tileGrid, minI, maxI, minJ, maxJ, transparentBgColor, skipInvisibleTiles);
                continue;
            }

            using Bitmap layerBitmap = GetTileClumpBitmap(layer.tileGrid, minI, maxI, minJ, maxJ, Color.Transparent, skipInvisibleTiles);
            using Graphics g = Graphics.FromImage(bitmap);
            g.CompositingMode = CompositingMode.SourceOver;
            g.DrawImage(layerBitmap, 0, 0);
        }
        return bitmap;
    }

    private Bitmap GetTileClumpBitmap(int[,] tileGrid, int minI, int maxI, int minJ, int maxJ, Color transparentColor, bool skipInvisibleTiles)
    {
        int TS = tileset.TS;
        Bitmap tileClumpBitmap = new Bitmap((maxJ - minJ + 1) * TS, (maxI - minI + 1) * TS);
        var lockBitmap = new LockedBitmap(tileClumpBitmap);
        lockBitmap.LockBits();

        for (int i = minI; i <= maxI; i++)
        {
            for (int j = minJ; j <= maxJ; j++)
            {
                Tile tile = tileset.GetTileById(tileGrid[i, j]);
                if (tile == null) continue;
                Color[,] pixels = skipInvisibleTiles && tile.HasTag(TileTag.Invisible) ?
                    tileset.GetColorsFromTileHash(tileset.GetTileById(Tile.TransparentTileId).hash, false) :
                    tileset.GetColorsFromTileHash(tile.hash, false);

                for (int y = 0; y < TS; y++)
                {
                    for (int x = 0; x < TS; x++)
                    {
                        int drawX = x + ((j - minJ) * TS);
                        int drawY = y + ((i - minI) * TS);

                        if (pixels[y, x].A == 0)
                        {
                            lockBitmap.SetPixel(drawX, drawY, transparentColor);
                        }
                        else
                        {
                            lockBitmap.SetPixel(drawX, drawY, pixels[y, x]);
                        }
                    }
                }
            }
        }

        lockBitmap.UnlockBits();
        return tileClumpBitmap;
    }

    private bool IsBitmapEntirelyTransparent(Bitmap bitmap, Color transparentBgColor)
    {
        var lockBitmap = new LockedBitmap(bitmap);
        lockBitmap.LockBits();
        for (int y = 0; y < 8; y++)
        {
            for (int x = 0; x < 8; x++)
            {
                if (lockBitmap.GetPixel(x, y) != transparentBgColor)
                {
                    lockBitmap.UnlockBits();
                    return false;
                }
            }
        }
        lockBitmap.UnlockBits();
        return true;
    }

    // IMPROVE port this for use with external clipboard image? If not, at least show error if trying to do so
    // allSections=false only replaces within the current section's selected layer, leaving other layers, sections and clump/animation refs untouched
    public void PasteAndMergeTiles(bool allSections)
    {
        if (selectedTileCoords.Count != 1)
        {
            Prompt.ShowError("Please select one cell where you will paste and merge tiles.");
            return;
        }

        if (lastSelectedTileIdGridForClipboard == null)
        {
            Prompt.ShowError("Nothing in clipboard.");
            return;
        }

        if (ClearClipboardIfStale()) return;

        MapSectionLayer? selectedLayer = GetSelectedLayer();
        if (selectedLayer == null)
        {
            Prompt.ShowError("Multiple layers selected. Select one layer only.");
            return;
        }

        if (lastSelectedTileIdGridForClipboard.layerToTileIdGrid.Count > 1)
        {
            Prompt.ShowError("Selection consists of multiple layers of tiles. This feature will only work with one layer of tile selections.");
            return;
        }

        int?[,] tileIdGrid = lastSelectedTileIdGridForClipboard.layerToTileIdGrid.First().Value;

        (int minI, int minJ) = GetMinSelectionIJs();

        int subsitutionCount = 0;
        bool changedForeignKeyRefs = false;
        context.ApplyCodeCommit(new(RedrawFlag.Diffs, allSections ? RedrawTarget.All : redrawTarget), [], () =>
        {
            List<GridCoords> newSelectedTileCoords = [];
            HashSet<int> usedOldTileIds = [];
            Dictionary<int, int> tileIdsToReplace = [];
            for (int i = minI; i < minI + tileIdGrid.GetLength(0); i++)
            {
                for (int j = minJ; j < minJ + tileIdGrid.GetLength(1); j++)
                {
                    if (!InBounds(new GridCoords(i, j))) continue;
                    newSelectedTileCoords.Add(new GridCoords(i, j));

                    int oldTileId = selectedLayer.tileGrid[i, j];
                    int? newTileId = tileIdGrid[i - minI, j - minJ];
                    if (newTileId == null || newTileId == Tile.TransparentTileId || oldTileId == newTileId.Value)
                    {
                        continue;
                    }

                    selectedLayer.ChangeTileGrid([new TileInstance(i, j, newTileId.Value)]);

                    subsitutionCount++;

                    if (!selectedMapSection.isDirty) selectedMapSection.isDirty = true;

                    if (oldTileId == Tile.TransparentTileId) continue;
                    tileIdsToReplace[oldTileId] = newTileId.Value;
                    if (usedOldTileIds.Contains(oldTileId)) continue;
                    usedOldTileIds.Add(oldTileId);

                    IEnumerable<MapSection> sectionsToScan = allSections ? state.GetAllSectionsWithSectionsSC().Select(s => s.Item1) : [selectedMapSection];
                    foreach (MapSection mapSection in sectionsToScan)
                    {
                        foreach (MapSectionLayer layer in mapSection.layers)
                        {
                            if (!allSections && !layer.isSelected) continue;
                            for (int k = 0; k < layer.tileGrid.GetLength(0); k++)
                            {
                                for (int l = 0; l < layer.tileGrid.GetLength(1); l++)
                                {
                                    int tileId = layer.tileGrid[k, l];
                                    if (tileId == oldTileId)
                                    {
                                        if (layer.ChangeTileGrid([new TileInstance(k, l, newTileId.Value)]))
                                        {
                                            if (!mapSection.isDirty) mapSection.isDirty = true;
                                            subsitutionCount++;
                                        }
                                    }
                                }
                            }
                        }
                    }
                }
            }
            selectedTileCoords.Replace(newSelectedTileCoords);
            if (!allSections) return null;

            HashSet<DirtyFlag> replaceRefDirtyFlags = tileset.ReplaceTileForeignKeyRefs(tileIdsToReplace, state);
            changedForeignKeyRefs = replaceRefDirtyFlags.Count > 0;
            return new ExtraCommitData(null, replaceRefDirtyFlags);
        });

        // IMPROVE make foreign key ref changes undoable (tile clump ids are a raw array) instead of nuking undo
        if (changedForeignKeyRefs)
        {
            undoManager?.Nuke();
        }

        if (subsitutionCount > 0)
        {
            string foreignKeyMessage = changedForeignKeyRefs ? ". ATTENTION: some tile id references had to change in other data models (clumps, animations, etc). Undo history has been cleared." : "";
            Prompt.ShowMessage("Replaced " + subsitutionCount + " tiles throughout " + (allSections ? "all sections" : "selected layer") + foreignKeyMessage);
        }
    }

    public void ResizeMouseUpCommit(List<TileInstance> tileChanges)
    {
        MapSectionLayer? selectedLayer = GetSelectedLayer();
        if (selectedLayer == null)
        {
            Prompt.ShowError("Multiple layers selected. Select one layer only.");
            return;
        }

        context.ApplyCodeCommit(new(RedrawFlag.Diffs, redrawTarget), defaultDirtyFlag, () =>
        {
            selectedLayer.ChangeTileGrid(tileChanges);
            selectedTileCoords.Clear();
        });
    }

    // fillPattern is repeated across the filled region, anchored so its top-left lands on the clicked cell
    public void FillTilesCommit(int startI, int startJ, int[,] fillPattern)
    {
        MapSectionLayer? selectedLayer = GetSelectedLayer();
        if (selectedLayer == null)
        {
            Prompt.ShowError("Multiple layers selected. Select one layer only.");
            return;
        }

        int[,] tileGrid = selectedLayer.tileGrid;
        if (!InBounds(new GridCoords(startI, startJ))) return;

        int targetTileId = tileGrid[startI, startJ];
        int patternH = fillPattern.GetLength(0);
        int patternW = fillPattern.GetLength(1);
        if (patternH == 1 && patternW == 1 && fillPattern[0, 0] == targetTileId) return;

        bool[,] visited = new bool[tileGrid.GetLength(0), tileGrid.GetLength(1)];
        Queue<GridCoords> queue = new([new GridCoords(startI, startJ)]);
        visited[startI, startJ] = true;
        List<TileInstance> tileInstances = [];

        while (queue.TryDequeue(out GridCoords current))
        {
            int patternI = ((current.i - startI) % patternH + patternH) % patternH;
            int patternJ = ((current.j - startJ) % patternW + patternW) % patternW;
            tileInstances.Add(new TileInstance(current.i, current.j, fillPattern[patternI, patternJ]));

            foreach (GridCoords neighbor in (GridCoords[])[current.AddIJ(1, 0), current.AddIJ(-1, 0), current.AddIJ(0, 1), current.AddIJ(0, -1)])
            {
                if (!InBounds(neighbor) || visited[neighbor.i, neighbor.j] || tileGrid[neighbor.i, neighbor.j] != targetTileId) continue;
                visited[neighbor.i, neighbor.j] = true;
                queue.Enqueue(neighbor);
            }
        }

        context.ApplyCodeCommit(new(RedrawFlag.Diffs, redrawTarget), defaultDirtyFlag, () =>
        {
            selectedLayer.ChangeTileGrid(tileInstances);
        });
    }

    public void EraseTilesCommit(int destI, int destJ)
    {
        List<TileInstance> tileInstances = [new TileInstance(destI, destJ, Tile.TransparentTileId)];
        context.ApplyCodeCommit(new(RedrawFlag.Diffs, redrawTarget), defaultDirtyFlag, () =>
        {
            foreach (MapSectionLayer layer in selectedMapSection.layers)
            {
                if (!layer.isSelected) continue;
                layer.ChangeTileGrid(tileInstances);
            }
        });
    }

    public void EraseSelectedTilesCommit(bool unselectTiles)
    {
        if (selectedTileCoords.Count == 0) return;

        List<TileInstance> tileInstances = [];
        
        foreach (GridCoords selectedTileCoord in selectedTileCoords)
        {
            tileInstances.Add(new TileInstance(selectedTileCoord.i, selectedTileCoord.j, GetDefaultTileId()));
        }

        context.ApplyCodeCommit(new(RedrawFlag.Diffs, redrawTarget), defaultDirtyFlag, () =>
        {
            foreach (MapSectionLayer layer in selectedMapSection.layers)
            {
                if (!layer.isSelected) continue;
                layer.ChangeTileGrid(tileInstances);
            }
            if (unselectTiles) selectedTileCoords.Clear();
        });
    }

    public void MoveTileSelectionCommit(int incX, int incY)
    {
        if (selectedTileCoords.Count == 0) return;

        if (Helpers.ControlHeld())
        {
            incX *= 10;
            incY *= 10;
        }

        if (incX != 0 || incY != 0)
        {
            (int minI, int minJ) = GetMinSelectionIJs();

            SelectedTileIdGrids tileIdsToPlace = GetSelectedTileIdGrids(false);

            EraseSelectedTilesCommit(true);
            PlaceTilesCommit(minI + incY, minJ + incX, tileIdsToPlace, true);
            undoManager?.MergeLastNUndoGroups(2);
        }
    }

    public void MoveSelectedTilesToLayerAboveCommit()
    {
        MapSectionLayer? selectedLayer = GetSelectedLayer();
        if (selectedLayer == null)
        {
            Prompt.ShowError("Multiple layers selected. Select one layer only.");
            return;
        }

        int layerAboveIndex = selectedMapSection.layers.IndexOf(selectedLayer) + 1;
        if (layerAboveIndex >= selectedMapSection.layers.Count)
        {
            Prompt.ShowError("Cannot move tiles to a layer above the top layer");
            return;
        }
        MoveSelectedTilesToNewLayerCommit(layerAboveIndex);
    }

    public void MoveSelectedTilesToLayerBelowCommit()
    {
        MapSectionLayer? selectedLayer = GetSelectedLayer();
        if (selectedLayer == null)
        {
            Prompt.ShowError("Multiple layers selected. Select one layer only.");
            return;
        }

        int layerBelowIndex = selectedMapSection.layers.IndexOf(selectedLayer) - 1;
        if (layerBelowIndex < 0)
        {
            Prompt.ShowError("Cannot move tiles to a layer below the bottom layer");
            return;
        }
        MoveSelectedTilesToNewLayerCommit(layerBelowIndex);
    }

    public void MoveSelectedTilesToNewLayerCommit(int layerIndex)
    {
        MapSectionLayer? selectedLayer = GetSelectedLayer();
        if (selectedLayer == null)
        {
            Prompt.ShowError("Multiple layers selected. Select one layer only.");
            return;
        }

        MapSectionLayer? newLayer = null;
        if (selectedMapSection.layers.IndexOf(selectedLayer) != layerIndex)
        {
            newLayer = selectedMapSection.layers[layerIndex];
        }
        if (newLayer == null) return;
        if (selectedTileCoords.Count == 0) return;

        List<TileInstance> tileInstancesOld = [];
        List<TileInstance> tileInstancesNew = [];
        foreach (GridCoords selectedTileCoord in selectedTileCoords)
        {
            int selectedTileId = selectedLayer.tileGrid[selectedTileCoord.i, selectedTileCoord.j];
            tileInstancesOld.Add(new TileInstance(selectedTileCoord.i, selectedTileCoord.j, Tile.TransparentTileId));
            if (selectedTileId != Tile.TransparentTileId)
            {
                tileInstancesNew.Add(new TileInstance(selectedTileCoord.i, selectedTileCoord.j, selectedTileId));
            }
        }

        if (tileInstancesNew.Count == 0) return;

        context.ApplyCodeCommit(new(RedrawFlag.Diffs, redrawTarget), defaultDirtyFlag, () =>
        {
            selectedLayer.ChangeTileGrid(tileInstancesOld);
            newLayer.ChangeTileGrid(tileInstancesNew);
        });
    }

    public void FlipSelectionCommit(bool isHorizontal)
    {
        // Note: flipping doesn't currently work on non-rectangular, disjoint selections

        if (selectedTileCoords.Count <= 0) return;

        MapSectionLayer? selectedLayer = GetSelectedLayer();
        if (selectedLayer == null)
        {
            Prompt.ShowError("Multiple layers selected. Select one layer only.");
            return;
        }

        (int minI, int maxI, int minJ, int maxJ) = GetMinMaxSelectionIJs();

        int?[,] newSelectedTileIds = Helpers.Create2DArray<int?>((maxI - minI) + 1, (maxJ - minJ) + 1, null);

        context.ApplyCodeCommit(new(RedrawFlag.Diffs, redrawTarget), [DirtyFlag.Tile], () =>
        {
            int newCount = 0;
            for (int i = minI; i <= maxI; i++)
            {
                for (int j = minJ; j <= maxJ; j++)
                {
                    bool isNew;
                    Tile tileData = state.tileset.GetClonedTileById(selectedLayer.tileGrid[i, j]);
                    Tile hFlipped = isHorizontal ? tileset.FlipHorizontal(tileData, state.tilesetSC, out isNew) : tileset.FlipVertical(tileData, state.tilesetSC, out isNew);
                    newSelectedTileIds[i - minI, j - minJ] = hFlipped.id;
                    if (isNew) newCount++;
                }
            }

            if (isHorizontal)
            {
                newSelectedTileIds.FlipHorizontal();
            }
            else
            {
                newSelectedTileIds.FlipVertical();
            }

            selectedTileCoords.Clear();

            if (newCount > 0)
            {
                // IMPROVE prompt user beforehand, inform them it is undo'able, and maybe an easier way to see that tiles were added to the tileset
                Prompt.ShowMessage("Flip tile operation created new tiles. " + newCount + " new tiles were created.");
            }
        });

        int layerIndex = selectedMapSection.layers.IndexOf(selectedLayer);
        ChangeToPlaceTool(new SelectedTileIdGrids(layerIndex, newSelectedTileIds));
    }

    public Drawer CreatePreviewTilesDrawer(SelectedTileIdGrids tileIdsToPlace)
    {
        if (tileIdsToPlace.IsEmpty())
        {
            throw new Exception("DrawPreviewTiles: no tiles");
        }

        BitmapDrawer drawer = new(tileIdsToPlace.cols * TS, tileIdsToPlace.rows * TS);

        foreach ((int _, int?[,] tileIdGrid) in tileIdsToPlace.layerToTileIdGrid)
        {
            for (int i = 0; i < tileIdGrid.GetLength(0); i++)
            {
                for (int j = 0; j < tileIdGrid.GetLength(1); j++)
                {
                    int? tileId = tileIdGrid[i, j];
                    if (tileId != null)
                    {
                        Tile tile = state.tileset.GetTileById(tileId.Value);
                        Drawer tileToDraw = state.tileset.GetDrawerFromTileHash(tile.hash);
                        drawer.DrawImage(tileToDraw, j * TS, i * TS);
                    }
                }
            }
        }

        return drawer;
    }
}
