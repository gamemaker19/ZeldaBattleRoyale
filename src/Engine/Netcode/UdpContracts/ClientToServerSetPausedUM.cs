using Lidgren.Network;
using ProtoBuf;

namespace Royale2D
{
    [ProtoContract]
    public class ClientToServerSetPausedUM : IUdpMessage
    {
        [ProtoMember(1)] public bool paused;

        public NetDeliveryMethod netDeliveryMethod => NetDeliveryMethod.ReliableOrdered;
        public byte id => UdpMessageId.ClientToServerSetPaused;

        public ClientToServerSetPausedUM() { }

        public ClientToServerSetPausedUM(bool paused)
        {
            this.paused = paused;
        }
    }
}
