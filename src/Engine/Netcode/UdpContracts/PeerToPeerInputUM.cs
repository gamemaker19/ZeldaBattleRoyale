using Lidgren.Network;
using ProtoBuf;

namespace Royale2D
{
    // Every client needs to sync its inputs with every other client. This message is the means to do that,
    // whether it gets sent directly via P2P or indirectly via Relay Server.
    [ProtoContract]
    public class PeerToPeerInputUM : IUdpMessage
    {
        public const int BaseByteSizeEstimate = 66;
        // Used by the (rare, cold-path) disconnect frame messages, which still encode frames as a Dictionary<int, FrameInput>
        // and so need to pay for a frame number on every entry. PeerToPeerInputUM itself sends a contiguous run of frames
        // starting at startFrame, so it only pays for the frame number once per message instead of once per frame.
        public const int FrameNumberByteSizeEstimate = 4;

        // In the packet header instead of the payload, so the relay server can stamp it with the player of the connection it came from.
        // A direct P2P receiver replaces it with the player of the connection instead
        public byte senderId;

        // In the packet header instead of the payload, so the relay server can read them without deserializing. See PeerInputRecipients
        // Set by the constructor when sending, or by UdpHelper.Get when receiving
        public PeerInputRecipients recipients = null!;

        // The frames are contiguous, starting at startFrame (i.e. frame i is the input for frame startFrame + i).
        // Local player inputs are always captured frame-by-frame with no gaps, so this holds for the range of frames ever sent here.
        [ProtoMember(3)] public int startFrame;

        // Each frame's FrameInput.bits, unsigned like FrameInput sends them. A packed list instead of a list of FrameInput, since each
        // FrameInput would pay about 3 bytes of field tags and length on top of its bits. Read frames with GetFrameInput
        [ProtoMember(8, IsPacked = true)] List<uint>? frameBits;
        const int FrameBitsByteSizeEstimate = 2;

        // The first frame's FrameInput.hostBotInputs. Later frames' are in botInputChanges
        [ProtoMember(9, IsPacked = true)] List<uint>? firstFrameBotInputs;

        // Bot inputs mostly repeat frame to frame, so only the first frame carries its hostBotInputs in full. Each later frame's
        // are here instead: a bitmask of the bots whose input changed from the frame before (one uint per 32 bots), then those bots'
        // inputs in order. Frames only reference earlier frames in the same message, so a message decodes on its own even if others
        // were lost, and every frame in a message has the same bot count. See Encode and Decode
        [ProtoMember(7, IsPacked = true)] public List<uint>? botInputChanges;
        const int BotInputByteSizeEstimate = 2;

        // Every frame's bot inputs, rebuilt by Decode. Only set on a received message with bots
        List<List<uint>>? decodedBotInputs;

        // Never reliable/ordered: a lost packet would hold up every input behind it for a resend. See documentation/netcode/overview.md
        public const NetDeliveryMethod DeliveryMethod = NetDeliveryMethod.Unreliable;
        public NetDeliveryMethod netDeliveryMethod => DeliveryMethod;
        public byte id => UdpMessageId.PeerToPeerInput;

        public PeerToPeerInputUM() { }

        // Encodes frameInputs into wireFrameBits and botInputChanges, which the message keeps along with recipients. Pass lists and
        // recipients reused across calls, since this runs per recipient every frame, and don't reuse them until the message is serialized
        public PeerToPeerInputUM(int startFrame, List<FrameInput> frameInputs, List<uint> wireFrameBits, List<uint> botInputChanges,
            byte senderPlayerId, PeerInputRecipients recipients)
        {
            this.startFrame = startFrame;
            Encode(frameInputs, wireFrameBits, botInputChanges);
            this.senderId = senderPlayerId;
            this.recipients = recipients;
        }

        public int frameCount => frameBits?.Count ?? 0;

        public static int GetEstimatedBaseByteSize(int recipientCount)
        {
            return BaseByteSizeEstimate + (recipientCount - 1) * PeerInputRecipients.ByteSizeEstimate;
        }

        // For a received message, after Decode
        public FrameInput GetFrameInput(int index)
        {
            FrameInput frameInput = new FrameInput(unchecked((int)frameBits![index]));
            frameInput.hostBotInputs = decodedBotInputs?[index];
            return frameInput;
        }

