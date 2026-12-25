#pragma warning disable CS8618
using Editor;
using Shared;
using System.ComponentModel;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;

namespace SpriteEditor;

public partial class MainWindow : Window
{
    public State state;
    SpriteWorkspace workspace;
    bool alreadyConfirmedQuit;

    public static int animFrameIndex = 0;
    public static double animTime = 0;
    public static double animMsPerFrame = 16.66;
    public static bool isAnimPlaying;

    public MainWindow()
    {
        InitializeComponent();
    }

    public void Init(SpriteWorkspace workspace, EditorContext context)
    {
        Closing += new CancelEventHandler(OnClose);
        PreviewKeyDown += OnPreviewKeyDown;
        
        spriteCanvasControl.AnimateAction = UpdateAnimation;
        
        this.workspace = workspace;
        Title = $"Sprite Editor - {Config.main.workspacePath}";
        scriptTextBox.Text = WorkspacePreferences.main.lastScript ?? "";

        state = new State(context, workspace, spriteCanvasControl, spritesheetCanvasControl, ScrollToFrame);
        DataContext = state;
        
        state.OnPropertyChanged(null);
        state.Redraw(RedrawData.All);

        context.Init(state);

        LayoutUpdated += (_, _) =>
        {
            FitCanvasWidths();
            FitCanvasHeight(state.spriteCanvas, hitboxesScrollViewer, UISizes.main.spriteCanvasHeight);
            FitCanvasHeight(state.spritesheetCanvas, framesScrollViewer, UISizes.main.spritesheetCanvasHeight);
        };
    }

    const int MinCanvasHeight = 300;
    const double MinListHeight = 200;
    const double RoomBelowCanvas = 500;
    const int MinTotalCanvasWidth = 900;

    // Shrinks both canvases in proportion (down to a minimum) so the columns fit the window's width, and grows them back when there's room
    void FitCanvasWidths()
    {
        const double canvasBorders = 2;
        double spritesheetExtras = canvasBorders + SystemParameters.VerticalScrollBarWidth;
        double columnsWidth = mainScrollViewer.ViewportWidth - spritesColumn.DesiredSize.Width;

        int maxTotalWidth = UISizes.main.spriteCanvasWidth + UISizes.main.spritesheetCanvasWidth;
        int totalWidth = Math.Clamp((int)Math.Floor(columnsWidth - canvasBorders - spritesheetExtras), MinTotalCanvasWidth, maxTotalWidth);
        int spriteWidth = totalWidth * UISizes.main.spriteCanvasWidth / maxTotalWidth;
        int spritesheetWidth = totalWidth - spriteWidth;

        state.spriteCanvas.ChangeCanvasSize(spriteWidth, state.spriteCanvas.canvasHeight);
        state.spritesheetCanvas.ChangeCanvasSize(spritesheetWidth, state.spritesheetCanvas.canvasHeight);

        // Any width left over goes to the sprite column, since drawbox rows can be wider than its canvas
        spritesheetColumn.MaxWidth = spritesheetWidth + spritesheetExtras;
        spriteColumn.MaxWidth = Math.Max(spriteWidth + canvasBorders, columnsWidth - spritesheetColumn.MaxWidth);
    }

    // Shrinks a canvas (down to a minimum) so the list below it keeps a usable height, and grows it back when there's room.
    // On short windows (i.e. 1080p) the canvas gets at most 60% of the height, on taller ones it only has to leave a fixed room below it.
    void FitCanvasHeight(BaseCanvas canvas, FrameworkElement listBelow, int maxHeight)
    {
        if (!listBelow.IsVisible) return;
        double viewportHeight = mainScrollViewer.ViewportHeight;
        maxHeight = Math.Clamp((int)Math.Max(viewportHeight * 0.6, viewportHeight - RoomBelowCanvas), MinCanvasHeight, maxHeight);
        double missingHeight = MinListHeight - listBelow.ActualHeight;
        int newHeight = Math.Clamp((int)Math.Floor(canvas.canvasHeight - missingHeight), MinCanvasHeight, maxHeight);
        canvas.ChangeCanvasSize(canvas.canvasWidth, newHeight);
    }

    private void OnPlayClick(object sender, RoutedEventArgs e)
    {
        ToggleAnimationPlaying();
    }

    public void ToggleAnimationPlaying()
    {
        if (!isAnimPlaying)
        {
            state.spriteCanvas.StartAnimation();
            isAnimPlaying = true;
            playButton.Content = "Stop";
        }
        else
        {
            state.spriteCanvas.StopAnimation();
            isAnimPlaying = false;
            playButton.Content = "Play";
        }
    }

