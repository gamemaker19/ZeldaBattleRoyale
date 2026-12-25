using Shared;
using System.IO;

namespace Editor;

// Each editor has an app-wide config (Config) and per-user, per-workspace preferences (WorkspacePreferences, gitignored).
// Not to be confused with a workspace's checked-in workspace_config.json, which holds shared editor/export settings

public partial class Config
{
    // This is the saved workspace that is automatically opened on subsequent editor launches
    public string workspacePath = "";

    public List<string> recentWorkspaces = [];
    public Dictionary<string, string> lastFolderBrowserPaths = new();
    public Dictionary<string, string> lastFileBrowserPaths = new();

    // Shared by both editors. Deliberately not inside the game's documents folder, since the game takes that folder existing to mean the player chose it
    static readonly FolderPath? documentsFolderPath = GetDocumentsFolderPath();
    static FilePath appFolderConfigFilePath => PathConstants.appFolderPath.AppendFile(ConfigFileName);

    // Set by the startup wizard. The folder is only created once there's something to save, so backing out of the wizard leaves nothing behind
    public static bool createDocumentsFolderOnSave;

    // Also set by the startup wizard, when the user opts out of documents. Keeps to that choice even if the documents folder appears before the first save
    public static bool saveInAppFolder;

    // False on a fresh install, until the user picks whether to save in documents
#if DEBUG
    public static bool isConfigFolderChosen => true;
#else
    public static bool isConfigFolderChosen => documentsFolderPath == null || documentsFolderPath.Exists() || appFolderConfigFilePath.Exists();
#endif

    // A config next to the editor wins, so an editor that was set to save there isn't switched over when the other one picks documents
    static FilePath GetConfigFilePath()
    {
#if DEBUG
        return PathConstants.devConfigFolderPath.AppendFile(ConfigFileName);
#else
        if (!saveInAppFolder && !appFolderConfigFilePath.Exists() && documentsFolderPath?.Exists() == true)
        {
            return documentsFolderPath.AppendFile(ConfigFileName);
        }
        return appFolderConfigFilePath;
#endif
    }

    static FolderPath? GetDocumentsFolderPath()
    {
        string documentsPath = Environment.GetFolderPath(Environment.SpecialFolder.MyDocuments);
        return documentsPath.IsSet() ? new FolderPath(documentsPath).AppendFolder(Versions.ShortGameName + " Editors") : null;
    }

    private static Config? _main;
    public static Config main
    {
        get
        {
            if (_main == null)
            {
                FilePath configFilePath = GetConfigFilePath();
                if (configFilePath.Exists())
                {
                    _main = JsonHelpers.DeserializeJsonFile<Config>(configFilePath);
                }
                else
                {
                    _main = new Config();
                }

                _main.recentWorkspaces ??= [];
                _main.recentWorkspaces.RemoveAll(path => string.IsNullOrEmpty(path) || !FolderPath.New(path).Exists());
            }

            return _main;
        }
    }

    // Should generally only be called on application exit
    public void Save()
    {
        if (createDocumentsFolderOnSave)
        {
            try
            {
                documentsFolderPath?.CreateIfNotExists();
            }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
            {
                // Saves next to the editor instead
            }
        }

        JsonHelpers.SerializeToJsonFile(GetConfigFilePath(), this);
    }

    public void RemoveRecentWorkspaceAndSave(string workspacePath)
    {
        string normalizedPath = FolderPath.New(workspacePath).fullPath;
        recentWorkspaces.RemoveAll(path => string.Equals(FolderPath.New(path).fullPath, normalizedPath, StringComparison.OrdinalIgnoreCase));
        Save();
    }
}

public partial class WorkspacePreferences
{
    public const string FileName = "workspace_preferences.json";

    public static WorkspacePreferences main = null!;

    public static void Init(string workspacePath)
    {
        FilePath preferencesFilePath = FolderPath.New(workspacePath).AppendFile(FileName);
        if (preferencesFilePath.Exists())
        {
            main = JsonHelpers.DeserializeJsonFile<WorkspacePreferences>(preferencesFilePath);
        }
        else
        {
            main = new WorkspacePreferences();
        }
    }

    public void Save(string workspacePath)
    {
        FilePath preferencesFilePath = FolderPath.New(workspacePath).AppendFile(FileName);
        JsonHelpers.SerializeToJsonFile(preferencesFilePath, this);
    }
}
