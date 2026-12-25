using ProtoBuf;
using System.Collections;
using System.Reflection;

namespace Shared;

// Gameplay rules of a match. Stored as JSON in map.json as the map's default preset, and sent over protobuf in match settings.
// SkipConstructor so protobuf-net's omitted default values (0/false) aren't overwritten by the non-default field initializers
// Adding or changing a setting players can see in Custom Settings or presets means updating the website too, see documentation/website_pages.md
[ProtoContract(SkipConstructor = true)]
public class GameModeSettings : ISnapshotModel<GameModeSettings>
{
    // The inventory's slot count
    public const int MaxSpawnItems = 5;
    public const int MinChoiceItems = 1;
    public const int DefaultChoiceItems = 1;

    public static int GetDefaultChoiceItems(GameModeType gameMode) => gameMode == GameModeType.Gladiator ? MaxSpawnItems : DefaultChoiceItems;
    public const int MinStartHearts = 1;
    public const int MaxStartHearts = 10;
    public const int DefaultStartHearts = 3;
    public const int MaxMaxHearts = 10;
    public const int DefaultMaxHearts = MaxMaxHearts;
    public static readonly int[] StartPearlEnergies = [50, 75, 100, 125, 150, 175, 200, 225, 250, 275, 300];
    public const int DefaultStartPearlEnergy = 100;
    public static readonly float[] CameraZooms = [1, 1.5f, 2];

    public static int GetCameraZoomIndex(float zoom)
    {
        int best = 0;
        for (int i = 1; i < CameraZooms.Length; i++)
        {
            if (MathF.Abs(CameraZooms[i] - zoom) < MathF.Abs(CameraZooms[best] - zoom)) best = i;
        }
        return best;
    }

    public static float SnapCameraZoom(float zoom) => CameraZooms[GetCameraZoomIndex(zoom)];

    [ProtoMember(1)] public bool moonPearlMode;
    // How many items each player picks in player choice mode. They fill the first slots
    [ProtoMember(2)] public int maxChoiceItems = DefaultChoiceItems;
    [ProtoMember(3)] public SpawnItemMode spawnItemMode;

    // Sparse by slot so slots can be left empty, since protobuf-net can't serialize null list elements
    [ProtoMember(4)] public List<SpawnItem> spawnItems = [];

    [ProtoMember(6)] public MasterSwordMode masterSwordMode;

    // Sparse, items not listed use the default rarity chart
    [ProtoMember(7)] public List<ItemFrequencyOverride> itemFrequencyOverrides = [];

    [ProtoMember(8)] public int startHearts = DefaultStartHearts;

    // Sparse, pickups not listed use the default pickup chart
    [ProtoMember(9)] public List<PickupFrequencyOverride> pickupFrequencyOverrides = [];

    [ProtoMember(10)] public RarityLimit rarityLimit;

    // The cap heart containers and pieces can raise max health to. Never below startHearts
    [ProtoMember(11)] public int maxHearts = DefaultMaxHearts;

    // Spawn with the slot the item slot fairy otherwise sells
    [ProtoMember(12)] public bool spawnWithPassiveSlot;

    // Picks one of the map's storm presets by name, falling back to its Default when it has none with this name
    [ProtoMember(13)] public string stormConfigName = StormConfig.DefaultName;

    // Online only (offline too in debug builds): players who die respawn while any bot is still in the running
    [ProtoMember(14)] public bool respawnIfBotsRemain;

    // Battle royale only, outside moon pearl mode
    [ProtoMember(15)] public CrystalDropRate crystalDropRate;

    // How many times the classic screen's width and height of the world everyone sees
    [ProtoMember(16)] public float cameraZoom = 1;

    // The world view widens to each player's window shape, up to 21:9, instead of the classic 8:7
    [ProtoMember(17)] public bool allowCustomAspect;

    // Battle royale only: the storm starts on this circle (1-based), as if the ones before it had already closed in. Capped at the preset's circle count
    [ProtoMember(18)] public int stormStartCircle = MinStormStartCircle;
    public const int MinStormStartCircle = 1;

    // Moon pearl mode only: how many pearls each drop has
    [ProtoMember(19)] public PearlDropRate pearlDropRate;

    // Default master sword mode only
    [ProtoMember(20)] public MasterSwordUpgrade masterSwordUpgrade;
    [ProtoMember(21)] public MasterSwordUpgradeRate masterSwordUpgradeRate;

