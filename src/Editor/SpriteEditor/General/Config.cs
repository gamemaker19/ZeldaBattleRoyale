using Shared;

// Declare "editor" namespace since shared needs to reference it too
namespace Editor;

public partial class Config
{
    public const string ConfigFileName = "sprite_editor_config.json";

    public const string NewWorkspaceSavedPathKey = "NewWorkspaceSavedPathKey";
    public const string OpenWorkspaceSavedPathKey = "OpenWorkspaceSavedPathKey";
    public const string ImportSpritesheetSavedPathKey = "ImportSpritesheetSavedPathKey";
}

public partial class WorkspacePreferences
{
    // CONFIG BOOKMARK (DEFINITIONS)

    public string lastSpriteFilter = "";
    public string lastSpriteName = "";
    public string lastBoxTagFilter = "";
    public bool lastHideGizmos;
    public string lastScript = "";
    public string lastExportPath = "";
    public string lastDrawboxSpritesheet = "";
}
