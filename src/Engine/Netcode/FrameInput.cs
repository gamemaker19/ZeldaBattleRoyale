using ProtoBuf;

namespace Royale2D
{
    [ProtoContract]
    public struct FrameInput
    {
        public const int ByteSizeEstimate = 4;
        // A packed bot input is usually 1-2 bytes, more with a special action. Input chunks that come out bigger than estimated
        // are split by their real size before sending
        const int BotInputByteSizeEstimate = 2;

        public int bits;
        // Sent unsigned, since a special action argument can set the top bit, and protobuf sends every negative int as 10 bytes
        [ProtoMember(1)]
        uint wireBits
        {
            get => unchecked((uint)bits);
            set => bits = unchecked((int)value);
        }
        // The bot input owner controls bots in online matches and is the only one that sets/sends these.
        // Each of these corresponds to bot1, bot2, etc on each local client in that order
        // (Bots are "lightweight" and do not have a server-side player representation)
        // One FrameInput can't be split across packets, so with every bot's input it must fit in NetcodeConfig.MaxUdpPacketBytes on its own.
        // Nothing enforces this: a frame over it is never sent, stalling the match. At the max bot count it's currently well under half
        // (a few hundred bytes), so mind it when adding bots or widening bot inputs
        // A direct list of ints (as opposed to FrameInput) is more byte and serialization efficient
        // Packed so each input doesn't pay for its own field tag. Unsigned like wireBits, so a special action argument setting the
        // top bit costs 5 bytes instead of 10. Read them with GetHostBotBits
        [ProtoMember(3, IsPacked = true)] public List<uint>? hostBotInputs;

        public int GetHostBotBits(int botIndex)
        {
            return unchecked((int)hostBotInputs![botIndex]);
        }

        public FrameInput()
        {
        }

        public FrameInput(int bits)
        {
            this.bits = bits;
        }

        public override string ToString()
        {
            if (hostBotInputs != null)
            {
                return $"{bits}, bot inputs: {hostBotInputs.Count}";
            }

            return bits.ToString();
        }

        public int GetEstimatedByteSize()
        {
            int byteSize = ByteSizeEstimate;
            if (hostBotInputs != null)
            {
                byteSize += 2 + hostBotInputs.Count * BotInputByteSizeEstimate;
            }
            return byteSize;
        }

        public bool EqualTo(FrameInput other)
        {
            return bits == other.bits
                && HostBotInputsEqual(other.hostBotInputs);
        }

        bool HostBotInputsEqual(List<uint>? otherHostBotInputs)
        {
            if (hostBotInputs == null || otherHostBotInputs == null)
            {
                return hostBotInputs == otherHostBotInputs;
            }

            if (hostBotInputs.Count != otherHostBotInputs.Count)
            {
                return false;
            }

            for (int i = 0; i < hostBotInputs.Count; i++)
            {
                if (hostBotInputs[i] != otherHostBotInputs[i])
                {
                    return false;
                }
            }

            return true;
        }
    }
}
