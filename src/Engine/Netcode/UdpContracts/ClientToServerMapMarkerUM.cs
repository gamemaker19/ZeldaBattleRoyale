using Lidgren.Network;
using ProtoBuf;

namespace Royale2D
{
    // Adds or removes one of the sender's full screen map markers on their allies' maps. Not input synced, since markers never affect the simulation
    [ProtoContract]
    public class ClientToServerMapMarkerUM : IUdpMessage
    {
        [ProtoMember(1)] public byte senderPlayerId;
        [ProtoMember(2)] public List<byte> recipientPlayerIds = [];
        [ProtoMember(3)] public byte markerId;
        [ProtoMember(4)] public bool remove;
        // Overworld (main section) pixel coords
        [ProtoMember(5)] public int x;
        [ProtoMember(6)] public int y;

        public NetDeliveryMethod netDeliveryMethod => NetDeliveryMethod.ReliableOrdered;
        public byte id => UdpMessageId.ClientToServerMapMarker;

        public ClientToServerMapMarkerUM() { }

        public ClientToServerMapMarkerUM(byte senderPlayerId, List<byte> recipientPlayerIds, byte markerId, bool remove, int x, int y)
        {
            this.senderPlayerId = senderPlayerId;
            this.recipientPlayerIds = recipientPlayerIds;
            this.markerId = markerId;
            this.remove = remove;
            this.x = x;
            this.y = y;
        }
    }
}
