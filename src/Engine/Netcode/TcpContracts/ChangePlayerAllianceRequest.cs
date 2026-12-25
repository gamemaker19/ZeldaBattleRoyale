using ProtoBuf;

namespace Royale2D
{
    [ProtoContract]
    public class ChangePlayerAllianceRequest : ITcpRequest
    {
        [ProtoMember(1)] public int matchId;
        [ProtoMember(2)] public byte playerId;
        [ProtoMember(3)] public int alliance;
        [ProtoMember(4)] public byte requesterPlayerId;
        [ProtoMember(5)] public string requesterJoinToken = "";
        public char tcpMessageId => TcpMessageId.ChangeAlliance;

        public ChangePlayerAllianceRequest()
        {
        }

        public ChangePlayerAllianceRequest(int matchId, byte playerId, int alliance, byte requesterPlayerId, string requesterJoinToken)
        {
            this.matchId = matchId;
            this.playerId = playerId;
            this.alliance = alliance;
            this.requesterPlayerId = requesterPlayerId;
            this.requesterJoinToken = requesterJoinToken;
        }
    }
}
