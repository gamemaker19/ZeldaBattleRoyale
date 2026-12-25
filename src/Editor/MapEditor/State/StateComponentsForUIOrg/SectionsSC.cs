using Editor;
using Shared;
using System.Drawing;
using System.Windows;
using System.Windows.Input;

namespace MapEditor;

// Represents a list of map or scratch sections and the associated canvas. Due to sheer size of this class, it is split into multiple files
public partial class SectionsSC : StateComponent
{
    public State state;
    public MapCanvas canvas;
    public LayerRenderer layerRenderer => selectedMapSection.layerRenderer;
    public TilesetSC tilesetSC => state.tilesetSC;
    public Tileset tileset => state.tileset;
    public int TS => tileset.tileSize;
    public HotkeyManager hotkeyManager;
    public bool isDirty => mapSections.Any(ms => ms.isDirty);
    public bool isScratch;
    public DirtyFlag defaultDirtyFlag => isScratch ? DirtyFlag.Scratch : DirtyFlag.Map;
    public RedrawTarget redrawTarget => isScratch ? RedrawTarget.Scratch : RedrawTarget.Map;

    public TrackableList<MapSection> mapSections { get => TrListGet<MapSection>(); init => TrListSet(value); }
    public EntranceLinkData GetEntranceLinkData() => new EntranceLinkData(mapSections.SelectMany(ms => ms.entrances.Select(e => (e.GetEntranceId(), ms.name))));

    public MapSection selectedMapSection { get => TrGet<MapSection>(); set => TrSetAll(value, editorEvent: EditorEvent.SectionChange, onChangeCallback: OnSelectedMapSectionChange); }
    public void OnSelectedMapSectionChange(MapSection oldSection, MapSection newSection)
    {
        selectedTileCoords.Clear();
    }

    public MapSectionLayer? GetSelectedLayer()
    {
        return selectedMapSection.GetSelectedLayer();
    }

    // It is useful to have a quick reference to the other (scratch if map, map if scratch) for things like "tool mirroring" and such
    public SectionsSC? otherSectionsSC;

    public bool magentaBgColor { get => TrGet<bool>(); set => TrSet(value); }
    public bool showUnselectedLayers { get => TrGet<bool>(); set => TrSet(value); }
    public bool unselectedLayersBelowSelected;

    public SectionsSC(State state, bool isScratch, CanvasControl canvasControl) : base(state.context)
    {
        this.state = state;
        this.isScratch = isScratch;

        List<MapSectionModel> sectionModels = isScratch ? state.workspace.scratchSections : state.workspace.mapSections;
        if (sectionModels.Count == 0)
        {
            MapSectionModel newSection = MapSectionModel.New(isScratch ? "scratch_section_1" : "map_section_1", isScratch, 100, 100);
            state.workspace.SaveMapSection(newSection);
            sectionModels.Add(newSection);
        }

        foreach (MapSectionModel sectionModel in sectionModels)
        {
            ReplaceMissingTileIdsWithTransparent(sectionModel);
        }

        if (!isScratch)
        {
            mapSections = new(state.workspace.mapSections.Select(ms => new MapSection(context, ms)));
            selectedMapSection = mapSections.FirstOrDefault(ms => ms.name == WorkspacePreferences.main.lastMapSection) ?? mapSections[0];
        }
        else
        {
            mapSections = new(state.workspace.scratchSections.Select(ss => new MapSection(context, ss)));
            selectedMapSection = mapSections.FirstOrDefault(ms => ms.name == WorkspacePreferences.main.lastScratchSection) ?? mapSections[0];
        }

        hotkeyManager = new();
        AddCommonHotkeys(hotkeyManager);
        AddEditEntityModeHotkeys(hotkeyManager);
        AddPaintTileModeHotkeys(hotkeyManager);
        AddEditTileDataModeHotkeys(hotkeyManager);
        state.AddScriptHotkeys(hotkeyManager);

        int mw = UISizes.main.mapCanvasWidth;
        int sw = UISizes.main.scratchCanvasWidth;
        int h = UISizes.main.mapCanvasHeight;
        canvas = new(canvasControl, isScratch ? sw : mw, h, tileset.tileSize, this);

        canvas.onZoomChange = (zoom) => selectedMapSection.lastZoom = zoom;
        canvas.onScrollXChange = (scrollX) => selectedMapSection.lastScrollX = scrollX;
        canvas.onScrollYChange = (scrollY) => selectedMapSection.lastScrollY = scrollY;

        // CONFIG BOOKMARK (LOAD)
        if (!isScratch)
        {
            magentaBgColor = WorkspacePreferences.main.mapCanvasMagentaBgColor;
            showUnselectedLayers = WorkspacePreferences.main.showUnselectedMapLayers;
            unselectedLayersBelowSelected = WorkspacePreferences.main.unselectedMapLayersBelowSelected;
        }
        else
        {
            magentaBgColor = WorkspacePreferences.main.scratchCanvasMagentaBgColor;
        }
    }

