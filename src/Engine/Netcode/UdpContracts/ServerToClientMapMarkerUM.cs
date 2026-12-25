using Lidgren.Network;
using ProtoBuf;

namespace Royale2D
{
    [ProtoContract]
    public class ServerToClientMapMarkerUM : IUdpMessage
    {
        [ProtoMember(1)] public byte senderPlayerId;
        [ProtoMember(2)] public byte markerId;
        [ProtoMember(3)] public bool remove;
        [ProtoMember(4)] public int x;
        [ProtoMember(5)] public int y;

        public NetDeliveryMethod netDeliveryMethod => NetDeliveryMethod.ReliableOrdered;
        public byte id => UdpMessageId.ServerToClientMapMarker;

        public ServerToClientMapMarkerUM() { }

        public ServerToClientMapMarkerUM(byte senderPlayerId, byte markerId, bool remove, int x, int y)
        {
            this.senderPlayerId = senderPlayerId;
            this.markerId = markerId;
            this.remove = remove;
            this.x = x;
            this.y = y;
        }
    }
}
