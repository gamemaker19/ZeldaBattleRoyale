using ProtoBuf;

namespace Royale2D
{
    [ProtoContract]
    public class GetOpenMatchesRequest : ITcpRequest
    {
        public char tcpMessageId => TcpMessageId.GetOpenMatches;
    }
}
