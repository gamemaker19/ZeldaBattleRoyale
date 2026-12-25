using Editor;
using Shared;

namespace MapEditor;

public enum MapEditorMode
{
    PaintTile,
    EditTileData,
    EditEntity,
}

public enum EditTileDataNumpadMode
{
    Default,
    Ledge,
    Slope,
}

public partial class State : StateComponent, IEditorState
{
    public TilesetSC tilesetSC;
    public Tileset tileset => tilesetSC.tileset;
    public TileAnimationsSC tileAnimationSC { get; set; }
    public TileClumpsSC tileClumpSC { get; set; }
    public SectionsSC mapSectionsSC { get; set; }
    public SectionsSC scratchSectionsSC { get; set; }
    public SectionsSC lastSelectedSectionsSC { get => TrGet<SectionsSC>(); set => TrSet(value); }
    public SelectedTileDisplaySC selectedCellSC { get; set; }

    public List<string> instanceTypes { get; set; } = new(InstanceTypes.all.Select(it => it.name));
    public List<string> entranceDirs => EntranceData.directions;
    public List<string> zoneTypes { get; set; } = new(ZoneTypes.all.Select(zt => zt.name));
    public string selectedInstanceType { get => TrGet<string>(); set => TrSet(value); }
    public string selectedCreateZoneType { get => TrGet<string>(); set => TrSet(value, [nameof(canAddZoneToSelection)]); }
    public MapEditorMode selectedMode { get => TrGet<MapEditorMode>(); set => TrSetAll(value, modePropNameList, null, OnSelectedModeChange); }
    public List<string> recentWorkspaces => Config.main.recentWorkspaces;
    public void OnSelectedModeChange(MapEditorMode oldValue, MapEditorMode newValue)
    {
        mapSectionsSC.RefreshSelectedNavMeshDisplay();
        scratchSectionsSC.RefreshSelectedNavMeshDisplay();

        if (newValue == MapEditorMode.EditTileData)
        {
            //showTileHitboxes = true;
        }
        lastSelectedSectionsSC.canvas.Focus();
        QueueGenericAction(() =>
        {
            if (selectedMode != MapEditorMode.PaintTile)
            {
                mapSectionsSC.ChangeToDefaultToolIfNotAlready();
            }
        });
    }
    public void ChangeModeCommit(MapEditorMode mode)
    {
        if (selectedMode == mode) return;
        context.ApplyCodeCommit(RedrawData.ToolingAll, [], () => { selectedMode = mode; });
    }
    public string mouseClickedText { get; set; } = "";
    public string colorClickedText { get; set; } = "";
    public System.Windows.Media.Brush colorClickedBrush { get; set; } = System.Windows.Media.Brushes.Transparent;

    public bool showGrid { get => TrGet<bool>(); set => TrSet(value); }
    public bool showEntities { get => TrGet<bool>(); set => TrSetC(value, OnShowEntitiesChange); }
    public bool showTileHitboxes { get => TrGet<bool>(); set => TrSet(value); }
    public bool showTileZIndices { get => TrGet<bool>(); set => TrSet(value); }
    public bool showTileAnimations { get => TrGet<bool>(); set => TrSet(value); }
    public bool showTileClumps { get => TrGet<bool>(); set => TrSet(value); }
    public bool showDropTiles { get => TrGet<bool>(); set => TrSet(value); }
    public bool showNavMesh { get => TrGet<bool>(); set => TrSet(value); }
    public bool showSameTiles { get => TrGet<bool>(); set => TrSet(value); }
    public string showTilesWithTagsText { get => TrGetD(""); set => TrSet(value); }
    public int showRarelyUsedTilesCount { get => TrGet<int>(); set => TrSet(value); }
    public Dictionary<Tile, int> tileToCountForSrScript = [];
    
    public void OnShowEntitiesChange(bool oldValue, bool newValue)
    {
        if (!newValue)
        {
            mapSectionsSC.selectedMapSection.selectedInstance = null;
            mapSectionsSC.selectedMapSection.selectedZone = null;
        }
    }
    public bool showCameraBounds { get => TrGet<bool>(); set => TrSet(value); }
    public bool showTopLeftCameraBounds { get => TrGet<bool>(); set => TrSet(value); }
    public bool showBiggerCameraBounds { get => TrGet<bool>(); set => TrSet(value); }
    public string editTileDataHotkeyDisplay => HelpText.GetEditTileDataModeHotkeys(editTileDataNumpadMode);
    public string paintTileHotkeyDisplay => HelpText.TilePaintModeHotkeys;
    public string editEntityHotkeyDisplay => HelpText.EditEntityModeHotkeys;
    public string tileTags => TileTags.displayTileTags;
    public bool hasPredefinedTileTags => TileTags.predefinedTileTags.Length > 0;