    void ReplaceMissingTileIdsWithTransparent(MapSectionModel sectionModel)
    {
        foreach (MapSectionLayerModel layer in sectionModel.layers)
        {
            int[,] grid = layer.tileGrid;
            for (int i = 0; i < grid.GetLength(0); i++)
            {
                for (int j = 0; j < grid.GetLength(1); j++)
                {
                    if (!tileset.idToTile.ContainsKey(grid[i, j]))
                    {
                        grid[i, j] = Tile.TransparentTileId;
                    }
                }
            }
        }
    }

    public List<MapSectionModel> ToModel()
    {
        return mapSections.Select(ms => ms.ToModel()).ToList();
    }

    public void Save(MapWorkspace workspace, bool forceSave)
    {
        foreach (MapSection mapSection in mapSections)
        {
            mapSection.Save(workspace, forceSave);
        }
    }

    public void AddCommonHotkeys(HotkeyManager hotkeyManager)
    {
        hotkeyManager.hotkeys.AddRange([
            new HotkeyConfig(Key.Left, HotkeyModifier.Any, () => MoveSelectionCommit(-1, 0)),
            new HotkeyConfig(Key.Right, HotkeyModifier.Any, () => MoveSelectionCommit(1, 0)),
            new HotkeyConfig(Key.Up, HotkeyModifier.Any, () => MoveSelectionCommit(0, -1)),
            new HotkeyConfig(Key.Down, HotkeyModifier.Any, () => MoveSelectionCommit(0, 1)),
            new HotkeyConfig(Key.Escape, UnselectAllTilesCommit),
            new HotkeyConfig(Key.B, state.ShowCenterCameraBounds),
            new HotkeyConfig(Key.B, HotkeyModifier.Shift, state.ShowBiggerCameraBounds),
            new HotkeyConfig(Key.N, state.ShowTopLeftCameraBounds),
            new HotkeyConfig(Key.OemCloseBrackets, () => state.JumpToPlaceUsingTileId(false)),
            new HotkeyConfig(Key.OemOpenBrackets, () => state.JumpToPlaceUsingTileId(true)),
        ]);
    }

    public void OnKeyDown(Key key)
    {
        foreach (HotkeyConfig hotkey in hotkeyManager.hotkeys)
        {
            if (hotkey.IsMatch(key, state.selectedMode))
            {
                hotkey.action();
            }
        }
    }

    public void ChangeTool(CanvasTool newTool)
    {
        canvas.tool = newTool;
        if (state.lastSelectedSectionsSC == this)
        {
            canvas.Focus();
        }
        state.mapSectionsSC.OnPaintToolRadioPropertyChangeds();
    }

    public float GetBoxOutlineWidth()
    {
        return 2.0f / zoom;
    }

    public BitmapDrawer? cachedToolLayerDrawer;
    HashSet<int> processedToolLayerCoords = new();

