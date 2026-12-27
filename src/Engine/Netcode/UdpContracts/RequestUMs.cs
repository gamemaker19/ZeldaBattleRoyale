using Lidgren.Network;
using ProtoBuf;

namespace Royale2D
{
    // Messages the relay server answers with a ServerToClientRequestReplyUM. The sender is known from its connection, never from a claimed id.
    // Send with RelayServerUdpClient.SendRequest
    public interface IRequestUM : IUdpMessage
    {
        public int requestId { get; set; }
    }

    [ProtoContract]
    public class ServerToClientRequestReplyUM : IUdpMessage
    {
        [ProtoMember(1)] public int requestId;
        // Empty if the request succeeded
        [ProtoMember(2)] public string errorMessage = "";

        public NetDeliveryMethod netDeliveryMethod => NetDeliveryMethod.ReliableOrdered;
        public byte id => UdpMessageId.ServerToClientRequestReply;

        public ServerToClientRequestReplyUM() { }

        public ServerToClientRequestReplyUM(int requestId, string errorMessage)
        {
            this.requestId = requestId;
            this.errorMessage = errorMessage;
        }
    }

    [ProtoContract]
    public class ClientToServerStartMatchUM : IRequestUM
    {
        [ProtoMember(1)] public int requestId { get; set; }

        public NetDeliveryMethod netDeliveryMethod => NetDeliveryMethod.ReliableOrdered;
        public byte id => UdpMessageId.ClientToServerStartMatch;
    }

    [ProtoContract]
    public class ClientToServerChangeAllianceUM : IRequestUM
    {
        [ProtoMember(1)] public int requestId { get; set; }
        [ProtoMember(2)] public byte playerId;
        [ProtoMember(3)] public int alliance;

        public NetDeliveryMethod netDeliveryMethod => NetDeliveryMethod.ReliableOrdered;
        public byte id => UdpMessageId.ClientToServerChangeAlliance;

        public ClientToServerChangeAllianceUM() { }

        public ClientToServerChangeAllianceUM(byte playerId, int alliance)
        {
            this.playerId = playerId;
            this.alliance = alliance;
        }
    }

    [ProtoContract]
    public class ClientToServerChangeMatchSettingsUM : IRequestUM
    {
        [ProtoMember(1)] public int requestId { get; set; }
        [ProtoMember(2)] public MatchSettings settings = null!;

        public NetDeliveryMethod netDeliveryMethod => NetDeliveryMethod.ReliableOrdered;
        public byte id => UdpMessageId.ClientToServerChangeMatchSettings;

        public ClientToServerChangeMatchSettingsUM() { }

        public ClientToServerChangeMatchSettingsUM(MatchSettings settings)
        {
            this.settings = settings;
        }
    }

    // A player's own player choice spawn item picks, submitted once the host starts
    [ProtoContract]
    public class ClientToServerSetSpawnItemsUM : IRequestUM
    {
        [ProtoMember(1)] public int requestId { get; set; }
        [ProtoMember(2)] public List<Shared.SpawnItem> spawnItems = [];

        public NetDeliveryMethod netDeliveryMethod => NetDeliveryMethod.ReliableOrdered;
        public byte id => UdpMessageId.ClientToServerSetSpawnItems;

        public ClientToServerSetSpawnItemsUM() { }

        public ClientToServerSetSpawnItemsUM(List<Shared.SpawnItem> spawnItems)
        {
            this.spawnItems = spawnItems;
        }
    }
}
