#pragma warning disable CS8618
using Editor;
using Shared;
using System.ComponentModel;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;

namespace MapEditor;

public partial class MainWindow : Window
{
    State state;
    MapWorkspace workspace;
    bool alreadyConfirmedQuit;

    public MainWindow()
    {
        InitializeComponent();
    }

    public void Init(MapWorkspace workspace, EditorContext context)
    {
        Closing += new CancelEventHandler(OnClose);
        PreviewKeyDown += OnPreviewKeyDown;

        this.workspace = workspace;
        Title = $"Map Editor - {Config.main.workspacePath}";
        scriptTextBox.Text = WorkspacePreferences.main.lastMapScript ?? "";

        state = new State(context, workspace, mapCanvasControl, scratchCanvasControl);
        DataContext = state;

        state.OnPropertyChanged(null);
        state.RedrawAll();

        context.Init(state);

        clumpAnimTabControl.SizeChanged += (_, _) => UpdatePredefinedTagsFit();
        LayoutUpdated += (_, _) => FitCanvases();
    }

    const int MinCanvasHeight = 300;
    const int MinMapCanvasWidth = 400;
    const int MinScratchCanvasWidth = 200;

    // Shrinks the canvases (down to a minimum) when the page would otherwise need scrollbars, and grows them back when there's room.
    // Height is measured on the middle column since the side columns always match the visible height.
    // Width is measured on the canvas row since shrinking the canvases can't make the rows under it any narrower.
    void FitCanvases()
    {
        var mapCanvas = state.mapSectionsSC.canvas;
        var scratchCanvas = state.scratchSectionsSC.canvas;

        double extraHeight = middleColumn.DesiredSize.Height - mainScrollViewer.ViewportHeight;
        int newHeight = Math.Clamp((int)Math.Floor(mapCanvas.canvasHeight - extraHeight), MinCanvasHeight, UISizes.main.mapCanvasHeight);

        double sideColumnsWidth = mainContent.DesiredSize.Width - middleColumn.DesiredSize.Width;
        double extraWidth = sideColumnsWidth + canvasRow.DesiredSize.Width - mainScrollViewer.ViewportWidth;
        int maxMapWidth = UISizes.main.mapCanvasWidth;
        int maxScratchWidth = UISizes.main.scratchCanvasWidth;
        int newMapWidth;
        int newScratchWidth = scratchCanvas.canvasWidth;
        if (state.hideScratchCanvas)
        {
            newMapWidth = Math.Clamp((int)Math.Floor(mapCanvas.canvasWidth - extraWidth), MinMapCanvasWidth, maxMapWidth + maxScratchWidth + 20);
        }
        else
        {
            // Both shrink in proportion, so the map canvas stays the wider one
            int maxTotalWidth = maxMapWidth + maxScratchWidth;
            int totalWidth = Math.Clamp((int)Math.Floor(mapCanvas.canvasWidth + scratchCanvas.canvasWidth - extraWidth), MinMapCanvasWidth + MinScratchCanvasWidth, maxTotalWidth);
            newScratchWidth = Math.Max(totalWidth * maxScratchWidth / maxTotalWidth, MinScratchCanvasWidth);
            newMapWidth = totalWidth - newScratchWidth;
        }

        if (newHeight == mapCanvas.canvasHeight && newMapWidth == mapCanvas.canvasWidth && newScratchWidth == scratchCanvas.canvasWidth) return;

        mapCanvas.ChangeCanvasSize(newMapWidth, newHeight);
        scratchCanvas.ChangeCanvasSize(newScratchWidth, newHeight);
        state.OnPropertyChanged(nameof(state.mapCanvasWidth));
        state.OnPropertyChanged(nameof(state.scratchCanvasWidth));
    }

    const double MinClumpAnimTabHeight = 150;
    double predefinedTagsHeight;
    Window? predefinedTagsWindow;

    // Swaps the predefined tile tags list for a button when showing it would squeeze the tile clumps/animations tabs too much
    void UpdatePredefinedTagsFit()
    {
        if (!clumpAnimTabControl.IsVisible) return;
        bool shown = predefinedTagsPanel.Visibility == Visibility.Visible;
        if (shown)
        {
            predefinedTagsHeight = predefinedTagsPanel.ActualHeight;
        }
        double tabHeightWithTags = clumpAnimTabControl.ActualHeight - (shown ? 0 : predefinedTagsHeight);
        bool fits = tabHeightWithTags >= MinClumpAnimTabHeight;
        if (fits == shown) return;

        predefinedTagsPanel.Visibility = fits ? Visibility.Visible : Visibility.Collapsed;
        showPredefinedTagsButton.Visibility = fits ? Visibility.Collapsed : Visibility.Visible;
    }

