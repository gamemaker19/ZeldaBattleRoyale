using Lidgren.Network;
using ProtoBuf;

namespace Royale2D
{
    public enum HostCommand
    {
        Kick,
        Mute,
        Unmute
    }

    // The relay server only accepts it from the current host's own connection, never on a claimed player id
    [ProtoContract]
    public class ClientToServerHostCommandUM : IUdpMessage
    {
        [ProtoMember(1)] public byte targetPlayerId;
        [ProtoMember(2)] public HostCommand command;

        public NetDeliveryMethod netDeliveryMethod => NetDeliveryMethod.ReliableOrdered;
        public byte id => UdpMessageId.ClientToServerHostCommand;

        public ClientToServerHostCommandUM() { }

        public ClientToServerHostCommandUM(byte targetPlayerId, HostCommand command)
        {
            this.targetPlayerId = targetPlayerId;
            this.command = command;
        }
    }
}