        // This is more for prod builds where lidgren metrics aren't available. Counts the wire form, so it's the same before and after Decode
        public int GetEstimatedByteSize()
        {
            int byteSize = GetEstimatedBaseByteSize(recipients.count) + frameCount * FrameBitsByteSizeEstimate;
            byteSize += GetEstimatedBotInputsByteSize(firstFrameBotInputs?.Count ?? 0);
            byteSize += (botInputChanges?.Count ?? 0) * BotInputByteSizeEstimate;
            return byteSize;
        }

        static int GetEstimatedBotInputsByteSize(int botCount)
        {
            return botCount > 0 ? 3 + botCount * BotInputByteSizeEstimate : 0;
        }

        // For a message's first frame, which sends every bot input
        public static int GetEstimatedFirstFrameByteSize(FrameInput frameInput)
        {
            return FrameBitsByteSizeEstimate + GetEstimatedBotInputsByteSize(GetBotCount(frameInput));
        }

        static int GetBotCount(FrameInput frameInput)
        {
            return frameInput.hostBotInputs?.Count ?? 0;
        }

        static int GetMaskWordCount(int botCount)
        {
            return (botCount + 31) / 32;
        }

        // Frames with different bot counts (i.e. when the bot input owner changes) go in separate messages
        public static bool CanFollowInSameMessage(FrameInput prev, FrameInput frameInput)
        {
            return GetBotCount(prev) == GetBotCount(frameInput);
        }

        // For a frame after the first in a message, whose bot inputs are sent as changes from prev
        public static int GetEstimatedFollowingFrameByteSize(FrameInput prev, FrameInput frameInput)
        {
            int botCount = GetBotCount(frameInput);
            if (botCount == 0) return FrameBitsByteSizeEstimate;

            int changedCount = 0;
            for (int bot = 0; bot < botCount; bot++)
            {
                if (prev.hostBotInputs![bot] != frameInput.hostBotInputs![bot]) changedCount++;
            }
            return FrameBitsByteSizeEstimate + (GetMaskWordCount(botCount) + changedCount) * BotInputByteSizeEstimate;
        }

        // frameInputs must all have the same bot count (see CanFollowInSameMessage) and is left untouched
        void Encode(List<FrameInput> frameInputs, List<uint> wireFrameBits, List<uint> botInputChanges)
        {
            wireFrameBits.Clear();
            botInputChanges.Clear();
            for (int i = 0; i < frameInputs.Count; i++)
            {
                FrameInput frameInput = frameInputs[i];
                if (i > 0)
                {
                    FrameInput prev = frameInputs[i - 1];
                    if (!CanFollowInSameMessage(prev, frameInput))
                    {
                        throw new InvalidOperationException("Frames in one input message must have the same bot count");
                    }
                    if (GetBotCount(frameInput) > 0)
                    {
                        AppendBotInputChanges(prev.hostBotInputs!, frameInput.hostBotInputs!, botInputChanges);
                    }
                }
                wireFrameBits.Add(unchecked((uint)frameInput.bits));
            }

            frameBits = wireFrameBits;
            this.botInputChanges = botInputChanges;
            firstFrameBotInputs = frameInputs.Count > 0 && GetBotCount(frameInputs[0]) > 0 ? frameInputs[0].hostBotInputs : null;
        }

        static void AppendBotInputChanges(List<uint> prev, List<uint> current, List<uint> botInputChanges)
        {
            int maskStart = botInputChanges.Count;
            for (int word = 0; word < GetMaskWordCount(current.Count); word++)
            {
                botInputChanges.Add(0);
            }
            for (int bot = 0; bot < current.Count; bot++)
            {
                if (prev[bot] != current[bot]) botInputChanges[maskStart + bot / 32] |= 1u << (bot % 32);
            }
            for (int bot = 0; bot < current.Count; bot++)
            {
                if (prev[bot] != current[bot]) botInputChanges.Add(current[bot]);
            }
        }