    private void OnShowPredefinedTagsClick(object sender, RoutedEventArgs e)
    {
        if (predefinedTagsWindow != null)
        {
            predefinedTagsWindow.Activate();
            return;
        }

        Point topRight = showPredefinedTagsButton.PointToScreen(new Point(showPredefinedTagsButton.ActualWidth, 0));
        if (PresentationSource.FromVisual(this)?.CompositionTarget is { } target)
        {
            topRight = target.TransformFromDevice.Transform(topRight);
        }

        // Not modal and not activated, so the editor keeps focus and hotkeys while it's open
        predefinedTagsWindow = new Window
        {
            Title = "Predefined Tile Tags",
            Owner = this,
            WindowStyle = WindowStyle.ToolWindow,
            ShowInTaskbar = false,
            ShowActivated = false,
            SizeToContent = SizeToContent.WidthAndHeight,
            MinWidth = 200,
            MaxHeight = SystemParameters.WorkArea.Height,
            WindowStartupLocation = WindowStartupLocation.Manual,
            Left = topRight.X + 5,
            Top = topRight.Y,
            Content = new TextBox
            {
                Text = state.tileTags,
                IsReadOnly = true,
                Margin = new Thickness(5),
                VerticalScrollBarVisibility = ScrollBarVisibility.Auto,
            },
        };
        predefinedTagsWindow.Closed += (_, _) => predefinedTagsWindow = null;
        predefinedTagsWindow.Show();
        Rect workArea = SystemParameters.WorkArea;
        predefinedTagsWindow.Top = Math.Max(workArea.Top, Math.Min(predefinedTagsWindow.Top, workArea.Bottom - predefinedTagsWindow.ActualHeight));
    }

    private void OnPreviewKeyDown(object sender, KeyEventArgs e)
    {
        if (!Helpers.FocusedElementAllowsGlobalHotkeys(this, e))
        {
            return;
        }

        Key key = e.Key;

        if (key == Key.Z)
        {
            if (Helpers.ControlHeld())
            {
                state.undoManager?.ApplyUndo();
            }
        }
        else if (key == Key.Y)
        {
            if (Helpers.ControlHeld())
            {
                state.undoManager?.ApplyRedo();
            }
        }
        else if (key == Key.F1)
        {
            state.ChangeModeCommit(MapEditorMode.PaintTile);
        }
        else if (key == Key.F2)
        {
            state.ChangeModeCommit(MapEditorMode.EditTileData);
        }
        else if (key == Key.F3)
        {
            state.ChangeModeCommit(MapEditorMode.EditEntity);
        }
        else if (key == Key.K && !Helpers.ControlHeld() && !Helpers.ShiftHeld() && !Helpers.AltHeld())
        {
            state.focusCanvasOnHover = !state.focusCanvasOnHover;
        }
    }

    public void OnRunScriptClick(object sender, RoutedEventArgs e)
    {
        state.RunScript(scriptTextBox.Text);
    }

    private void OnShowScriptsClick(object sender, RoutedEventArgs e)
    {
        state.ShowScripts();
    }

    private void OnSnapToGridCoordsClick(object sender, RoutedEventArgs e)
    {
        state.SnapToZone([]);
    }

