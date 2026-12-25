using System.Text.Json.Serialization;

namespace Shared;

// In Shared so game mode settings can reference pickups. Values are sent by ordinal over the network and in replays
[JsonConverter(typeof(JsonStringEnumConverter<PickupType>))]
public enum PickupType
{
    greenRupee,
    blueRupee,
    redRupee,
    arrows,
    heart,
    smallMagic,
    largeMagic,
    fairy,
    bee,
}
