using ProtoBuf;

namespace Royale2D
{
    [ProtoContract]
    public class ReplayData
    {
        [ProtoMember(1)] public string replayVersion = "";
        [ProtoMember(2)] public string mapName = "";
        [ProtoMember(3)] public string mapChecksum = "";
        [ProtoMember(4)] public int rngSeed;
        [ProtoMember(5)] public bool isTeams;
        [ProtoMember(6)] public ChatMode chatMode;
        [ProtoMember(7)] public List<ReplayPlayerData> players = [];
        [ProtoMember(8)] public List<ReplayChatEntry> chatEntries = [];
        [ProtoMember(9)] public int? desyncFrameNum;
        [ProtoMember(10)] public string spritesChecksum = "";
        // Index i is the world state hash after frame (i + 1) * NetcodeConfig.DesyncDetectFrameInterval
        [ProtoMember(11)] public List<string> stateHashes = [];
        // Left null by default since protobuf-net deserializes into an existing instance, which would append to its lists
        [ProtoMember(12)] public Shared.GameModeSettings gameModeSettings = null!;
        [ProtoMember(13)] public List<string> debugStrings = [];
    }

    [ProtoContract]
    public class ReplayPlayerData
    {
        [ProtoMember(1)] public string name = "";
        [ProtoMember(2)] public byte id;
        [ProtoMember(3)] public string skin = "";
        [ProtoMember(4)] public bool isBot;
        [ProtoMember(5)] public int alliance;
        [ProtoMember(6)] public List<int> frameInputBits = [];
        [ProtoMember(7)] public List<Shared.SpawnItem> spawnItems = [];
        [ProtoMember(8)] public List<ReplayDebugTrack> debugTracks = [];
        [ProtoMember(10)] public bool swapItemsWhenFull;
    }

    [ProtoContract]
    public class ReplayChatEntry
    {
        [ProtoMember(1)] public int frameNumber;
        [ProtoMember(2)] public string message = "";
        // Shown in the kill feed rather than the chat feed, i.e. a player leaving
        [ProtoMember(3)] public bool isEvent;
    }
}