    // Not to be manually called by anything but MapCanvas
    public void DrawToCanvas(Drawer drawer)
    {
        if (state.showGrid) canvas.DrawGrid(drawer);

        if (cachedToolLayerDrawer == null)
        {
            cachedToolLayerDrawer = new BitmapDrawer(canvas.totalWidth, canvas.totalHeight);
        }
        else if (cachedToolLayerDrawer.width != canvas.totalWidth || cachedToolLayerDrawer.height != canvas.totalHeight)
        {
            cachedToolLayerDrawer.Resize(canvas.totalWidth, canvas.totalHeight);
        }

        if (DrawHighlightedTiles(cachedToolLayerDrawer, processedToolLayerCoords))
        {
            drawer.DrawImage(cachedToolLayerDrawer, dx: 0, dy: 0);
        }

        DrawPathfinderPath(drawer);

        if (!isScratch)
        {
            if (state.showEntities) DrawInstancesAndZones(drawer);
            if (state.showNavMesh) DrawNavMesh(drawer);
        }

        DrawNodePathfinderPath(drawer);
        if (!isScratch && selectedMapSection.name == "main") DrawStormRings(drawer);
        if (!isScratch) DrawMapMarkers(drawer);

        if (selectedTileCoords.Count > 0)
        {
            /*
            // This optimization attempt isn't much faster (1ms vs 6ms for large rect selections), but leaving for reference
            if (IsSelectionFullRect())
            {
                drawer.DrawRect(GetSelectionRect(), null, Color.Green, GetBoxOutlineWidth());
            }
            */
            foreach (GridCoords tileCoord in selectedTileCoords)
            {
                if (!RectInBounds(tileCoord.GetRect(TS))) continue;
                drawer.DrawRect(tileCoord.GetRect(TS), null, Color.Green, GetBoxOutlineWidth());
            }
        }

        if (state.showTopLeftCameraBounds || state.showCameraBounds || state.showBiggerCameraBounds)
        {
            // Anchored to the tile selection if any, else the cursor tile
            GridRect anchor = GetSelectionGridRect() ?? new GridRect(mouseI, mouseJ, mouseI, mouseJ);
            int centerX = (anchor.j1 + anchor.j2 + 1) * TS / 2;
            int centerY = (anchor.i1 + anchor.i2 + 1) * TS / 2;

            if (state.showTopLeftCameraBounds)
            {
                drawer.DrawRect(MyRect.CreateWH(anchor.j1 * TS, anchor.i1 * TS, ClassicCameraW, CameraH), Color.Magenta, null, 0, 0.5f);
            }
            else if (state.showCameraBounds)
            {
                drawer.DrawRect(MyRect.CreateWH(centerX - ClassicCameraW / 2, centerY - CameraH / 2, ClassicCameraW, CameraH), Color.Magenta, null, 0, 0.5f);
            }

            if (state.showBiggerCameraBounds) DrawBiggerCameraBounds(drawer, centerX, centerY);
        }
    }

    const int MarkerPaddingTiles = 6;
    const int ClassicCameraW = 256;
    const int CameraH = 224;

    // Labeled with each view's width, the NoScroll zone property value that keeps a zone applying in it
    void DrawBiggerCameraBounds(Drawer drawer, int centerX, int centerY)
    {
        int wideW = WorkspacePreferences.main.cameraBoundsWidescreenW;
        // Biggest first so the smaller ones fill on top
        (int w, int h, Color color, string label)[] bounds =
        [
            (wideW * 2, CameraH * 2, Color.Red, $"2x wide: {wideW * 2}"),
            (ClassicCameraW * 2, CameraH * 2, Color.Yellow, $"2x: {ClassicCameraW * 2}"),
            (wideW, CameraH, Color.Cyan, $"wide: {wideW}"),
        ];
        bounds = [.. bounds.OrderByDescending(b => b.w * b.h)];
        foreach ((int w, int h, Color color, string label) in bounds)
        {
            int x = centerX - w / 2;
            int y = centerY - h / 2;
            drawer.DrawRect(MyRect.CreateWH(x, y, w, h), color, color, 3.0f / zoom, 0.3f);
            drawer.DrawText(label, x + 4, y + 4, color, Color.Black, 16);
        }
    }