    public void UpdateAnimation(double currentTimeMs)
    {
        if (state.selectedSprite.frames.Count == 0) return;
        animTime += (currentTimeMs / 1000.0);
        if (animFrameIndex >= state.selectedSprite.frames.Count) animFrameIndex = 0;
        double cutoffTime = state.selectedSprite.frames[animFrameIndex].duration / 60.0;
        if (animTime >= cutoffTime)
        {
            animFrameIndex++;
            if (animFrameIndex >= state.selectedSprite.frames.Count)
            {
                animFrameIndex = 0;
                if (state.selectedSprite.wrapMode == WrapMode.Once)
                {
                    animTime = 0;
                    ToggleAnimationPlaying();
                    state.spriteCanvas.InvalidateImage();
                    return;
                }
            }
            animTime -= cutoffTime;
            state.spriteCanvas.InvalidateImage();
        }
    }

    public void ScrollToFrame(Frame frame)
    {
        var container = framesItemsControl.ItemContainerGenerator.ContainerFromItem(frame) as FrameworkElement;
        if (container != null)
        {
            container.BringIntoView();
        }
    }

    private void OnPreviewKeyDown(object sender, KeyEventArgs e)
    {
        if (!Helpers.FocusedElementAllowsGlobalHotkeys(this, e))
        {
            return;
        }

        Key key = e.Key;

        if (key == Key.Q)
        {
            state.SelectPrevFrameCommit();
        }
        else if (key == Key.E)
        {
            state.SelectNextFrameCommit();
        }
        else if (key == Key.Z)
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
        else if (key == Key.P)
        {
            ToggleAnimationPlaying();
        }
    }

    private void ScrollIntoViewHandler(object sender, SelectionChangedEventArgs e)
    {
        var listBox = sender as ListBox;
        if (listBox?.SelectedItem != null)
        {
            listBox.ScrollIntoView(listBox.SelectedItem);
        }
    }

    private void OnClose(object? sender, CancelEventArgs e)
    {
        if ((state.canSave || state.canSaveAll) && !alreadyConfirmedQuit)
        {
            MessageBoxResult result = Prompt.ShowExitConfirmPrompt();
            if (result != MessageBoxResult.Yes)
            {
                e.Cancel = true;
                return;
            }
        }

        // CONFIG BOOKMARK (SAVE)

        WorkspacePreferences.main.lastSpriteFilter = state.spriteFilterText;
        WorkspacePreferences.main.lastSpriteName = state.selectedSprite?.name ?? "";
        WorkspacePreferences.main.lastBoxTagFilter = state.boxTagFilter;
        WorkspacePreferences.main.lastHideGizmos = state.hideGizmos;
        WorkspacePreferences.main.lastScript = scriptTextBox.Text;
    }

    public void OnRunScriptClick(object sender, RoutedEventArgs e)
    {
        state.RunScript(scriptTextBox.Text);
    }

    private void OnReloadSpritesheetClick(object sender, RoutedEventArgs e)
    {
        state.ReloadSelectedSpriteSpritesheets();
    }

    private void OnOpenSpritesheetInImageEditorClick(object sender, RoutedEventArgs e)
    {
        if (state.selectedSprite == null) return;
        Prompt.OpenFileInImageEditor(state.selectedSpritesheet.filePath);
    }

    private void OnOpenSpritesheetsFolderClick(object sender, RoutedEventArgs e)
    {
        if (state.selectedSprite == null) return;
        Prompt.OpenFolderInExplorer(System.IO.Path.GetDirectoryName(state.selectedSpritesheet.filePath.fullPath) ?? "");
    }

    private void OnShowScriptsClick(object sender, RoutedEventArgs e)
    {
        state.ShowScripts();
    }

    public void OnAddSpriteClick(object sender, RoutedEventArgs e)
    {
        AddSpriteDialog dialog = new(state.spritesheetNames, state.selectedSprite.spritesheetName);
        if (dialog.ShowDialog() == true)
        {
            state.AddSpriteCommit(dialog.spriteName, dialog.spritesheetName);
        }
    }

    private void OnUndoClick(object sender, RoutedEventArgs e)
    {
        state.undoManager?.ApplyUndo();
    }

    private void OnRedoClick(object sender, RoutedEventArgs e)
    {
        state.undoManager?.ApplyRedo();
    }

    private void OnDebugClick(object sender, RoutedEventArgs e)
    {
        Prompt.ShowMessage("Debug button done");
    }

    private void OnSaveAllClick(object sender, RoutedEventArgs e)
    {
        state.SaveAll();
    }

    private void OnExportClick(object sender, RoutedEventArgs e)
    {
        string? exportPath = SelectExportPath();
        if (exportPath == null) return;

        WorkspacePreferences.main.lastExportPath = exportPath;

        if (!new Exporter(state, exportPath).Export())
        {
            return;
        }

        OptionsDialog optionsDialog = new("Exported successfully", $"Exported successfully to path:\n{exportPath}", ["Open folder", "Close"]);
        optionsDialog.ShowDialog();
        if (optionsDialog.selectedButtonIndex == 0)
        {
            Prompt.OpenFolderInExplorer(exportPath);
        }
    }

