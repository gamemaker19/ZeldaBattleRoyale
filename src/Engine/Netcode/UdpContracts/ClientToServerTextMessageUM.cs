using Lidgren.Network;
using ProtoBuf;

namespace Royale2D
{
    [ProtoContract]
    public class ClientToServerTextMessageUM : IUdpMessage
    {
        [ProtoMember(1)] public byte senderPlayerId;
        [ProtoMember(2)] public List<byte> recipientPlayerIds = [];
        [ProtoMember(3)] public string message = "";
        [ProtoMember(4)] public int sentFrame;

        public NetDeliveryMethod netDeliveryMethod => NetDeliveryMethod.ReliableOrdered;
        public byte id => UdpMessageId.ClientToServerTextMessage;

        public ClientToServerTextMessageUM() { }

        public ClientToServerTextMessageUM(byte senderPlayerId, List<byte> recipientPlayerIds, string message, int sentFrame)
        {
            this.senderPlayerId = senderPlayerId;
            this.recipientPlayerIds = recipientPlayerIds;
            this.message = message;
            this.sentFrame = sentFrame;
        }
    }
}
