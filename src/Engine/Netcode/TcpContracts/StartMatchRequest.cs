using ProtoBuf;

namespace Royale2D
{
    [ProtoContract]
    public class StartMatchRequest : ITcpRequest
    {
        [ProtoMember(1)] public int matchId;
        [ProtoMember(2)] public byte requesterPlayerId;
        [ProtoMember(3)] public string requesterJoinToken = "";
        public char tcpMessageId => TcpMessageId.Start;

        public StartMatchRequest()
        {
        }

        public StartMatchRequest(int matchId, byte requesterPlayerId, string requesterJoinToken)
        {
            this.matchId = matchId;
            this.requesterPlayerId = requesterPlayerId;
            this.requesterJoinToken = requesterJoinToken;
        }
    }
}