    // Null if cancelled
    string? SelectExportPath()
    {
        string lastExportPath = WorkspacePreferences.main.lastExportPath;
        string? mapWorkspacePath = Exporter.GetMapWorkspacePath(workspace);
        if (mapWorkspacePath != null)
        {
            MapExportDialog mapDialog = new("Export map sprites", mapWorkspacePath, lastExportPath, SpriteWorkspace.SpriteFolderName,
                path => Exporter.GetExportFolderNameError(workspace, path), showExportMode: false);
            return mapDialog.ShowDialog() == true ? mapDialog.selectedPath : null;
        }

        // No saved path key, since the export path is remembered per workspace rather than app-wide
        SelectFileFolderDialog dialog = new(false, "Select folder to export to", "", "Export folder path", "",
            customValidator: path => Exporter.GetExportFolderNameError(workspace, path) ?? "",
            defaultPath: lastExportPath.IsSet() ? lastExportPath : ExportFolderGuard.defaultAssetsPath, allowCreateIfNotExists: true);
        return dialog.ShowDialog() == true ? dialog.selectedPath : null;
    }

    public bool AutoExport(string exportPath)
    {
        string? folderNameError = Exporter.GetExportFolderNameError(workspace, exportPath);
        if (folderNameError != null)
        {
            Prompt.ShowError(folderNameError);
            return false;
        }
        if (!BaseStartupFactory.CreateExportFolderIfMissing(exportPath)) return false;
        return new Exporter(state, exportPath).Export();
    }

    private void OnBulkDurationApplyClick(object sender, RoutedEventArgs e)
    {
        state.ApplyBulkDurationCommit();
    }

    public void OnAddGlobalHitboxClick(object sender, RoutedEventArgs e)
    {
        state.AddGlobalHitboxCommit();
    }

    public void OnSelectGlobalHitboxClick(object sender, RoutedEventArgs e)
    {
        if ((sender as Button)?.DataContext is Hitbox hitbox)
        {
            state.SelectGlobalHitboxCommit(hitbox);
            state.spriteCanvas.Focus();
        }
    }

    public void OnMoveGlobalHitboxUpClick(object sender, RoutedEventArgs e)
    {
        if ((sender as Button)?.DataContext is Hitbox hitbox)
        {
            state.MoveGlobalHitboxCommit(hitbox, -1);
            state.spriteCanvas.Focus();
        }
    }

    public void OnMoveGlobalHitboxDownClick(object sender, RoutedEventArgs e)
    {
        if ((sender as Button)?.DataContext is Hitbox hitbox)
        {
            state.MoveGlobalHitboxCommit(hitbox, 1);
            state.spriteCanvas.Focus();
        }
    }

    public void OnRemoveGlobalHitboxClick(object sender, RoutedEventArgs e)
    {
        if ((sender as Button)?.DataContext is Hitbox hitbox)
        {
            state.RemoveGlobalHitboxCommit(hitbox);
        }
    }

    public void OnAddFrameHitboxClick(object sender, RoutedEventArgs e)
    {
        state.AddFrameHitboxCommit();
        state.spriteCanvas.Focus();
    }

    public void OnAddFrameDrawboxClick(object sender, RoutedEventArgs e)
    {
        string lastSpritesheet = WorkspacePreferences.main.lastDrawboxSpritesheet;
        string preselectedSpritesheet = state.spritesheets.Any(s => s.name == lastSpritesheet) ? lastSpritesheet : state.selectedSprite.spritesheetName;
        SetDrawboxDialog setDrawboxDialog = new(state.spritesheets, preselectedSpritesheet, null);
        if (setDrawboxDialog.ShowDialog() == true)
        {
            WorkspacePreferences.main.lastDrawboxSpritesheet = setDrawboxDialog.spritesheetName;
            state.AddFrameDrawboxCommit(setDrawboxDialog.spritesheetName, setDrawboxDialog.rect);
            state.spriteCanvas.Focus();
        }
    }

    public void OnEditFrameDrawboxClick(object sender, RoutedEventArgs e)
    {
        if ((sender as Button)?.DataContext is Drawbox drawbox)
        {
            SetDrawboxDialog setDrawboxDialog = new(state.spritesheets, drawbox.spritesheetName, drawbox);
            if (setDrawboxDialog.ShowDialog() == true)
            {
                WorkspacePreferences.main.lastDrawboxSpritesheet = setDrawboxDialog.spritesheetName;
                state.EditFrameDrawboxCommit(drawbox, setDrawboxDialog.spritesheetName, setDrawboxDialog.rect);
            }
        }
    }