    // Everyone uses the skin of the player (offline) or host (online)
    [ProtoMember(22)] public bool monoSkin;

    [ProtoMember(23)] public bool disableRoll;

    [ProtoMember(24)] public bool disableBowCharge;

    // Moon pearl mode only: one of StartPearlEnergies. The spawn pearl starts at a second less, see GetStartPearlSeconds
    [ProtoMember(25)] public int startPearlEnergy = DefaultStartPearlEnergy;

    // Only one triforce can be found, and only one player can start with it
    [ProtoMember(26)] public bool limitOneTriforce = true;

    public GameModeSettings Clone()
    {
        var clone = (GameModeSettings)MemberwiseClone();
        clone.spawnItems = spawnItems.Select(s => s with { }).ToList();
        clone.itemFrequencyOverrides = itemFrequencyOverrides.Select(o => o with { }).ToList();
        clone.pickupFrequencyOverrides = pickupFrequencyOverrides.Select(o => o with { }).ToList();
        return clone;
    }

    // Keep in sync with ValueEquals when adding fields
    public void CopyFrom(GameModeSettings other)
    {
        moonPearlMode = other.moonPearlMode;
        maxChoiceItems = other.maxChoiceItems;
        spawnItemMode = other.spawnItemMode;
        spawnItems = other.spawnItems.Select(s => s with { }).ToList();
        masterSwordMode = other.masterSwordMode;
        itemFrequencyOverrides = other.itemFrequencyOverrides.Select(o => o with { }).ToList();
        startHearts = other.startHearts;
        pickupFrequencyOverrides = other.pickupFrequencyOverrides.Select(o => o with { }).ToList();
        rarityLimit = other.rarityLimit;
        maxHearts = other.maxHearts;
        spawnWithPassiveSlot = other.spawnWithPassiveSlot;
        stormConfigName = other.stormConfigName;
        respawnIfBotsRemain = other.respawnIfBotsRemain;
        crystalDropRate = other.crystalDropRate;
        cameraZoom = other.cameraZoom;
        allowCustomAspect = other.allowCustomAspect;
        stormStartCircle = other.stormStartCircle;
        pearlDropRate = other.pearlDropRate;
        masterSwordUpgrade = other.masterSwordUpgrade;
        masterSwordUpgradeRate = other.masterSwordUpgradeRate;
        monoSkin = other.monoSkin;
        disableRoll = other.disableRoll;
        disableBowCharge = other.disableBowCharge;
        startPearlEnergy = other.startPearlEnergy;
        limitOneTriforce = other.limitOneTriforce;
    }

    // Copies only the fields whose values differ between a and b. Uses reflection so new fields need no upkeep, so not for hot paths
    public void CopyFieldsDiffering(GameModeSettings other, GameModeSettings a, GameModeSettings b)
    {
        GameModeSettings source = other.Clone();
        foreach (FieldInfo field in typeof(GameModeSettings).GetFields(BindingFlags.Public | BindingFlags.Instance))
        {
            if (!FieldValueEquals(field.GetValue(a), field.GetValue(b))) field.SetValue(this, field.GetValue(source));
        }
    }

    static bool FieldValueEquals(object? a, object? b)
    {
        if (a is IList listA && b is IList listB) return listA.Cast<object>().SequenceEqual(listB.Cast<object>());
        return Equals(a, b);
    }

    [ProtoAfterDeserialization]
    public void Normalize()
    {
        spawnItems ??= [];
        itemFrequencyOverrides ??= [];
        pickupFrequencyOverrides ??= [];
        maxChoiceItems = Math.Clamp(maxChoiceItems, MinChoiceItems, MaxSpawnItems);
        startHearts = Math.Clamp(startHearts, MinStartHearts, MaxStartHearts);
        maxHearts = GetClampedMaxHearts();
        startPearlEnergy = SnapStartPearlEnergy(startPearlEnergy);
        cameraZoom = SnapCameraZoom(cameraZoom);
        if (string.IsNullOrEmpty(stormConfigName)) stormConfigName = StormConfig.DefaultName;
        stormStartCircle = Math.Max(stormStartCircle, MinStormStartCircle);
        spawnItems = spawnItems
            .Where(s => s.slot >= 0 && s.slot < MaxSpawnItems)
            .GroupBy(s => s.slot).Select(g => g.Last())
            .OrderBy(s => s.slot)
            .ToList();
    }