    #region editor mode radio buttons
    public bool paintTileModeChecked
    {
        get => selectedMode == MapEditorMode.PaintTile;
        set => selectedMode = value ? MapEditorMode.PaintTile : selectedMode;
    }

    public bool editTileDataModeChecked
    {
        get => selectedMode == MapEditorMode.EditTileData;
        set => selectedMode = value ? MapEditorMode.EditTileData : selectedMode;
    }

    public bool editEntityModeChecked
    {
        get => selectedMode == MapEditorMode.EditEntity;
        set => selectedMode = value ? MapEditorMode.EditEntity : selectedMode;
    }

    public string[] modePropNameList = [nameof(paintTileModeChecked), nameof(editTileDataModeChecked), nameof(editEntityModeChecked)];
    #endregion

    #region edit tile data numpad mode radio buttons
    public EditTileDataNumpadMode editTileDataNumpadMode
    {
        get => TrGet<EditTileDataNumpadMode>();
        set => TrSetAll(value, numpadModePropNameList, onChangeCallback: (_, _) => lastSelectedSectionsSC.canvas.Focus());
    }

    public bool numpadDefaultModeChecked
    {
        get => editTileDataNumpadMode == EditTileDataNumpadMode.Default;
        set => editTileDataNumpadMode = value ? EditTileDataNumpadMode.Default : editTileDataNumpadMode;
    }

    public bool numpadLedgeModeChecked
    {
        get => editTileDataNumpadMode == EditTileDataNumpadMode.Ledge;
        set => editTileDataNumpadMode = value ? EditTileDataNumpadMode.Ledge : editTileDataNumpadMode;
    }

    public bool numpadSlopeModeChecked
    {
        get => editTileDataNumpadMode == EditTileDataNumpadMode.Slope;
        set => editTileDataNumpadMode = value ? EditTileDataNumpadMode.Slope : editTileDataNumpadMode;
    }

    public string[] numpadModePropNameList = [nameof(numpadDefaultModeChecked), nameof(numpadLedgeModeChecked), nameof(numpadSlopeModeChecked), nameof(editTileDataHotkeyDisplay)];
    #endregion

    public bool canSaveAll => 
        mapSectionsSC.isDirty ||
        scratchSectionsSC.isDirty ||
        tilesetSC.isDirty ||
        tileAnimationSC.isDirty ||
        tileClumpSC.isDirty;

    public bool canUndo => undoManager?.canUndo == true;
    public bool canRedo => undoManager?.canRedo == true;
    public bool canAddZoneToSelection => mapSectionsSC.selectedTileCoords.Count >= (selectedCreateZoneType == ZoneTypes.Upgrade.name ? 1 : 10);

    public ScriptManager scriptManager;

    public const int ScratchCanvasWidth = 400;
    private bool _hideScratchCanvas;
    public bool hideScratchCanvas
    {
        get => _hideScratchCanvas;
        set
        {
            _hideScratchCanvas = value;
            // +20 accounts for scrollbar
            mapSectionsSC.canvas.Resize(
                UISizes.main.mapCanvasWidth + (value ? UISizes.main.scratchCanvasWidth + 20 : 0), 
                mapSectionsSC.canvas.canvasHeight, 
                mapSectionsSC.canvas.totalWidth, 
                mapSectionsSC.canvas.totalHeight);
            OnPropertyChanged(nameof(hideScratchCanvas));
            Redraw(RedrawData.ToolingAll);
        }
    }
    public int mapCanvasWidth => mapSectionsSC.canvas.canvasWidth;
    public int scratchCanvasWidth => scratchSectionsSC.canvas.canvasWidth;

