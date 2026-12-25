using System.Text.Json.Serialization;

namespace Shared;

// A map's own game mode. Training isn't one, since every map supports it (see MatchSettings.isTraining)
[JsonConverter(typeof(JsonStringEnumConverter<GameModeType>))]
public enum GameModeType
{
    BattleRoyale,
    Gladiator
}

[JsonConverter(typeof(JsonStringEnumConverter<SpawnItemMode>))]
public enum SpawnItemMode
{
    Fixed,
    PlayerChoice,
    // Gladiator only. Each player gets one of the curated presets at random
    Randomized
}

[JsonConverter(typeof(JsonStringEnumConverter<BotDifficulty>))]
public enum BotDifficulty
{
    Mixed,
    Easy,
    Medium,
    Hard
}

[JsonConverter(typeof(JsonStringEnumConverter<MasterSwordMode>))]
public enum MasterSwordMode
{
    Default,
    Randomized,
    // No master swords at all: no pedestal sword, and none in chests, shops or upgrades
    Disabled
}

// How far the pedestal's master sword can be upgraded, by kills, the smithy or fountains. Level2Only stops at level 2 (the Tempered Sword)
[JsonConverter(typeof(JsonStringEnumConverter<MasterSwordUpgrade>))]
public enum MasterSwordUpgrade
{
    Default,
    Level2Only,
    Disabled
}

// Normal is first so settings saved before this existed (and protobuf's omitted default) get it
[JsonConverter(typeof(JsonStringEnumConverter<MasterSwordUpgradeRate>))]
public enum MasterSwordUpgradeRate
{
    Normal,
    Slow,
    Fast
}

[JsonConverter(typeof(JsonStringEnumConverter<ItemFrequency>))]
public enum ItemFrequency
{
    Off,
    VeryCommon,
    Common,
    Uncommon,
    Rare,
    VeryRare,
    // Never spawns randomly, but can always be picked as a player choice spawn item
    SpawnOnly
}

// Normal is first so settings saved before this existed (and protobuf's omitted default) get it
[JsonConverter(typeof(JsonStringEnumConverter<CrystalDropRate>))]
public enum CrystalDropRate
{
    Normal,
    Off,
    Low,
    High
}

// Normal is first so settings saved before this existed (and protobuf's omitted default) get it
[JsonConverter(typeof(JsonStringEnumConverter<PearlDropRate>))]
public enum PearlDropRate
{
    Normal,
    Low,
    High
}

// The rarest item frequency player choice can pick from. Rarities line up with ItemFrequency's. No VeryRare, since that's the
// rarest frequency and would limit nothing, same as None
[JsonConverter(typeof(JsonStringEnumConverter<RarityLimit>))]
public enum RarityLimit
{
    None,
    VeryCommon,
    Common,
    Uncommon,
    Rare
}