    public void DrawPathfinderPath(Drawer drawer)
    {
        if (state.pathfinderPathSectionsSC != this || state.pathfinderPathMapSection != selectedMapSection)
        {
            return;
        }

        foreach (GridCoords coords in state.pathfinderPathToDraw)
        {
            MyRect rect = coords.GetRect(TS);
            if (!RectInBounds(rect)) continue;
            drawer.DrawRect(rect, Color.Magenta, null, 0, 0.35f, offX: -0.5f, offY: -0.5f);
        }
    }

    // A box much bigger than the marked tiles, so it stands out while panning around
    void DrawMapMarkers(Drawer drawer)
    {
        if (!state.mapSectionToMarkers.TryGetValue(selectedMapSection, out List<MapMarker>? markers)) return;

        int padding = MarkerPaddingTiles * TS;
        foreach (MapMarker marker in markers)
        {
            MyRect box = new(
                marker.tiles.Min(tile => tile.j) * TS - padding,
                marker.tiles.Min(tile => tile.i) * TS - padding,
                (marker.tiles.Max(tile => tile.j) + 1) * TS + padding,
                (marker.tiles.Max(tile => tile.i) + 1) * TS + padding);
            if (!RectInBounds(box)) continue;

            drawer.DrawRect(box, Color.Magenta, Color.Black, 8.0f / zoom, 0.2f);
            drawer.DrawRect(box, null, Color.Yellow, 4.0f / zoom);
            foreach (GridCoords tile in marker.tiles)
            {
                drawer.DrawRect(tile.GetRect(TS), null, Color.Red, GetBoxOutlineWidth());
            }
            drawer.DrawText(marker.label, box.x1 + 4, box.y1 + 4, Color.Yellow, Color.Black, 12);
        }
    }

    void DrawStormRings(Drawer drawer)
    {
        float centerX = selectedMapSection.colCount * TS / 2f;
        float centerY = selectedMapSection.rowCount * TS / 2f;
        if (state.stormRingsCenter is GridCoords center)
        {
            centerX = center.j * TS + TS / 2f;
            centerY = center.i * TS + TS / 2f;
        }
        foreach ((float radius, string label) in state.stormRingsToDraw)
        {
            drawer.DrawCircle(centerX, centerY, radius, null, Color.MediumPurple, 3.0f / zoom);
            drawer.DrawText(label, centerX, centerY - radius + 2, Color.White, Color.Black, 16, hAlign: SkiaSharp.SKTextAlign.Center);
        }
    }

    public void DrawNodePathfinderPath(Drawer drawer)
    {
        if (state.nodePathfinderPathSectionsSC != this || state.nodePathfinderPathMapSection != selectedMapSection)
        {
            return;
        }

        float thickness = 3.0f / zoom;
        float radius = 5;
        Color color = Color.DeepPink;
        List<NavMeshNode> path = state.nodePathfinderPath;

        for (int i = 1; i < path.Count; i++)
        {
            (float startX, float startY) = GetNavMeshNodeAnchor(path[i - 1]);
            (float endX, float endY) = GetNavMeshNodeAnchor(path[i]);
            drawer.DrawLine(startX, startY, endX, endY, color, thickness);
        }

        foreach (NavMeshNode node in path)
        {
            (float x, float y) = GetNavMeshNodeAnchor(node);
            MyRect bounds = MyRect.CreateWH((int)(x - radius), (int)(y - radius), (int)(radius * 2), (int)(radius * 2));
            if (!RectInBounds(bounds)) continue;

            drawer.DrawCircle(x, y, radius, color);
        }
    }

    public void Redraw(RedrawFlag redrawFlag)
    {
        processedToolLayerCoords.Clear();
        cachedToolLayerDrawer?.Clear(Color.Transparent);

        if (selectedMapSection?.layers == null) return;

        layerRenderer.Redraw(redrawFlag, this);

        if (layerRenderer.layerContainerDrawer != null)
        {
            canvas.ResizeTotal(layerRenderer.layerContainerDrawer.width, layerRenderer.layerContainerDrawer.height);
        }

        // Change zoom first because when zoomed in, you can actually scroll down/right further
        // Save these as local vars because ChangeZoom actually can clear em out
        int lastScrollX = selectedMapSection.lastScrollX;
        int lastScrollY = selectedMapSection.lastScrollY;
        if (zoom != selectedMapSection.lastZoom)
        {
            canvas.ChangeZoom(selectedMapSection.lastZoom);
        }

        if (scrollX != lastScrollX || scrollY != lastScrollY)
        {
            canvas.ChangeScrollPos(lastScrollX, lastScrollY);
        }

        canvas.InvalidateImage();
    }

