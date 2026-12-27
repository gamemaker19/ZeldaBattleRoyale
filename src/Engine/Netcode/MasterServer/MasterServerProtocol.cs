using System.Net;
using Lidgren.Network;
using ProtoBuf;

namespace Royale2D
{
    // Messages to and from the master server. They're sent unconnected, which skips Lidgren's game version check, so one master server can
    // serve every game version. Anything can get lost, so senders repeat themselves until they get what they need
    public static class MasterServerProtocol
    {
        public const int UdpPort = 10500;
        const int HeaderBytes = sizeof(byte) + sizeof(ushort);

        // Pads the message up to minBytes. Replies are never bigger than their request, so a request with a forged sender can't be used to flood
        // someone with bigger replies
        public static void Send<T>(NetPeer peer, IPEndPoint recipient, T message, int minBytes = 0) where T : IMasterMessage
        {
            byte[] payload = NetcodeSerialization.Serialize(message);
            NetOutgoingMessage om = peer.CreateMessage(Math.Max(minBytes, HeaderBytes + payload.Length));
            om.Write(message.id);
            om.Write((ushort)payload.Length);
            om.Write(payload);
            int paddingBytes = minBytes - HeaderBytes - payload.Length;
            if (paddingBytes > 0) om.Write(new byte[paddingBytes]);
            peer.SendUnconnectedMessage(om, recipient);
        }

        public static int GetMessageBytes<T>(T message) where T : IMasterMessage
        {
            return HeaderBytes + NetcodeSerialization.Serialize(message).Length;
        }

        // Null if it's malformed or not a master server message, since anyone can send anything
        public static IMasterMessage? TryRead(NetIncomingMessage im)
        {
            try
            {
                byte id = im.ReadByte();
                ushort payloadLength = im.ReadUInt16();
                if (payloadLength > im.LengthBytes - im.PositionInBytes) return null;
                var payload = new ReadOnlySpan<byte>(im.Data, im.PositionInBytes, payloadLength);
                return id switch
                {
                    MasterMessageId.Register => NetcodeSerialization.Deserialize<MasterRegister>(payload),
                    MasterMessageId.RegisterReply => NetcodeSerialization.Deserialize<MasterRegisterReply>(payload),
                    MasterMessageId.Unregister => NetcodeSerialization.Deserialize<MasterUnregister>(payload),
                    MasterMessageId.ListRequest => NetcodeSerialization.Deserialize<MasterListRequest>(payload),
                    MasterMessageId.ListReply => NetcodeSerialization.Deserialize<MasterListReply>(payload),
                    MasterMessageId.JoinRequest => NetcodeSerialization.Deserialize<MasterJoinRequest>(payload),
                    MasterMessageId.JoinReply => NetcodeSerialization.Deserialize<MasterJoinReply>(payload),
                    _ => null
                };
            }
            catch
            {
                return null;
            }
        }

        // Null unless both are a valid IPv4 address and port
        public static IPEndPoint? TryParseEndPoint(string? ip, int port)
        {
            return IPAddress.TryParse(ip, out IPAddress? address) && address.AddressFamily == System.Net.Sockets.AddressFamily.InterNetwork &&
                port is > 0 and <= ushort.MaxValue ? new IPEndPoint(address, port) : null;
        }
    }

    public static class MasterMessageId
    {
        public const byte Register = 1;
        public const byte RegisterReply = 2;
        public const byte Unregister = 3;
        public const byte ListRequest = 4;
        public const byte ListReply = 5;
        public const byte JoinRequest = 6;
        public const byte JoinReply = 7;
    }

    public interface IMasterMessage
    {
        public byte id { get; }
    }

    // Host to master, from the match's own socket. Repeated for as long as the match runs, which also keeps the host's router mapping open
    [ProtoContract]
    public class MasterRegister : IMasterMessage
    {
        [ProtoMember(1)] public string backCompatId = "";
        // Only the host knows it, so no one else can change its registration
        [ProtoMember(2)] public string hostToken = "";
        // From the master's last reply, which proves the host really is at the address it sends from. 0 before the first one
        [ProtoMember(3)] public ulong confirmKey;
        // The id it had before, so a master server that restarted can give it back. 0 if none
        [ProtoMember(4)] public int matchId;
        [ProtoMember(5)] public string matchName = "";
        [ProtoMember(6)] public int playerCount;
        [ProtoMember(7)] public bool isOpen;
        [ProtoMember(8)] public bool isPrivate;
        [ProtoMember(9)] public string localIpv4 = "";
        [ProtoMember(10)] public int localPort;
        public byte id => MasterMessageId.Register;
    }

    [ProtoContract]
    public class MasterRegisterReply : IMasterMessage
    {
        [ProtoMember(1)] public int matchId;
        [ProtoMember(2)] public ulong confirmKey;
        [ProtoMember(3)] public bool confirmed;
        [ProtoMember(4)] public string error = "";
        public byte id => MasterMessageId.RegisterReply;
    }

    [ProtoContract]
    public class MasterUnregister : IMasterMessage
    {
        [ProtoMember(1)] public string hostToken = "";
        public byte id => MasterMessageId.Unregister;
    }

    [ProtoContract]
    public class MasterListRequest : IMasterMessage
    {
        [ProtoMember(1)] public string backCompatId = "";
        [ProtoMember(2)] public int offset;
        public byte id => MasterMessageId.ListRequest;
    }

    [ProtoContract]
    public class OpenMatchInfo
    {
        [ProtoMember(1)] public int matchId;
        [ProtoMember(2)] public string matchName = "";
        [ProtoMember(3)] public int playerCount;
    }

    // As many matches as fit in one packet, starting at offset
    [ProtoContract]
    public class MasterListReply : IMasterMessage
    {
        [ProtoMember(1)] public int offset;
        [ProtoMember(2)] public int totalCount;
        [ProtoMember(3)] public List<OpenMatchInfo> matches = new();
        public byte id => MasterMessageId.ListReply;
    }

    // Joiner to master, from each socket that will connect to the host. Every one makes the master introduce that socket to the host again,
    // with Lidgren's own NAT introduction messages
    [ProtoContract]
    public class MasterJoinRequest : IMasterMessage
    {
        [ProtoMember(1)] public string backCompatId = "";
        [ProtoMember(2)] public int matchId;
        [ProtoMember(3)] public string localIpv4 = "";
        [ProtoMember(4)] public int localPort;
        // Comes back with the punches, which proves they're from this introduction
        [ProtoMember(5)] public string token = "";
        public byte id => MasterMessageId.JoinRequest;
    }

    // Lidgren's introduction only reports success, so this says why there was none, or that there was one and only the punching can fail
    [ProtoContract]
    public class MasterJoinReply : IMasterMessage
    {
        // Empty if the joiner was introduced
        [ProtoMember(1)] public string error = "";
        public byte id => MasterMessageId.JoinReply;
    }
}