    public void OnCopyToAllFramesDrawboxClick(object sender, RoutedEventArgs e)
    {
        if ((sender as Button)?.DataContext is Drawbox drawbox)
        {
            state.CopyToAllFramesDrawboxCommit(drawbox);
        }
    }

    public void OnSelectFrameHitboxClick(object sender, RoutedEventArgs e)
    {
        if ((sender as Button)?.DataContext is Hitbox hitbox)
        {
            state.SelectFrameHitboxCommit(hitbox);
            state.spriteCanvas.Focus();
        }
    }

    public void OnRemoveFrameHitboxClick(object sender, RoutedEventArgs e)
    {
        if ((sender as Button)?.DataContext is Hitbox hitbox)
        {
            state.RemoveFrameHitboxCommit(hitbox);
        }
    }

    public void OnSelectFrameDrawboxClick(object sender, RoutedEventArgs e)
    {
        if ((sender as Button)?.DataContext is Drawbox drawbox)
        {
            state.SelectFrameDrawboxCommit(drawbox);
            state.spriteCanvas.Focus();
        }
    }

    public void OnRemoveFrameDrawboxClick(object sender, RoutedEventArgs e)
    {
        if ((sender as Button)?.DataContext is Drawbox drawbox)
        {
            state.RemoveFrameDrawboxCommit(drawbox);
        }
    }

    public void OnSelectPOIClick(object sender, RoutedEventArgs e)
    {
        if ((sender as Button)?.DataContext is POI poi)
        {
            state.SelectPOICommit(poi);
            state.spriteCanvas.Focus();
        }
    }

    public void OnAddFramePOIClick(object sender, RoutedEventArgs e)
    {
        state.addPOIMode = true;
    }

    public void OnRemovePOIClick(object sender, RoutedEventArgs e)
    {
        if ((sender as Button)?.DataContext is POI poi)
        {
            state.RemovePOICommit(poi);
        }
    }

    private void OnSelectFrameClick(object sender, RoutedEventArgs e)
    {
        if ((sender as Button)?.DataContext is Frame frame)
        {
            state.SelectFrameCommit(frame);
            state.spriteCanvas.Focus();
        }
    }

    private void OnMoveFrameUpClick(object sender, RoutedEventArgs e)
    {
        if ((sender as Button)?.DataContext is Frame frame)
        {
            state.MoveFrameUpCommit(frame);
        }
    }

    private void OnMoveFrameDownClick(object sender, RoutedEventArgs e)
    {
        if ((sender as Button)?.DataContext is Frame frame)
        {
            state.MoveFrameDownCommit(frame);
        }
    }

    private void OnCopyFrameDownClick(object sender, RoutedEventArgs e)
    {
        if ((sender as Button)?.DataContext is Frame frame)
        {
            state.CopyFrameDownCommit(frame);
        }
    }

    private void OnMoveFrameToTopClick(object sender, RoutedEventArgs e)
    {
        if ((sender as Button)?.DataContext is Frame frame)
        {
            state.MoveFrameToTopCommit(frame);
        }
    }

    private void OnMoveFrameToBottomClick(object sender, RoutedEventArgs e)
    {
        if ((sender as Button)?.DataContext is Frame frame)
        {
            state.MoveFrameToBottomCommit(frame);
        }
    }

    private void OnChangeFrameRectClick(object sender, RoutedEventArgs e)
    {
        if ((sender as Button)?.DataContext is Frame frame)
        {
            var changeRectDialog = new ChangeRectDialog(frame.rect.ToModel());
            if (changeRectDialog.ShowDialog() == true)
            {
                state.OnChangeFrameRectClick(frame, changeRectDialog.X1, changeRectDialog.Y1, changeRectDialog.X2, changeRectDialog.Y2);
            }
        }
    }

    private void OnRecomputeFrameRectClick(object sender, RoutedEventArgs e)
    {
        if ((sender as Button)?.DataContext is Frame frame)
        {
            state.RecomputeFrameRectCommit(frame);
        }
    }

    private void OnDeleteFrameClick(object sender, RoutedEventArgs e)
    {
        if ((sender as Button)?.DataContext is Frame frame)
        {
            state.DeleteFrameCommit(frame);
        }
    }

    private void OnAddFrameClick(object sender, RoutedEventArgs e)
    {
        state.AddPendingFrameCommit();
    }

    private void OnReplaceFrameClick(object sender, RoutedEventArgs e)
    {
        state.ReplaceWithPendingFrameCommit();
    }

    private void OnReverseFramesClick(object sender, RoutedEventArgs e)
    {
        state.ReverseFramesCommit();
    }

    private void OnRecomputeFrameClick(object sender, RoutedEventArgs e)
    {
        state.RecomputeSelectedFrameCommit();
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
        Prompt.ShowMessage("Your sprite editor version is: " + Versions.EditorVersion);
    }
}