    // Examples of properties that aren't trackables - not undo'able because they don't meaningfully change state or even the display, not warranting undo
    private bool _toggleResizeTiles;
    public bool toggleResizeTiles { get => _toggleResizeTiles; set { _toggleResizeTiles = value; OnPropertyChanged(nameof(toggleResizeTiles)); } }
    private bool _toggleAdditiveSelect;
    public bool toggleAdditiveSelect { get => _toggleAdditiveSelect; set { _toggleAdditiveSelect = value; OnPropertyChanged(nameof(toggleAdditiveSelect)); } }
    private bool _snapToNavMeshNodes;
    public bool snapToNavMeshNodes { get => _snapToNavMeshNodes; set { _snapToNavMeshNodes = value; OnPropertyChanged(nameof(snapToNavMeshNodes)); } }
    private bool _focusCanvasOnHover;
    public bool focusCanvasOnHover { get => _focusCanvasOnHover; set { _focusCanvasOnHover = value; OnPropertyChanged(nameof(focusCanvasOnHover)); } }

    public MapWorkspace workspace;

    public State(EditorContext context, MapWorkspace workspace, CanvasControl mapCanvasControl, CanvasControl scratchCanvasControl) : base(context)
    {
        this.workspace = workspace;

        tilesetSC = new(context, workspace.tileset);
        tileAnimationSC = new(context, this, workspace.tileAnimations);
        tileClumpSC = new(context, this, workspace.tileClumps);

        mapSectionsSC = new(this, false, mapCanvasControl);
        scratchSectionsSC = new(this, true, scratchCanvasControl);

        mapSectionsSC.otherSectionsSC = scratchSectionsSC;
        scratchSectionsSC.otherSectionsSC = mapSectionsSC;
        lastSelectedSectionsSC = mapSectionsSC;

        // CONFIG BOOKMARK (LOAD)

        if (mapSectionsSC.selectedMapSection != null)
        {
            mapSectionsSC.selectedMapSection.lastScrollX = WorkspacePreferences.main.lastMapCanvasScrollX;
            mapSectionsSC.selectedMapSection.lastScrollY = WorkspacePreferences.main.lastMapCanvasScrollY;
            mapSectionsSC.selectedMapSection.lastZoom = WorkspacePreferences.main.lastMapSectionZoom;
            for (int layerIndex = 0; layerIndex < mapSectionsSC.selectedMapSection.layers.Count; layerIndex++)
            {
                if (WorkspacePreferences.main.lastSelectedMapLayerIndices.Count > 0 && !WorkspacePreferences.main.lastSelectedMapLayerIndices.Contains(layerIndex))
                {
                    mapSectionsSC.selectedMapSection.layers[layerIndex].isSelected = false; // false if not, because true is the default 
                }
            }

            // If none selected (first time load or user messed with the preferences file) select all as default
            if (mapSectionsSC.selectedMapSection.layers.All(layer => !layer.isSelected))
            {
                foreach (MapSectionLayer layer in mapSectionsSC.selectedMapSection.layers)
                {
                    layer.isSelected = true;
                }
            }
        }

        if (scratchSectionsSC.selectedMapSection != null)
        {
            scratchSectionsSC.selectedMapSection.lastScrollX = WorkspacePreferences.main.lastScratchCanvasScrollX;
            scratchSectionsSC.selectedMapSection.lastScrollY = WorkspacePreferences.main.lastScratchCanvasScrollY;
            scratchSectionsSC.selectedMapSection.lastZoom = WorkspacePreferences.main.lastScratchCanvasZoom;
        }

        selectedCellSC = new SelectedTileDisplaySC(context, this);
        scriptManager = new(this);

        selectedInstanceType = instanceTypes[0];
        selectedMode = (MapEditorMode)WorkspacePreferences.main.lastMode;
        showGrid = WorkspacePreferences.main.showGrid;
        showTileHitboxes = WorkspacePreferences.main.showTileHitboxes;
        showTileZIndices = WorkspacePreferences.main.showTileZIndices;
        showTileAnimations = WorkspacePreferences.main.showTileAnimations;
        showTileClumps = WorkspacePreferences.main.showTileClumps;
        showDropTiles = WorkspacePreferences.main.showDropTiles;
        showNavMesh = WorkspacePreferences.main.showNavMesh;
        showSameTiles = WorkspacePreferences.main.showSameTiles;
        showEntities = WorkspacePreferences.main.showEntities;
        hideScratchCanvas = WorkspacePreferences.main.hideScratchSection;
        focusCanvasOnHover = WorkspacePreferences.main.focusCanvasOnHover;
    }

