using Lidgren.Network;
using ProtoBuf;

namespace Royale2D
{
    [ProtoContract]
    public class ClientToServerDesyncDetectUM : IUdpMessage
    {
        // No sender id: the relay server takes the sender from the connection, since a claimed one could be anyone's
        [ProtoMember(2)] public int lastCompleteFrameNum;
        [ProtoMember(3)] public string gameStateHash = "";

        public NetDeliveryMethod netDeliveryMethod => NetDeliveryMethod.ReliableUnordered;
        public byte id => UdpMessageId.ClientToServerDesyncDetect;

        public ClientToServerDesyncDetectUM() { }

        public ClientToServerDesyncDetectUM(int lastCompleteFrameNum, string gameStateHash)
        {
            this.lastCompleteFrameNum = lastCompleteFrameNum;
            this.gameStateHash = gameStateHash;
        }
    }
}
