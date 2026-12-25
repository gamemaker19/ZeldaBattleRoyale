using ProtoBuf;

namespace Royale2D
{
    [ProtoContract]
    public class ChangeMatchSettingsRequest : ITcpRequest
    {
        [ProtoMember(1)] public int matchId;
        [ProtoMember(2)] public MatchSettings settings = new MatchSettings();
        [ProtoMember(3)] public byte requesterPlayerId;
        [ProtoMember(4)] public string requesterJoinToken = "";
        public char tcpMessageId => TcpMessageId.ChangeMatchSettings;

        public ChangeMatchSettingsRequest()
        {
        }

        public ChangeMatchSettingsRequest(int matchId, MatchSettings settings, byte requesterPlayerId, string requesterJoinToken)
        {
            this.matchId = matchId;
            this.settings = settings;
            this.requesterPlayerId = requesterPlayerId;
            this.requesterJoinToken = requesterJoinToken;
        }
    }
}
