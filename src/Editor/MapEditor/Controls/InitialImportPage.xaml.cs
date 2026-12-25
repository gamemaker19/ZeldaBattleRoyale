using Editor;
using Shared;
using System.IO;
using System.Windows;
using System.Windows.Controls;

namespace MapEditor;

public partial class InitialImportPage : Page
{
    public string scratchImageFolderPath { get; private set; } = "";
    public string mapImageFolderPath { get; private set; } = "";
    public Action<string, string, GameModeType> okAction;

    public InitialImportPage(Action<string, string, GameModeType> okAction)
    {
        InitializeComponent();
        scratchFolderBrowserControl.SetInitialPathAndKey(Config.ImportInitialMapSectionSavedPathKey, "");
        sectionFolderBrowserControl.SetInitialPathAndKey(Config.ImportInitialScratchSectionSavedPathKey, "");
        sectionFolderBrowserControl.FileTypeFilter = "png";
        scratchFolderBrowserControl.FileTypeFilter = "png";
        this.okAction = okAction;
    }

    private void Submit_Click(object sender, RoutedEventArgs e)
    {
        mapImageFolderPath = sectionFolderBrowserControl.SelectedPath;
        scratchImageFolderPath = scratchFolderBrowserControl.SelectedPath;

        if (scratchImageFolderPath.Unset() && mapImageFolderPath.Unset())
        {
            Prompt.ShowError("Both paths cannot be empty");
            return;
        }
        else if (scratchImageFolderPath.IsSet() && !Directory.Exists(scratchImageFolderPath) && !File.Exists(scratchImageFolderPath))
        {
            Prompt.ShowError("scratchImageFolderPath not found");
            return;
        }
        else if (mapImageFolderPath.IsSet() && !Directory.Exists(mapImageFolderPath) && !File.Exists(mapImageFolderPath))
        {
            Prompt.ShowError("sectionImageFolderPath not found");
            return;
        }
        else if ((File.Exists(scratchImageFolderPath) && !IsPng(scratchImageFolderPath)) || (File.Exists(mapImageFolderPath) && !IsPng(mapImageFolderPath)))
        {
            Prompt.ShowError("Image files must be a .png");
            return;
        }
        
        // This currently doesn't nicely gray out everything as thought for some reason. Also could put "processing..." for better UI.
        IsEnabled = false;
        okAction.Invoke(mapImageFolderPath, scratchImageFolderPath, gladiatorRadioButton.IsChecked == true ? GameModeType.Gladiator : GameModeType.BattleRoyale);
    }

    static bool IsPng(string path) => path.EndsWith(".png", StringComparison.OrdinalIgnoreCase);

    private void Back_Click(object sender, RoutedEventArgs e) => NavigationService.GoBack();
}