    private void OnClose(object? sender, CancelEventArgs e)
    {
        if (state.canSaveAll && !alreadyConfirmedQuit)
        {
            MessageBoxResult result = Prompt.ShowExitConfirmPrompt();
            if (result != MessageBoxResult.Yes)
            {
                e.Cancel = true;
                return;
            }
        }

        if (!string.IsNullOrEmpty(state.mapSectionsSC.selectedMapSection?.name))
        {
            WorkspacePreferences.main.lastMapSection = state.mapSectionsSC.selectedMapSection.name;
            WorkspacePreferences.main.lastMapSectionZoom = state.mapSectionsSC.zoom;
            WorkspacePreferences.main.lastMapCanvasScrollX = state.mapSectionsSC.scrollX;
            WorkspacePreferences.main.lastMapCanvasScrollY = state.mapSectionsSC.scrollY;
        }

        if (!string.IsNullOrEmpty(state.scratchSectionsSC.selectedMapSection?.name))
        {
            WorkspacePreferences.main.lastScratchSection = state.scratchSectionsSC.selectedMapSection.name;
            WorkspacePreferences.main.lastScratchCanvasZoom = state.scratchSectionsSC.zoom;
            WorkspacePreferences.main.lastScratchCanvasScrollX = state.scratchSectionsSC.scrollX;
            WorkspacePreferences.main.lastScratchCanvasScrollY = state.scratchSectionsSC.scrollY;
        }

        // CONFIG BOOKMARK (SAVE)

        WorkspacePreferences.main.lastMapScript = scriptTextBox.Text;
        WorkspacePreferences.main.lastMode = (int)state.selectedMode;

        WorkspacePreferences.main.showGrid = state.showGrid;
        WorkspacePreferences.main.showEntities = state.showEntities;
        WorkspacePreferences.main.showTileHitboxes = state.showTileHitboxes;
        WorkspacePreferences.main.showTileZIndices = state.showTileZIndices;
        WorkspacePreferences.main.showTileAnimations = state.showTileAnimations;
        WorkspacePreferences.main.showTileClumps = state.showTileClumps;
        WorkspacePreferences.main.showDropTiles = state.showDropTiles;
        WorkspacePreferences.main.showNavMesh = state.showNavMesh;
        WorkspacePreferences.main.showSameTiles = state.showSameTiles;
        WorkspacePreferences.main.hideScratchSection = state.hideScratchCanvas;
        WorkspacePreferences.main.mapCanvasMagentaBgColor = state.mapSectionsSC.magentaBgColor;
        WorkspacePreferences.main.scratchCanvasMagentaBgColor = state.scratchSectionsSC.magentaBgColor;
        WorkspacePreferences.main.lastSelectedMapLayerIndices = state.lastSelectedSectionsSC.selectedMapSection.layers.Select(
            (value, index) => new { value, index }).Where(vi => vi.value.isSelected).Select(vi => vi.index).ToList();
        WorkspacePreferences.main.showUnselectedMapLayers = state.mapSectionsSC.showUnselectedLayers;
        WorkspacePreferences.main.unselectedMapLayersBelowSelected = state.mapSectionsSC.unselectedLayersBelowSelected;
        WorkspacePreferences.main.focusCanvasOnHover = state.focusCanvasOnHover;
    }

    private void ScrollIntoViewHandler(object sender, SelectionChangedEventArgs e)
    {
        var listBox = sender as ListBox;
        if (listBox?.SelectedItem != null)
        {
            listBox.ScrollIntoView(listBox.SelectedItem);
        }
    }

    private void ScrollIntoViewHandlerInTab(object sender, SelectionChangedEventArgs e)
    {
        ScrollIntoViewHandler(sender, e);
        var control = sender as FrameworkElement;
        var tabItem = FindParent<TabItem>(control!);
        if (tabItem != null)
        {
            // Set the TabItem as the selected tab
            clumpAnimTabControl.SelectedItem = tabItem;
        }
    }

    private void OnInstanceListClick(object sender, MouseButtonEventArgs e)
    {
        if (sender is not ListBox listBox) return;
        if (ItemsControl.ContainerFromElement(listBox, (DependencyObject)e.OriginalSource) is not ListBoxItem { DataContext: Instance instance }) return;

        state.mapSectionsSC.canvas.CenterScrollToPos(instance.pos.x, instance.pos.y);
    }

    private T FindParent<T>(FrameworkElement child) where T : FrameworkElement
    {
        var parent = child.Parent;
        while (parent != null && !(parent is T))
        {
            parent = (parent as FrameworkElement)?.Parent;
        }
        return (parent as T)!;
    }

    private void OnUndoClick(object sender, RoutedEventArgs e)
    {
        state.undoManager?.ApplyUndo();
    }

    private void OnRedoClick(object sender, RoutedEventArgs e)
    {
        state.undoManager?.ApplyRedo();
    }

    private void OnSaveAllClick(object sender, RoutedEventArgs e)
    {
        state.SaveAll();
    }

    private void OnExportClick(object sender, RoutedEventArgs e)
    {
        state.Export();
    }

