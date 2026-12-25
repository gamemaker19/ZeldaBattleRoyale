using ProtoBuf;

namespace Royale2D
{
    [ProtoContract]
    public class SetMatchRestartingRequest : ITcpRequest
    {
        [ProtoMember(1)] public int matchId;
        [ProtoMember(2)] public byte requesterPlayerId;
        [ProtoMember(3)] public string requesterJoinToken = "";
        public char tcpMessageId => TcpMessageId.SetRestarting;

        public SetMatchRestartingRequest()
        {
        }

        public SetMatchRestartingRequest(int matchId, byte requesterPlayerId, string requesterJoinToken)
        {
            this.matchId = matchId;
            this.requesterPlayerId = requesterPlayerId;
            this.requesterJoinToken = requesterJoinToken;
        }
    }
}
