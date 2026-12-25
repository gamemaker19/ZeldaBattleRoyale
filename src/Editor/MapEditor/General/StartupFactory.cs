using Editor;
using Shared;
using System.IO;
using System.Windows;
using System.Windows.Controls;

namespace MapEditor;

public class StartupFactory : BaseStartupFactory
{
    public override string displayName => "map";
    public override MapWorkspace NewWorkspace(string workspacePath) => new MapWorkspace(workspacePath);
    public override MainWindow NewMainWindow() => new MainWindow();
#if DEBUG
    public override string defaultWorkspacePath => PathConstants.FromAppFolder("../../../../../../asset_workspaces/map_workspaces/lightworld_workspace").fullPath;
#else
    public override string defaultWorkspacePath => GetOfficialWorkspacePath("Official Map Workspaces/lightworld_workspace");
#endif

    public override void InitMainWindow(Window window, IWorkspace workspace)
    {
        // These two "as" casts may seem compile-time unsafe and look awkward, but making BaseStartupFactory have generic types
        // leads to generic type propagation hell and unreadable code. A clear example of compile time safety taken too far.
        (window as MainWindow)!.Init((workspace as MapWorkspace)!, EditorContext.GetContext());
    }

    public override bool AutoExport(Window window, string exportPath) => (window as MainWindow)!.AutoExport(exportPath);

    const string DefaultBattleRoyaleMapJson = """
        {
          "stormConfigs": [
            { "name": "Default", "waitSecondsByCircle": [120, 80, 60, 40, 20, 10, 10, 10, 10], "shrinkSecondsByCircle": [120, 80, 60, 40, 20, 10, 10, 10, 10] },
            { "name": "Fast", "waitSecondsByCircle": [60, 40, 30, 20, 10, 5, 5, 5, 5], "shrinkSecondsByCircle": [60, 40, 30, 20, 10, 5, 5, 5, 5] },
            { "name": "Slow", "waitSecondsByCircle": [180, 120, 90, 60, 30, 15, 15, 15, 15], "shrinkSecondsByCircle": [180, 120, 90, 60, 30, 15, 15, 15, 15] }
          ]
        }

        """;

    // Spawn configs refer to SpawnPoint instances a to f, which still need placing in the main section
    const string DefaultGladiatorMapJson = """
        {
          "gameMode": "Gladiator",
          "spawnConfigs": {
            "1v1": "b,e",
            "2v2": "a,c,d,f",
            "1v2": "b,d,f",
            "1v3": "b,d,e,f",
            "1v1v1": "b,d,f",
            "1v1v1v1": "a,c,d,f"
          },
          "stormConfigs": [
            { "name": "Default", "waitSecondsByCircle": [60], "shrinkSecondsByCircle": [60] },
            { "name": "Fast", "waitSecondsByCircle": [30], "shrinkSecondsByCircle": [30] },
            { "name": "Slow", "waitSecondsByCircle": [90], "shrinkSecondsByCircle": [90] }
          ]
        }

        """;

    public StartupFactory(Application application) : base(application)
    {
    }

    public override Page GetNewWorkspacePage(string workspacePath)
    {
        MapWorkspace workspace = NewWorkspace(workspacePath);
        return new InitialImportPage((mapImportFolderPath, scratchImportFolderPath, gameMode) =>
        {
            Tileset tileset = new();

            List<MapSectionModel> mapSectionsToCreate;
            if (!string.IsNullOrEmpty(mapImportFolderPath))
            {
                mapSectionsToCreate = ImportMapSectionHelper(mapImportFolderPath, false, tileset, "main");
            }
            else
            {
                mapSectionsToCreate = [MapSectionModel.New("main", false, 100, 100)];
            }

            List<MapSectionModel> scratchSectionsToCreate;
            if (!string.IsNullOrEmpty(scratchImportFolderPath))
            {
                scratchSectionsToCreate = ImportMapSectionHelper(scratchImportFolderPath, true, tileset, Path.GetFileNameWithoutExtension(scratchImportFolderPath));
            }
            else
            {
                scratchSectionsToCreate = [MapSectionModel.New("scratch_section_1", true, 100, 100)];
            }

            workspace.CreateFoldersAndFiles();
            foreach (MapSectionModel mapSection in mapSectionsToCreate)
            {
                workspace.SaveMapSection(mapSection);
            }
            foreach (MapSectionModel scratchSection in scratchSectionsToCreate)
            {
                workspace.SaveMapSection(scratchSection);
            }
            workspace.SaveTileset(tileset.idToTile);
            workspace.mapFilePath.CreateIfNotExists(gameMode == GameModeType.Gladiator ? DefaultGladiatorMapJson : DefaultBattleRoyaleMapJson);

            CreateAndShowEditorWindow(workspace);
        });
    }

    // The path can be a folder of images, or a single image imported as a section named singleImageSectionName
    private static List<MapSectionModel> ImportMapSectionHelper(string sectionImportFolderRawPath, bool isScratch, Tileset tileset, string singleImageSectionName)
    {
        if (File.Exists(sectionImportFolderRawPath))
        {
            ImageImporter singleImporter = new ImageImporter().Import(new FilePath(sectionImportFolderRawPath), tileset);
            return [MapSectionModel.New(singleImageSectionName, isScratch, new MapSectionLayerModel(singleImporter.importGrid))];
        }

        List<MapSectionModel> mapSections = [];
        FolderPath sectionImportFolderPath = new(sectionImportFolderRawPath);
        foreach (FilePath pngFilePath in sectionImportFolderPath.GetFiles(true, "png"))
        {
            ImageImporter mii = new ImageImporter().Import(pngFilePath, tileset);
            MapSectionLayerModel initialLayer = new(mii.importGrid);
            string name = pngFilePath.GetRelativeFilePath(sectionImportFolderPath).fullPathNoExt;
            var mapSection = MapSectionModel.New(name, isScratch, initialLayer);
            mapSections.Add(mapSection);
        }
        return mapSections;
    }
}
