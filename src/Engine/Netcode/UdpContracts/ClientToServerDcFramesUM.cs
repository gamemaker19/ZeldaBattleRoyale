using Lidgren.Network;
using ProtoBuf;

namespace Royale2D
{
    [ProtoContract]
    public class ClientToServerDcFramesUM : IUdpMessage
    {
        public const int BaseByteSizeEstimate = 66;

        // No sender id: the relay server takes the sender from the connection, since a claimed one could be anyone's
        [ProtoMember(2)] public byte disconnectorId;
        [ProtoMember(3)] public Dictionary<int, FrameInput>? inputs;
        [ProtoMember(4)] public int totalInputCount;

        public NetDeliveryMethod netDeliveryMethod => NetDeliveryMethod.Unreliable;
        public byte id => UdpMessageId.ClientToServerDcFrames;

        public ClientToServerDcFramesUM() { }

        public ClientToServerDcFramesUM(byte disconnectorId, Dictionary<int, FrameInput>? inputs, int totalInputCount)
        {
            this.disconnectorId = disconnectorId;
            this.inputs = inputs;
            this.totalInputCount = totalInputCount;
        }

        public int GetEstimatedByteSize()
        {
            int byteSize = BaseByteSizeEstimate;
            if (inputs != null)
            {
                foreach (KeyValuePair<int, FrameInput> entry in inputs)
                {
                    byteSize += PeerToPeerInputUM.GetInputFrameEntryEstimatedByteSize(entry.Value);
                }
            }
            return byteSize;
        }
    }
}
