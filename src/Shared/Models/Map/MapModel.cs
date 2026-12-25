namespace Shared;

// Optional map.json at the root of a map workspace for map-wide settings
public record MapModel
{
    public string mapDisplayName = "";

    // Stamped by export, never in a workspace. The engine refuses maps exported with a different editor MAJOR version
    public string? exportedEditorVersion;

    public GameModeType gameMode = GameModeType.BattleRoyale;

    // Preset a new match on this map starts with, which the match creator can override. Hand-edited, except moonPearlMode
    public GameModeSettings? defaultGameModeSettings;

    // Exports require one named Default, see StormConfig
    public List<StormConfig> stormConfigs = [];

    // In moon pearl mode the storm covers the whole map. If true it isn't drawn at all, i.e. the dark world itself is the danger
    public bool hideStormInMoonPearlMode;

    // Map specific sign tips, each a list of dialog pages. Signs also pick from the general tips hardcoded in game
    public List<List<string>> tips = [];

    // Gladiator spawn positions per team setup, see SpawnConfigs
    public Dictionary<string, string>? spawnConfigs;

    // Max choice items always comes from the game mode, so map.json can't set it. Gladiator's spawn items do too, since all
    // its maps share one saved custom settings entry, and it starts in fixed mode offline but player choice online
    public GameModeSettings GetDefaultGameModeSettings(bool isOnline)
    {
        GameModeSettings settings = defaultGameModeSettings?.Clone() ?? new GameModeSettings();
        settings.maxChoiceItems = GameModeSettings.GetDefaultChoiceItems(gameMode);
        if (gameMode == GameModeType.Gladiator)
        {
            settings.spawnItemMode = isOnline ? SpawnItemMode.PlayerChoice : SpawnItemMode.Fixed;
            settings.spawnItems = GladiatorSpawnItems.Select((itemType, slot) => new SpawnItem { slot = slot, itemType = itemType }).ToList();
        }
        return settings;
    }

    // Falls back to Default when the map has no preset with this name, i.e. a gladiator save made on another arena
    public StormConfig GetStormConfig(string name)
    {
        return stormConfigs.FirstOrDefault(config => config.name == name)
            ?? stormConfigs.FirstOrDefault(config => config.name == StormConfig.DefaultName)
            ?? throw new InvalidOperationException($"map.json has no \"{StormConfig.DefaultName}\" storm config. Add one in Map Properties and re-export the map.");
    }

    static readonly ItemType[] GladiatorSpawnItems = [ItemType.sword1, ItemType.shield1, ItemType.bow, ItemType.boomerang, ItemType.bombs];
}
