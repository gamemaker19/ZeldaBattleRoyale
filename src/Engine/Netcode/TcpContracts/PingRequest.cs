using ProtoBuf;

namespace Royale2D
{
    [ProtoContract]
    public class PingRequest : ITcpRequest
    {
        public char tcpMessageId => TcpMessageId.Ping;
    }
}