    // Also used at match start, in case settings that skipped Normalize (i.e. hand-edited JSON) got through
    public int GetClampedStartHearts() => Math.Clamp(startHearts, MinStartHearts, MaxStartHearts);
    public int GetClampedMaxHearts() => Math.Clamp(maxHearts, GetClampedStartHearts(), MaxMaxHearts);
    static int SnapStartPearlEnergy(int energy) => StartPearlEnergies.MinBy(option => Math.Abs((long)option - energy));
    // A second less than the setting shows, so the default of 100 matches the 99 that pickups cap at. Can start past that cap
    public int GetStartPearlSeconds() => SnapStartPearlEnergy(startPearlEnergy) - 1;

    public ItemFrequency? GetItemFrequencyOverride(ItemType itemType)
    {
        // A loop rather than LINQ, since gameplay checks call this and a capturing lambda allocates
        for (int i = 0; i < itemFrequencyOverrides.Count; i++)
        {
            if (itemFrequencyOverrides[i].itemType == itemType) return itemFrequencyOverrides[i].frequency;
        }
        return null;
    }

    // Null removes the override
    public void SetItemFrequencyOverride(ItemType itemType, ItemFrequency? frequency)
    {
        itemFrequencyOverrides.RemoveAll(o => o.itemType == itemType);
        if (frequency != null)
        {
            itemFrequencyOverrides.Add(new ItemFrequencyOverride { itemType = itemType, frequency = frequency.Value });
            itemFrequencyOverrides.Sort((a, b) => a.itemType.CompareTo(b.itemType));
        }
    }

    public ItemFrequency? GetPickupFrequencyOverride(PickupType pickupType)
    {
        return pickupFrequencyOverrides.FirstOrDefault(o => o.pickupType == pickupType)?.frequency;
    }

    // Null removes the override
    public void SetPickupFrequencyOverride(PickupType pickupType, ItemFrequency? frequency)
    {
        pickupFrequencyOverrides.RemoveAll(o => o.pickupType == pickupType);
        if (frequency != null)
        {
            pickupFrequencyOverrides.Add(new PickupFrequencyOverride { pickupType = pickupType, frequency = frequency.Value });
            pickupFrequencyOverrides.Sort((a, b) => a.pickupType.CompareTo(b.pickupType));
        }
    }

    public bool ValueEquals(GameModeSettings other)
    {
        return moonPearlMode == other.moonPearlMode &&
            maxChoiceItems == other.maxChoiceItems &&
            spawnItemMode == other.spawnItemMode &&
            spawnItems.SequenceEqual(other.spawnItems) &&
            masterSwordMode == other.masterSwordMode &&
            itemFrequencyOverrides.SequenceEqual(other.itemFrequencyOverrides) &&
            startHearts == other.startHearts &&
            pickupFrequencyOverrides.SequenceEqual(other.pickupFrequencyOverrides) &&
            rarityLimit == other.rarityLimit &&
            maxHearts == other.maxHearts &&
            spawnWithPassiveSlot == other.spawnWithPassiveSlot &&
            stormConfigName == other.stormConfigName &&
            respawnIfBotsRemain == other.respawnIfBotsRemain &&
            crystalDropRate == other.crystalDropRate &&
            cameraZoom == other.cameraZoom &&
            allowCustomAspect == other.allowCustomAspect &&
            stormStartCircle == other.stormStartCircle &&
            pearlDropRate == other.pearlDropRate &&
            masterSwordUpgrade == other.masterSwordUpgrade &&
            masterSwordUpgradeRate == other.masterSwordUpgradeRate &&
            monoSkin == other.monoSkin &&
            disableRoll == other.disableRoll &&
            disableBowCharge == other.disableBowCharge &&
            startPearlEnergy == other.startPearlEnergy &&
            limitOneTriforce == other.limitOneTriforce;
    }
}

[ProtoContract]
public record SpawnItem
{
    [ProtoMember(1)] public int slot;
    [ProtoMember(2)] public ItemType itemType;
}

[ProtoContract]
public record ItemFrequencyOverride
{
    [ProtoMember(1)] public ItemType itemType;
    [ProtoMember(2)] public ItemFrequency frequency;
}

[ProtoContract]
public record PickupFrequencyOverride
{
    [ProtoMember(1)] public PickupType pickupType;
    [ProtoMember(2)] public ItemFrequency frequency;
}