    public void RunScript(string script)
    {
        scriptManager.RunScript(script);
    }

    // Redraw literally everything that can be redrawn. This is very slow, so should only be done in initialization once, or maybe in one-off power scripts
    public void RedrawAll()
    {
        Redraw(new(RedrawFlag.All, RedrawTarget.All));
    }

    public void Redraw(RedrawData redrawData)
    {
        if (redrawData.redrawTarget == RedrawTarget.Map || redrawData.redrawTarget == RedrawTarget.All)
        {
            mapSectionsSC.Redraw(redrawData.redrawFlag);
        }
        if (redrawData.redrawTarget == RedrawTarget.Scratch || redrawData.redrawTarget == RedrawTarget.All)
        {
            scratchSectionsSC.Redraw(redrawData.redrawFlag);
        }
    }

    public void OnUndoRedo()
    {
        OnPropertyChanged(nameof(canSaveAll));
        OnPropertyChanged(nameof(canUndo));
        OnPropertyChanged(nameof(canRedo));
    }

    public void EditorEventHandler(EditorEvent editorEvent, StateComponent firer)
    {
        if (editorEvent == EditorEvent.SelectedTileChange && (firer as SectionsSC)?.isScratch != true)
        {
            QueueOnPropertyChanged(nameof(canAddZoneToSelection));
        }
        tileAnimationSC.EditorEventHandler(editorEvent, firer);
        tileClumpSC.EditorEventHandler(editorEvent, firer);
        selectedCellSC.EditorEventHandler(editorEvent);
    }

    public void SetDirty(DirtyFlag dirtyFlag)
    {
        if (dirtyFlag == DirtyFlag.Map)
        {
            mapSectionsSC.selectedMapSection.isDirty = true;
        }
        else if (dirtyFlag == DirtyFlag.Scratch)
        {
            scratchSectionsSC.selectedMapSection.isDirty = true;
        }
        else if (dirtyFlag == DirtyFlag.Tile)
        {
            tilesetSC.isDirty = true;
        }
        else if (dirtyFlag == DirtyFlag.TileAnimation)
        {
            tileAnimationSC.isDirty = true;
        }
        else if (dirtyFlag == DirtyFlag.TileClump)
        {
            tileClumpSC.isDirty = true;
        }
    }

    public bool ValidateBeforeSave() => ValidateBeforeSave(out _);

    // Entrance errors are non-blocking warnings so in-progress entrance work can still be saved
    public bool ValidateBeforeSave(out bool shownWarning)
    {
        shownWarning = false;

        if (tileClumpSC.tileClumps.HasDuplicate(tc => tc.name, out string? duplicateTileClumpName))
        {
            Prompt.ShowError($"Duplicate tile clump name: {duplicateTileClumpName}", "Validation failed");
            return false;
        }

        if (tileAnimationSC.tileAnimations.HasDuplicate(ta => ta.id, out int? duplicateTileAnimationId))
        {
            Prompt.ShowError($"Duplicate tile animation id: {duplicateTileAnimationId}", "Validation failed");
            return false;
        }

        List<string> entranceErrors = mapSectionsSC.GetEntranceLinkData().GetEntranceErrors();
        if (entranceErrors.Count > 0)
        {
            const int maxShown = 10;
            string moreText = entranceErrors.Count > maxShown ? $"\n\n...and {entranceErrors.Count - maxShown} more" : "";
            Prompt.ShowSelectableWarning($"Entrance validation errors (saving anyway):\n\n{string.Join("\n\n", entranceErrors.Take(maxShown))}{moreText}", "Entrance validation warning");
            shownWarning = true;
        }

        List<string> missingTileIdErrors = GetMissingTileIdErrors();
        if (missingTileIdErrors.Count > 0)
        {
            Prompt.ShowWarning($"References to non-existent tile ids (saving anyway):\n\n{string.Join("\n", missingTileIdErrors)}", "Tile validation warning");
            shownWarning = true;
        }

        return true;
    }

