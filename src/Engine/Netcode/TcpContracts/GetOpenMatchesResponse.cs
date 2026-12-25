using ProtoBuf;

namespace Royale2D
{
    [ProtoContract]
    public class OpenMatchInfo
    {
        [ProtoMember(1)] public int matchId;
        [ProtoMember(2)] public string matchName = "";

        public OpenMatchInfo()
        {
        }

        public OpenMatchInfo(int matchId, string matchName)
        {
            this.matchId = matchId;
            this.matchName = matchName;
        }
    }

    [ProtoContract]
    public class GetOpenMatchesResponse
    {
        [ProtoMember(1)] public List<OpenMatchInfo> matches = new();

        public GetOpenMatchesResponse()
        {
        }

        public GetOpenMatchesResponse(List<OpenMatchInfo> matches)
        {
            this.matches = matches;
        }
    }
}
