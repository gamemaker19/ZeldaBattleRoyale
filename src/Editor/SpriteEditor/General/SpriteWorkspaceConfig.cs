using Shared;

namespace SpriteEditor;

// Checked-in, shared editor/export settings for a sprite workspace. Optional, missing file means defaults
public class SpriteWorkspaceConfig
{
    public const string FileName = "workspace_config.json";

    // Each swap is one "oldHex,newHex" string (exact RGB match), applied in order. [DIR] in a sprite name expands to up/down/right.
    // The variant is exported as a new sprite named with the suffix appended (before the direction for [DIR] names), i.e. arrow_[DIR] + silver -> arrow_silver_up
    public List<SpritePaletteVariant> spritesheetPaletteVariants = [];

    // Names of spritesheet files (without extension) to not pack during export. These will have their raw spritesheet files copied over intact
    public List<string> spritesheetsToNotPack = [];

    public static SpriteWorkspaceConfig Load(FolderPath workspacePath)
    {
        FilePath configFilePath = workspacePath.AppendFile(FileName);
        return configFilePath.Exists() ? JsonHelpers.DeserializeJsonFile<SpriteWorkspaceConfig>(configFilePath) : new SpriteWorkspaceConfig();
    }
}
