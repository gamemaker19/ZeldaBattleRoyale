using ProtoBuf;

namespace Royale2D
{
    [ProtoContract]
    public class CreateMatchResponse
    {
        [ProtoMember(1)] public MatchSettings settings = null!;
        [ProtoMember(2)] public int udpPort;
        [ProtoMember(3)] public SyncedPlayerData playerData = null!;
        [ProtoMember(4)] public List<SyncedPlayerData> playerDatas = new();

        public CreateMatchResponse()
        {
        }

        public CreateMatchResponse(MatchSettings settings, int udpPort, SyncedPlayerData playerData, List<SyncedPlayerData>? playerDatas = null)
        {
            this.settings = settings;
            this.udpPort = udpPort;
            this.playerData = playerData;
            this.playerDatas = playerDatas ?? new List<SyncedPlayerData> { playerData };
        }
    }
}
