using ProtoBuf;

namespace Royale2D
{
    // If ever wanting to support 100 human players, could optimize fields like skin to be smaller byte size
    // However, 100 players is extremely bandwidth heavy and expensive for an internet relay server,
    // and a home network or VPN would be straight-up DOS'd from all the traffic if trying to host there
    [ProtoContract]
    public class SyncedPlayerData
    {
        public const int SpectatorAlliance = 127;

        [ProtoMember(1)] public string name { get; set; } = "";
        [ProtoMember(2)] public byte id { get; set; }
        [ProtoMember(3)] public string skin { get; set; } = "";
        [ProtoMember(4)] public string ip { get; set; } = "";
        [ProtoMember(5)] public ushort? ping { get; set; }    // Player's ping to relay server, NOT the direct P2P connection ping if it exists
        [ProtoMember(6)] public bool isBot { get; set; }
        [ProtoMember(7)] public bool disconnected { get; set; }
        [ProtoMember(8)] public int alliance { get; set; }
        [ProtoMember(9)] public PlayerDisconnectType disconnectType { get; set; }
        [ProtoMember(10)] public ushort? natPunchthruPort { get; set; }
        [ProtoMember(11)] public string ipv6 { get; set; } = "";
        // The player's IPv4 address on their own network, for direct P2P with players behind the same router (same public ip)
        [ProtoMember(12)] public string localIpv4 { get; set; } = "";
        // The player's own picks in player choice spawn item mode
        [ProtoMember(13)] public List<Shared.SpawnItem> spawnItems { get; set; } = [];
        // Online player choice: whether they've submitted their picks, which can be empty. The relay server starts the match once everyone has
        [ProtoMember(14)] public bool pickedSpawnItems { get; set; }
        // The player's Swap When Full option, fixed for the match since it changes what their synced inputs do
        [ProtoMember(16)] public bool swapItemsWhenFull { get; set; }
        // Muted by the host: the relay server drops their chat, and clients hide their voice commands. Arrives asynchronously, so never read by game logic
        [ProtoMember(17)] public bool muted { get; set; }

        // The name shown on screen. Always derived locally (see Match.DeriveBotDisplayNames), never synced or saved, while name stays the player's identity
        public string? displayNameOverride;
        public string displayName => displayNameOverride ?? name;

        public SyncedPlayerData() { }

        public SyncedPlayerData(string name, byte id)
        {
            this.name = name;
            this.id = id;
        }

        public SyncedPlayerData(string name, byte id, string skin, bool isBot, int alliance)
        {
            this.name = name;
            this.id = id;
            this.skin = skin;
            this.isBot = isBot;
            this.alliance = alliance;
        }

        public bool IsSpectator()
        {
            return alliance == SpectatorAlliance;
        }

        public int GetUdpPeerListenPort()
        {
            return GetUdpPeerListenPort(id);
        }

        // Kept clear of the relay server's match ports, since a LAN host runs both on one machine and a restarted match takes the next port
        public static int GetUdpPeerListenPort(int playerId)
        {
            return NetcodeConfig.BaseUdpPeerListenPort + playerId;
        }
    }
}