    public bool AutoExport(string exportPath)
    {
        string? folderNameError = Exporter.GetExportFolderNameError(workspace.baseFolderPath.fullPath, exportPath);
        if (folderNameError != null)
        {
            Prompt.ShowError(folderNameError);
            return false;
        }
        if (!BaseStartupFactory.CreateExportFolderIfMissing(exportPath)) return false;
        return new Exporter(state, exportPath, ExportOption.All).Export();
    }

    private void OnAddLayerClick(object sender, RoutedEventArgs e)
    {
        state.mapSectionsSC.AddLayerCommit();
    }

    private void OnSelectLayerClick(object sender, RoutedEventArgs e)
    {
        if ((sender as Button)?.DataContext is MapSectionLayer layer)
        {
            state.mapSectionsSC.SelectLayerCommit(layer);
        }
    }

    private void OnMoveLayerDownClick(object sender, RoutedEventArgs e)
    {
        if ((sender as Button)?.DataContext is MapSectionLayer layer)
        {
            state.mapSectionsSC.MoveLayerCommit(layer, -1);
        }
    }

    private void OnMoveLayerUpClick(object sender, RoutedEventArgs e)
    {
        if ((sender as Button)?.DataContext is MapSectionLayer layer)
        {
            state.mapSectionsSC.MoveLayerCommit(layer, 1);
        }
    }

    private void OnRemoveLayerClick(object sender, RoutedEventArgs e)
    {
        if ((sender as Button)?.DataContext is MapSectionLayer layer)
        {
            state.mapSectionsSC.RemoveLayerCommit(state.mapSectionsSC.selectedMapSection.layers.IndexOf(layer));
        }
    }

    private void OnAddMapSectionClick(object sender, RoutedEventArgs e)
    {
        state.mapSectionsSC.AddMapSectionCommit();
    }

    private void OnImportMapSectionClick(object sender, RoutedEventArgs e)
    {
        state.mapSectionsSC.ImportMapSection();
    }

    private void OnAddScratchSectionClick(object sender, RoutedEventArgs e)
    {
        state.scratchSectionsSC.AddMapSectionCommit();
    }

    private void OnImportScratchSectionClick(object sender, RoutedEventArgs e)
    {
        state.scratchSectionsSC.ImportMapSection();
    }

    private void OnAddInstanceClick(object sender, RoutedEventArgs e)
    {
        state.mapSectionsSC.ToggleAddInstanceMode();
    }

    void OnGoToExitClick(object sender, RoutedEventArgs e)
    {
        state.JumpToLinkedEntrance(false);
    }

    void OnSetIndoorMappingClick(object sender, RoutedEventArgs e)
    {
        state.mapSectionsSC.SetIndoorMappingFromSelectionCommit();
    }

    void OnClearIndoorMappingClick(object sender, RoutedEventArgs e)
    {
        state.mapSectionsSC.ClearIndoorMappingCommit();
    }

    private void OnAddZoneClick(object sender, RoutedEventArgs e)
    {
        state.mapSectionsSC.AddZoneFromSelectionCommit();
    }

    private void OnCopySelectedGridCoordsClick(object sender, RoutedEventArgs e)
    {
        state.selectedCellSC.CopySelectedGridCoordsToClipboard();
    }
    
    private void OnAddTileAnimationClick(object sender, RoutedEventArgs e)
    {
        state.tileAnimationSC.AddTileAnimationCommit();
    }

    private void OnRemoveTileAnimationClick(object sender, RoutedEventArgs e)
    {
        state.tileAnimationSC.RemoveTileAnimationCommit();
    }

    private void OnAddTileClumpClick(object sender, RoutedEventArgs e)
    {
        state.tileClumpSC.AddTileClumpCommit();
    }

    private void OnRemoveTileClumpClick(object sender, RoutedEventArgs e)
    {
        state.tileClumpSC.RemoveTileClumpCommit();
    }

    private void OnSortTileClumpClick(object sender, RoutedEventArgs e)
    {
        state.tileClumpSC.SortTileClumpCommit();
    }

    private void OnAddTcSubsectionClick(object sender, RoutedEventArgs e)
    {
        state.tileClumpSC.AddTileClumpSubsectionCommit();
    }

    private void OnRemoveTcSubsectionClick(object sender, RoutedEventArgs e)
    {
        state.tileClumpSC.RemoveTileClumpSubsectionCommit();
    }