        // Rebuilds every frame's full hostBotInputs after deserializing. Throws on malformed data, which drops the message
        public void Decode()
        {
            int botCount = firstFrameBotInputs?.Count ?? 0;
            int readIndex = 0;
            if (botCount > 0)
            {
                if (frameCount == 0) throw new Exception("Bot inputs without any frames");
                List<uint> prev = firstFrameBotInputs!;
                decodedBotInputs = new List<List<uint>>(frameCount) { prev };
                int maskWordCount = GetMaskWordCount(botCount);
                for (int i = 1; i < frameCount; i++)
                {
                    int maskStart = readIndex;
                    readIndex += maskWordCount;
                    if (botInputChanges == null || readIndex > botInputChanges.Count) throw new Exception("Bot input changes ended early");
                    if (botCount % 32 != 0 && botInputChanges[maskStart + maskWordCount - 1] >> (botCount % 32) != 0)
                    {
                        throw new Exception($"Bot input change mask has bits past {botCount} bots");
                    }

                    List<uint> current = new List<uint>(prev);
                    for (int bot = 0; bot < botCount; bot++)
                    {
                        if ((botInputChanges[maskStart + bot / 32] & (1u << (bot % 32))) == 0) continue;
                        if (readIndex >= botInputChanges.Count) throw new Exception("Bot input changes ended early");
                        current[bot] = botInputChanges[readIndex++];
                    }

                    decodedBotInputs.Add(current);
                    prev = current;
                }
            }

            if (readIndex != (botInputChanges?.Count ?? 0)) throw new Exception("Unread bot input changes");
        }

        public static int GetInputFrameEntryEstimatedByteSize(FrameInput input)
        {
            return FrameNumberByteSizeEstimate + input.GetEstimatedByteSize();
        }
    }

    // Who a PeerToPeerInputUM is for, with each recipient's own ack and time sync slack. Usually one player, but a message sent via the
    // relay server can list several: the relay sends each of them the same payload with only their own entry, so the sender uploads it
    // once instead of once per player (see InputSyncer.SendRelayedInputs). Written in the packet header by UdpHelper
    public class PeerInputRecipients
    {
        // Each recipient past the first: about 1 byte of id, 3 of ack and 1 of slack
        public const int ByteSizeEstimate = 5;
        const int MinEntryBytes = 3;

        public readonly List<byte> ids = new();

        // The last frame of the recipient's inputs the sender has. This double duty saves some bandwidth by avoiding a separate UDP packet
        // But it requires us to keep sending even with no frames: the ack is the heartbeat.
        // Skipping ack-only packets can stall peers waiting for old frames to be acknowledged.
        public readonly List<int> lastAckedFrames = new();

        // For time sync: how many frames of the recipient's inputs the sender had past its current frame, plus the sender's delay frames
        public readonly List<sbyte> timeSyncSlacks = new();

        public int count => ids.Count;

        public void Clear()
        {
            ids.Clear();
            lastAckedFrames.Clear();
            timeSyncSlacks.Clear();
        }

        public void Add(byte id, int lastAckedFrame, sbyte timeSyncSlack)
        {
            ids.Add(id);
            lastAckedFrames.Add(lastAckedFrame);
            timeSyncSlacks.Add(timeSyncSlack);
        }

        // Throws if malformed
        public void Read(NetIncomingMessage im)
        {
            Clear();
            byte recipientCount = im.ReadByte();
            if (recipientCount == 0 || recipientCount * MinEntryBytes > im.LengthBytes - im.PositionInBytes)
            {
                throw new Exception($"Peer input recipient count {recipientCount} is invalid");
            }
            for (int i = 0; i < recipientCount; i++)
            {
                Add(im.ReadByte(), im.ReadVariableInt32(), im.ReadSByte());
            }
        }

        // Writes every entry, or only the one at onlyIndex
        public void Write(NetOutgoingMessage om, int? onlyIndex = null)
        {
            om.Write((byte)(onlyIndex == null ? count : 1));
            for (int i = 0; i < count; i++)
            {
                if (onlyIndex != null && i != onlyIndex) continue;
                om.Write(ids[i]);
                om.WriteVariableInt32(lastAckedFrames[i]);
                om.Write(timeSyncSlacks[i]);
            }
        }

        // Matches Write with the same onlyIndex
        public int GetWriteByteSize(int? onlyIndex = null)
        {
            int byteSize = 1;
            for (int i = 0; i < count; i++)
            {
                if (onlyIndex != null && i != onlyIndex) continue;
                byteSize += 2 + GetVariableInt32ByteSize(lastAckedFrames[i]);
            }
            return byteSize;
        }

        // Lidgren's variable ints are zigzag encoded, 7 bits a byte
        static int GetVariableInt32ByteSize(int value)
        {
            uint zigzag = (uint)((value << 1) ^ (value >> 31));
            int byteSize = 1;
            while (zigzag >= 0x80)
            {
                zigzag >>= 7;
                byteSize++;
            }
            return byteSize;
        }
    }
}
