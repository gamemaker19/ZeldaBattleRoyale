using Shared;

// Declare "editor" namespace since shared needs to reference it too
namespace Editor;

public partial class Config
{
    public const string ConfigFileName = "map_editor_config.json";

    public const string NewWorkspaceSavedPathKey = "NewWorkspaceSavedPathKey";
    public const string OpenWorkspaceSavedPathKey = "OpenWorkspaceSavedPathKey";
    public const string ImportInitialMapSectionSavedPathKey = "ImportInitialMapSectionSavedPathKey";
    public const string ImportInitialScratchSectionSavedPathKey = "ImportInitialScratchSectionSavedPathKey";
    public const string ImportSectionSavedPathKey = "ImportSectionSavedPathKey";
}

public partial class WorkspacePreferences
{
    // CONFIG BOOKMARK (DEFINITIONS)

    public string lastMapSection = "";
    public int lastMapSectionZoom = 1;
    public int lastMapCanvasScrollX;
    public int lastMapCanvasScrollY;
    public string lastScratchSection = "";
    public int lastScratchCanvasZoom = 1;
    public int lastScratchCanvasScrollX;
    public int lastScratchCanvasScrollY;
    public string lastMapScript = "";
    public int lastMode;
    public List<int> lastSelectedMapLayerIndices = [];
    public string lastExportPath = "";

    public bool showGrid;
    public bool showEntities;
    public bool showTileHitboxes;
    public bool showTileZIndices;
    public bool showTileAnimations;
    public bool showTileClumps;
    public bool showDropTiles;
    public bool showNavMesh;
    public bool showSameTiles;
    public bool hideScratchSection;
    public bool mapCanvasMagentaBgColor;
    public bool scratchCanvasMagentaBgColor;
    public bool showUnselectedMapLayers;
    public bool unselectedMapLayersBelowSelected;
    public bool focusCanvasOnHover = true;
    public int cameraBoundsWidescreenW = MapEditor.State.MaxWidescreenW;
}
