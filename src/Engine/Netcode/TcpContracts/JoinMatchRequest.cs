using ProtoBuf;

namespace Royale2D
{
    [ProtoContract]
    public class JoinMatchRequest : ITcpRequest
    {
        [ProtoMember(1)] public int matchId;
        [ProtoMember(2)] public PlayerRequestData playerRequestData = null!;
        public char tcpMessageId => TcpMessageId.Join;

        public JoinMatchRequest()
        {
        }

        public JoinMatchRequest(int matchId, PlayerRequestData playerRequestData)
        {
            this.matchId = matchId;
            this.playerRequestData = playerRequestData;
        }
    }
}