    public List<string> GetMissingTileIdErrors()
    {
        List<string> errors = [];
        bool Missing(int tileId) => !tileset.idToTile.ContainsKey(tileId);

        foreach (MapSection mapSection in GetAllSections())
        {
            int missingCells = mapSection.layers.Sum(layer => layer.tileGrid.Cast<int>().Count(Missing));
            if (missingCells > 0) errors.Add($"Section \"{mapSection.name}\": {missingCells} cell(s)");
        }

        int badAnims = tileAnimationSC.tileAnimations.Count(ta => ta.tileIds.Any(Missing));
        if (badAnims > 0) errors.Add($"{badAnims} tile animation(s) (\"ru\" fixes these)");

        int badClumps = tileClumpSC.tileClumps.Count(tc => tc.tileIds.Cast<int>().Any(Missing));
        if (badClumps > 0) errors.Add($"{badClumps} tile clump(s) (\"ru\" fixes these)");

        int badTileAboves = tileset.GetAllTiles().Count(t => t.tileAboveId != null && Missing(t.tileAboveId.Value));
        if (badTileAboves > 0) errors.Add($"{badTileAboves} tile above id(s) (\"ru\" fixes these)");

        return errors;
    }

    public void SaveAll()
    {
        if (!ValidateBeforeSave()) return;

        mapSectionsSC.Save(workspace, false);
        scratchSectionsSC.Save(workspace, false);
        tilesetSC.Save(workspace, false);
        tileAnimationSC.Save(workspace, false);
        tileClumpSC.Save(workspace, false);

        OnPropertyChanged(nameof(canSaveAll));
    }

    // Generally only used by scripts
    public void ForceSaveAll()
    {
        mapSectionsSC.Save(workspace, true);
        scratchSectionsSC.Save(workspace, true);
        tilesetSC.Save(workspace, true);
        tileAnimationSC.Save(workspace, true);
        tileClumpSC.Save(workspace, true);

        // When force saving, we generally don't care about setting dirty and undo state since they are for "power tool" operations,
        // and user should be aware their undo stack is being nuked. Were we not to do this, undo could get in a broken state.
        // Tile ids held by the clipboard and place/fill tools are dropped for the same reason, since these operations can delete or renumber tiles
        context.undoManager?.Nuke();
        SectionsSC.ClearClipboard();
        mapSectionsSC.ChangeToDefaultToolIfNotAlready();
        scratchSectionsSC.ChangeToDefaultToolIfNotAlready();
    }

    public void Export()
    {
        MapExportDialog dialog = new("Export map workspace", workspace.baseFolderPath.fullPath, WorkspacePreferences.main.lastExportPath, MapWorkspace.MapSectionFolderName,
            path => Exporter.GetExportFolderNameError(workspace.baseFolderPath.fullPath, path), showExportMode: true);

        if (dialog.ShowDialog() != true)
        {
            return;
        }

        WorkspacePreferences.main.lastExportPath = dialog.selectedPath;

        bool result = new Exporter(this, dialog.selectedPath, dialog.noTileset ? ExportOption.NoTileset : ExportOption.All).Export();
        if (!result)
        {
            return;
        }

        string message = $"Exported successfully to path:\n{dialog.selectedPath}";
        int unusedTileCount = GetRemovableUnusedTileCount();
        if (unusedTileCount > 100)
        {
            message += $"\n\nThere are {unusedTileCount} unused tiles. Consider running the \"ru\" script to remove them.";
        }

        OptionsDialog optionsDialog = new("Exported successfully", message, ["Open folder", "Close"]);
        optionsDialog.ShowDialog();
        if (optionsDialog.selectedButtonIndex == 0)
        {
            Prompt.OpenFolderInExplorer(dialog.selectedPath);
        }
    }

    public List<MapSection> GetAllSections()
    {
        List<MapSection> sections = [.. mapSectionsSC.mapSections, .. scratchSectionsSC.mapSections];
        return sections;
    }

    // If you need to get the parent along with the section, use this
    public List<(MapSection, SectionsSC)> GetAllSectionsWithSectionsSC()
    {
        List<(MapSection, SectionsSC)> sections = [];
        foreach (MapSection section in mapSectionsSC.mapSections)
        {
            sections.Add((section, mapSectionsSC));
        }
        foreach (MapSection section in scratchSectionsSC.mapSections)
        {
            sections.Add((section, scratchSectionsSC));
        }
        return sections;
    }

    public void ShowCenterCameraBounds()
    {
        if (selectedMode != MapEditorMode.EditTileData)
        {
            showCameraBounds = !showCameraBounds;
            showTopLeftCameraBounds = false;
            Redraw(RedrawData.ToolingAll);
        }
    }

