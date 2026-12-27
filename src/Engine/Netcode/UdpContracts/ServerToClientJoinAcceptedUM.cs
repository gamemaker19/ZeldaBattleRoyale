using Lidgren.Network;
using ProtoBuf;

namespace Royale2D
{
    // The reply to a connection whose hail asked to join. A refused one is disconnected with the reason instead
    [ProtoContract]
    public class ServerToClientJoinAcceptedUM : IUdpMessage
    {
        [ProtoMember(1)] public MatchSettings settings = null!;
        [ProtoMember(2)] public SyncedPlayerData playerData = null!;
        [ProtoMember(3)] public List<SyncedPlayerData> playerDatas = new();

        public NetDeliveryMethod netDeliveryMethod => NetDeliveryMethod.ReliableOrdered;
        public byte id => UdpMessageId.ServerToClientJoinAccepted;

        public ServerToClientJoinAcceptedUM() { }

        public ServerToClientJoinAcceptedUM(MatchSettings settings, SyncedPlayerData playerData, List<SyncedPlayerData> playerDatas)
        {
            this.settings = settings;
            this.playerData = playerData;
            this.playerDatas = playerDatas;
        }
    }
}
