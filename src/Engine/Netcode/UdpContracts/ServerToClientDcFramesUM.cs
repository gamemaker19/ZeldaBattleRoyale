using Lidgren.Network;
using ProtoBuf;

namespace Royale2D
{
    [ProtoContract]
    public class ServerToClientDcFramesUM : IUdpMessage
    {
        public const int BaseByteSizeEstimate = 66;

        [ProtoMember(1)] public byte recipientId;
        [ProtoMember(2)] public byte disconnectingPlayerId;
        [ProtoMember(3)] public Dictionary<int, FrameInput>? synthesizedDisconnectFrames;
        [ProtoMember(4)] public int totalInputCount;

        public NetDeliveryMethod netDeliveryMethod => NetDeliveryMethod.Unreliable;
        public byte id => UdpMessageId.ServerToClientDcFrames;

        public ServerToClientDcFramesUM() { }

        public ServerToClientDcFramesUM(byte recipientId, byte disconnectingPlayerId, Dictionary<int, FrameInput>? synthesizedDisconnectFrames, int totalInputCount)
        {
            this.recipientId = recipientId;
            this.disconnectingPlayerId = disconnectingPlayerId;
            this.synthesizedDisconnectFrames = synthesizedDisconnectFrames;
            this.totalInputCount = totalInputCount;
        }

        public int GetEstimatedByteSize()
        {
            int byteSize = BaseByteSizeEstimate;
            if (synthesizedDisconnectFrames != null)
            {
                foreach (KeyValuePair<int, FrameInput> entry in synthesizedDisconnectFrames)
                {
                    byteSize += PeerToPeerInputUM.GetInputFrameEntryEstimatedByteSize(entry.Value);
                }
            }
            return byteSize;
        }
    }
}