    private void OnBrowseWorkspaceClick(object sender, RoutedEventArgs e)
    {
        Prompt.OpenFolderInExplorer(Config.main.workspacePath);
    }

    private void OnRecentWorkspaceClick(object sender, RoutedEventArgs e)
    {
        if (sender is not MenuItem { Header: string selectedWorkspace }) return;

        if (Config.main.workspacePath == selectedWorkspace)
        {
            Prompt.ShowError("You are already in this workspace.");
            return;
        }

        if (state.canSaveAll)
        {
            MessageBoxResult result = Prompt.ShowExitConfirmPrompt();
            if (result != MessageBoxResult.Yes)
            {
                return;
            }
        }

        alreadyConfirmedQuit = true;

        Helpers.RestartApplication(LaunchArgs.WorkspaceArgPrefix + selectedWorkspace);
    }

    private void OnChangeWorkspaceClick(object sender, RoutedEventArgs e)
    {
        if (state.canSaveAll)
        {
            MessageBoxResult result = Prompt.ShowExitConfirmPrompt();
            if (result != MessageBoxResult.Yes)
            {
                return;
            }
        }

        alreadyConfirmedQuit = true;

        Helpers.RestartApplication(LaunchArgs.OpenWorkspaceArg);
    }

    private void OnNewWorkspaceClick(object sender, RoutedEventArgs e)
    {
        if (state.canSaveAll)
        {
            MessageBoxResult result = Prompt.ShowExitConfirmPrompt();
            if (result != MessageBoxResult.Yes)
            {
                return;
            }
        }

        alreadyConfirmedQuit = true;

        Helpers.RestartApplication(LaunchArgs.NewWorkspaceArg);
    }

    private void OnReloadWorkspaceClick(object sender, RoutedEventArgs e)
    {
        if (state.canSaveAll)
        {
            MessageBoxResult result = Prompt.ShowExitConfirmPrompt();
            if (result != MessageBoxResult.Yes)
            {
                return;
            }
        }

        alreadyConfirmedQuit = true;

        Helpers.RestartApplication();
    }

    private void OnCheckVersionClick(object sender, RoutedEventArgs e)
    {
        Prompt.ShowMessage("Your map editor version is: " + Versions.EditorVersion);
    }

    private void OnSectionPropertiesClick(object sender, RoutedEventArgs e)
    {
        MapSection mapSection = state.mapSectionsSC.selectedMapSection;
        SectionPropertiesDialog dialog = new(mapSection);
        if (dialog.ShowDialog() != true) return;

        bool isMain = mapSection.name == "main";
        state.mapSectionsSC.DirtyRedraw(() =>
        {
            mapSection.defaultMusicName = dialog.musicKey;
            mapSection.isGamblingGame = dialog.isGamblingGame;
            mapSection.isHighStakesGamblingGame = dialog.isHighStakesGamblingGame;
            mapSection.hearsMasterSwordPullMusic = dialog.hearsMasterSwordPullMusic;
            mapSection.allowsFlute = dialog.allowsFlute;
            mapSection.blackPastEdges = dialog.blackPastEdges;
            if (!isMain) mapSection.mainSectionChildPos = dialog.mainSectionChildPos;
        });
    }

    private void OnMapPropertiesClick(object sender, RoutedEventArgs e)
    {
        MapModel? mapModel = MapPropertiesDialog.ReadMapModel(workspace);
        if (mapModel == null) return;
        new MapPropertiesDialog(workspace, mapModel).ShowDialog();
    }

    private void OnResizeMapSectionClick(object sender, RoutedEventArgs e)
    {         
        ResizeMapDialog dialog = new ResizeMapDialog("Resize map section", state.mapSectionsSC);
        if (dialog.ShowDialog() == true)
        {
            state.mapSectionsSC.ResizeMapSectionCommit(dialog.rows, dialog.cols, dialog.fromTopLeft);
        }
    }

    private void OnResizeScratchSectionClick(object sender, RoutedEventArgs e)
    {
        ResizeMapDialog dialog = new ResizeMapDialog("Resize scratch section", state.scratchSectionsSC);
        if (dialog.ShowDialog() == true)
        {
            state.scratchSectionsSC.ResizeMapSectionCommit(dialog.rows, dialog.cols, dialog.fromTopLeft);
        }
    }

    private void OnDebugClick(object sender, RoutedEventArgs e)
    {
        Prompt.ShowMessage("Debug button done");
    }
}