    public void DirtyRedraw(Action commitAction)
    {
        context.ApplyCodeCommit(new(RedrawFlag.Tooling, redrawTarget), defaultDirtyFlag, commitAction);
    }

    public void RedrawWithUndo(Action commitAction)
    {
        context.ApplyCodeCommit(new(RedrawFlag.Tooling, redrawTarget), [], commitAction);
    }

    public int GetDefaultTileId()
    {
        return Tile.TransparentTileId;
    }

    public void ChangeLayerIndexCommit(int direction)
    {
        if (Helpers.ControlHeld()) return;
        if (selectedMapSection.layers.Count == 1) return;

        int layerIndex = 0;
        MapSectionLayer? selectedLayer = selectedMapSection.GetSelectedLayer();
        if (selectedLayer != null)
        {
            layerIndex = selectedMapSection.layers.IndexOf(selectedLayer);
        }
        else
        {
            for (int i = selectedMapSection.layers.Count - 1; i >= 0; i--)
            {
                if (selectedMapSection.layers[i].isSelected)
                {
                    layerIndex = i;
                    break;
                }
            }
        }

        layerIndex += direction;
        if (layerIndex < 0 || layerIndex >= selectedMapSection.layers.Count) return;

        context.ApplyCodeCommit(new(RedrawFlag.Container, redrawTarget), [], () =>
        {
            MapSectionLayer layerToSelect = selectedMapSection.layers[layerIndex];
            selectedMapSection.SelectLayerOnly(layerToSelect);
        });
    }

    public void AddLayerCommit()
    {
        if (selectedMapSection.layers.Count > 9)
        {
            Prompt.ShowError("Can't add more than 10 layers");
            return;
        }

        context.ApplyCodeCommit(new(RedrawFlag.Container, redrawTarget), defaultDirtyFlag, () =>
        {
            MapSectionLayer newLayer = selectedMapSection.AddLayer();
            selectedMapSection.SelectLayerOnly(newLayer);
        });
    }

    public void SelectLayerCommit(MapSectionLayer layerToSelect)
    {
        context.ApplyCodeCommit(new(RedrawFlag.Container, redrawTarget), [], () =>
        {
            selectedMapSection.SelectLayerOnly(layerToSelect);
        });
    }

    public void MoveLayerCommit(MapSectionLayer layer, int dir)
    {
        MapSection mapSection = selectedMapSection;
        int index = mapSection.layers.IndexOf(layer);
        int newIndex = index + dir;
        if (index < 0 || newIndex < 0 || newIndex >= mapSection.layers.Count)
        {
            Prompt.ShowError(dir > 0 ? "Layer is already the top layer." : "Layer is already the bottom layer.");
            return;
        }

        context.ApplyCodeCommit(new(RedrawFlag.Container, redrawTarget), defaultDirtyFlag, () =>
        {
            mapSection.layers.RemoveAt(index);
            mapSection.layers.Insert(newIndex, layer);
            if (mapSection.baseLayerIndex == index) mapSection.baseLayerIndex = newIndex;
            else if (mapSection.baseLayerIndex == newIndex) mapSection.baseLayerIndex = index;
            mapSection.QueueGenericAction(mapSection.UpdateLayerDisplayNames);
        });
    }

    public void RemoveLayerCommit(int layerIndexToRemove)
    {
        if (selectedMapSection.layers.Count < 2)
        {
            Prompt.ShowError("Can't remove last layer");
            return;
        }
        if (layerIndexToRemove == selectedMapSection.baseLayerIndex)
        {
            Prompt.ShowError("Can't remove the base layer");
            return;
        }
        if (Prompt.ShowYesNoQuestion($"Delete layer {layerIndexToRemove} from {selectedMapSection.name}?", "Confirm delete layer", MessageBoxResult.No) != MessageBoxResult.Yes)
        {
            return;
        }

        context.ApplyCodeCommit(new(RedrawFlag.Container, redrawTarget), defaultDirtyFlag, () =>
        {
            selectedMapSection.RemoveLayer(layerIndexToRemove);
        });
    }

