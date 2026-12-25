using Lidgren.Network;
using ProtoBuf;

namespace Royale2D
{
    [ProtoContract]
    public class ServerToClientMatchSyncUM : IUdpMessage
    {
        [ProtoMember(1)] public List<SyncedPlayerData> playerDatas;
        [ProtoMember(2)] public bool matchStarted;
        [ProtoMember(3)] public bool desyncDetected;
        [ProtoMember(4)] public bool isRestarting;
        [ProtoMember(5)] public MatchSettings settings;
        [ProtoMember(6)] public int desyncFrameNum = -1;
        [ProtoMember(7)] public bool isPaused;
        // Player choice spawn items: the host started, but the match waits for everyone's picks
        [ProtoMember(8)] public bool choosingSpawnItems;
        // Set once the match starts. Null if every player had already disconnected
        [ProtoMember(9)] public byte? botInputOwnerPlayerId;
        // Once a P2P match starts: the recipient's direct P2P key with each player in playerDatas, 0 if none. Only sent to the recipient
        [ProtoMember(10, DataFormat = DataFormat.FixedSize, IsPacked = true)] public List<ulong>? p2pKeys;

        public byte id => UdpMessageId.MatchSync;
        // Can go over the MTU with a full lobby, so Lidgren fragments it. Reliable so lost fragments get resent, sequenced so stale syncs are dropped
        public NetDeliveryMethod netDeliveryMethod => NetDeliveryMethod.ReliableSequenced;

        public ServerToClientMatchSyncUM()
        {
            playerDatas = new List<SyncedPlayerData>();
            settings = new MatchSettings();
        }

        public ServerToClientMatchSyncUM(List<SyncedPlayerData> playerDatas, MatchSettings settings, bool matchStarted, bool choosingSpawnItems, bool desyncDetected, bool isRestarting, int desyncFrameNum, bool isPaused, byte? botInputOwnerPlayerId)
        {
            this.botInputOwnerPlayerId = botInputOwnerPlayerId;
            this.choosingSpawnItems = choosingSpawnItems;
            this.playerDatas = playerDatas;
            this.settings = settings;
            this.matchStarted = matchStarted;
            this.desyncDetected = desyncDetected;
            this.isRestarting = isRestarting;
            this.desyncFrameNum = desyncFrameNum;
            this.isPaused = isPaused;
        }
    }
}