    public void ShowBiggerCameraBounds()
    {
        if (selectedMode != MapEditorMode.EditTileData)
        {
            showBiggerCameraBounds = !showBiggerCameraBounds;
            Redraw(RedrawData.ToolingAll);
        }
    }

    public void ShowTopLeftCameraBounds()
    {
        if (selectedMode != MapEditorMode.EditTileData)
        {
            showTopLeftCameraBounds = !showTopLeftCameraBounds;
            showCameraBounds = false;
            Redraw(RedrawData.ToolingAll);
        }
    }

    public Dictionary<Tile, int> GetTileToCount()
    {
        Dictionary<Tile, int> tileToCount = [];
        foreach ((MapSection mapSection, SectionsSC sectionsSC) in GetAllSectionsWithSectionsSC())
        {
            foreach (MapSectionLayer layer in mapSection.layers)
            {
                for (int i = 0; i < layer.tileGrid.GetLength(0); i++)
                {
                    for (int j = 0; j < layer.tileGrid.GetLength(1); j++)
                    {
                        int tileId = layer.tileGrid[i, j];
                        if (tileId == 0) continue;
                        Tile tile = tileset.GetTileById(tileId);
                        if (!tileToCount.ContainsKey(tile))
                        {
                            tileToCount[tile] = 0;
                        }
                        tileToCount[tile]++;
                    }
                }
            }
        }
        return tileToCount;
    }

    public record JumpIterationNode((MapSection, SectionsSC) sectionAndSC, MapSectionLayer layer, int i, int j);

    public void JumpToPlaceUsingTileId(bool previous)
    {
        if (lastSelectedSectionsSC.selectedTileCoords.Count != 1)
        {
            Prompt.ShowMessage("Select a single tile");
            return;
        }

        int startI = lastSelectedSectionsSC.selectedTileCoords[0].i;
        int startJ = lastSelectedSectionsSC.selectedTileCoords[0].j;
        int tileId = lastSelectedSectionsSC.GetTopTileId(startI, startJ);
        if (tileId == Tile.TransparentTileId)
        {
            Prompt.ShowMessage("Selected tile is empty in the selected layers");
            return;
        }

        MapSection startMapSection = lastSelectedSectionsSC.selectedMapSection;
        MapSectionLayer startLayer = startMapSection.layers[lastSelectedSectionsSC.GetTopTileLayer(startI, startJ)];

        // Matches exclude the start cell; startInsertIndex is where it would sit in the ordered match list
        int startInsertIndex = 0;
        List<JumpIterationNode> matches = [];
        foreach ((MapSection mapSection, SectionsSC sectionsSC) in GetAllSectionsWithSectionsSC())
        {
            foreach (MapSectionLayer layer in mapSection.layers)
            {
                for (int i = 0; i < layer.tileGrid.GetLength(0); i++)
                {
                    for (int j = 0; j < layer.tileGrid.GetLength(1); j++)
                    {
                        if (mapSection == startMapSection && layer == startLayer && i == startI && j == startJ)
                        {
                            startInsertIndex = matches.Count;
                        }
                        else if (layer.tileGrid[i, j] == tileId)
                        {
                            matches.Add(new JumpIterationNode((mapSection, sectionsSC), layer, i, j));
                        }
                    }
                }
            }
        }

        if (matches.Count == 0)
        {
            Prompt.ShowMessage($"No other uses of tile id {tileId} found in any section");
            return;
        }

        int targetIndex = previous ? startInsertIndex - 1 : startInsertIndex;
        JumpIterationNode target = matches[(targetIndex + matches.Count) % matches.Count];

        context.ApplyCodeCommit(RedrawData.ToolingAll, [], () =>
        {
            lastSelectedSectionsSC = target.sectionAndSC.Item2;
            lastSelectedSectionsSC.selectedMapSection = target.sectionAndSC.Item1;
            lastSelectedSectionsSC.selectedMapSection.SelectLayerOnly(target.layer);
            lastSelectedSectionsSC.selectedTileCoords.Replace([new GridCoords(target.i, target.j)]);
        });
        lastSelectedSectionsSC.canvas.CenterScrollToPos(target.j * tileset.tileSize, target.i * tileset.tileSize);
    }
}