    public FolderPath baseFolderPath => isScratch ? state.workspace.scratchSectionFolderPath : state.workspace.mapSectionFolderPath;

    public void AddMapSectionCommit()
    {
        GridRect? selectionGridRect = GetSelectionGridRect();
        int rows = selectionGridRect?.rows > 25 ? selectionGridRect.Value.rows : selectedMapSection.rowCount;
        int cols = selectionGridRect?.cols > 25 ? selectionGridRect.Value.cols : selectedMapSection.colCount;

        NewSectionDialog newSectionDialog = new(
            mapSections.Select(ms => ms.name),
            rows,
            cols,
            isScratch);
        if (newSectionDialog.ShowDialog() == false) return;

        MapSection newMapSection = new(context, newSectionDialog.name, isScratch, newSectionDialog.rows, newSectionDialog.cols);

        // See "Operations that create new files on disk..." pattern for why we are saving immediately and not undo'ing a change that adds file to disk
        mapSections.Add(newMapSection);
        state.workspace.SaveMapSection(newMapSection.ToModel());

        // Only changing the selection is what is added to undo stack
        context.ApplyCodeCommit(new(RedrawFlag.All, redrawTarget), [], () =>
        {
            selectedMapSection = newMapSection;
        });
    }

    public void ImportMapSection()
    {
        ImportSectionDialog importSectionDialog = new();
        if (importSectionDialog.ShowDialog() == false) return;
        string path = importSectionDialog.SelectedPath;
        if (path.Unset()) return;

        string importImageFileName = FilePath.New(path).fileNameNoExt;

        if (mapSections.Any(ms => ms.name == importImageFileName))
        {
            Prompt.ShowError($"Map section with name {importImageFileName} already exists");
            return;
        }

        ImageImporter mii = new ImageImporter().Import(new FilePath(path), tileset);
        MapSection newMapSection = new(context, importImageFileName, isScratch, mii.importGrid);

        mapSections.Add(newMapSection);
        newMapSection.Save(state.workspace, true);
        tilesetSC.Save(state.workspace, true);

        if (mii.numberOfNewTilesAdded > 0)
        {
            Prompt.ShowMessage($"Imported {mii.numberOfNewTilesAdded} new tiles from image.");
        }

        undoManager?.Nuke();
    }

    public void SetSelectionText(int mouseX, int mouseY)
    {
        state.mouseClickedText = $"{mouseX.ToString("0")},{mouseY.ToString("0")}";
        state.OnPropertyChanged(nameof(state.mouseClickedText));
        if (!selectedMapSection.firstLayer.tileGrid.InRange(mouseY / TS, mouseX / TS)) return;

        int tileId = GetTopTileId(mouseY / TS, mouseX / TS);
        Tile tile = state.tileset.GetTileById(tileId);
        Color[,] pixels = tileset.GetColorsFromTileHash(tile.hash, false);
        Color color = pixels[mouseY % TS, mouseX % TS];
        state.colorClickedText = Helpers.ColorToHexString(color);
        state.colorClickedBrush = new System.Windows.Media.SolidColorBrush(System.Windows.Media.Color.FromArgb(color.A, color.R, color.G, color.B));
        state.OnPropertyChanged(nameof(state.colorClickedText));
        state.OnPropertyChanged(nameof(state.colorClickedBrush));
    }

    public void ResizeMapSectionCommit(int rows, int cols, bool fromTopLeft)
    {
        context.ApplyCodeCommit(new(RedrawFlag.All, redrawTarget), defaultDirtyFlag, () =>
        {
            selectedMapSection.Resize(rows, cols, TS, fromTopLeft);
            selectedMapSection.QueueOnPropertyChanged(nameof(selectedMapSection.displaySize));
        });
    }
}
