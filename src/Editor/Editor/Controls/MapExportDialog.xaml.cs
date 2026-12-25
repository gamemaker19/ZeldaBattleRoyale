using Shared;
using System.ComponentModel;
using System.IO;
using System.Windows;

namespace Editor;

// Picks where a map, or a map's own sprites, are exported: the folder that holds the maps, plus the map's name
public partial class MapExportDialog : Window, INotifyPropertyChanged
{
    public event PropertyChangedEventHandler? PropertyChanged;
    public void OnPropertyChanged(string? propertyName = null) => PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(propertyName));

    string _location = "";
    public string location
    {
        get => _location;
        set
        {
            _location = value;
            // Picking a map's own folder means that map, not a map inside it
            if (ExportFolderGuard.TrySplitMapExportPath(value, out string parentPath, out string folderName))
            {
                _location = parentPath;
                mapName = folderName;
            }
            OnPropertyChanged(nameof(location));
            OnPropertyChanged(nameof(resultText));
        }
    }

    string _mapName = "";
    public string mapName
    {
        get => _mapName;
        set
        {
            _mapName = value;
            OnPropertyChanged(nameof(mapName));
            OnPropertyChanged(nameof(resultText));
        }
    }

    public string resultText
    {
        get
        {
            if (GetInputError() != null) return "";
            bool isReplacing = FolderPath.New(selectedPath).AppendFolder(exportedFolderName).Exists();
            return (isReplacing ? "Replaces the export in:\n" : "Exports to:\n") + selectedPath;
        }
    }

    // The map's own folder
    public string selectedPath => ExportFolderGuard.GetMapExportPath(location, mapName);
    public bool noTileset => RadioNoTileset.IsChecked == true;

    readonly string exportedFolderName;
    readonly Func<string, string?> getFolderNameError;

    // exportedFolderName is a folder the export always writes, whose presence means it's replacing an earlier one
    public MapExportDialog(string title, string mapWorkspacePath, string lastExportPath, string exportedFolderName, Func<string, string?> getFolderNameError, bool showExportMode)
    {
        this.exportedFolderName = exportedFolderName;
        this.getFolderNameError = getFolderNameError;
        InitializeComponent();
        Title = title;
        fileFolderBrowserControl.IsFile = false;
        if (!showExportMode)
        {
            exportModePanel.Visibility = Visibility.Collapsed;
            exportModeHelp.Visibility = Visibility.Collapsed;
        }

        mapName = ExportFolderGuard.GetMapExportFolderName(mapWorkspacePath);
        if (lastExportPath.IsSet() && Path.GetDirectoryName(Path.GetFullPath(lastExportPath)) is string lastLocation)
        {
            location = lastLocation;
            mapName = ExportFolderGuard.GetFolderName(lastExportPath);
        }
        else if (ExportFolderGuard.defaultAssetsPath.IsSet())
        {
            location = Path.Combine(ExportFolderGuard.defaultAssetsPath, "maps");
        }
        DataContext = this;
    }

    string? GetInputError()
    {
        if (!location.IsSet()) return "Pick a folder to export to.";
        if (!FolderPath.IsPathValid(location)) return "Invalid folder path format.";
        return ExportFolderGuard.GetNotFullPathError(location) ?? ExportFolderGuard.GetMapNameError(mapName);
    }

    private void OkButton_Click(object sender, RoutedEventArgs e)
    {
        string? error = GetInputError() ?? getFolderNameError(selectedPath);
        if (error != null)
        {
            Prompt.ShowError(error);
            return;
        }

        if (!Directory.Exists(location) &&
            Prompt.ShowYesNoQuestion($"This folder does not exist. Create it?\n\n{location}", "Not found") != MessageBoxResult.Yes)
        {
            return;
        }

        // The export creates it, since a refused one would leave an empty map folder, which the game won't launch with
        DialogResult = true;
    }

    private void CancelButton_Click(object sender, RoutedEventArgs e)
    {
        DialogResult = false;
    }
}
