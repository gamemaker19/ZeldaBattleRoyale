using ProtoBuf;

namespace Royale2D
{
    // A player's own player choice spawn item picks, submitted once the host starts
    [ProtoContract]
    public class SetPlayerSpawnItemsRequest : ITcpRequest
    {
        [ProtoMember(1)] public int matchId;
        [ProtoMember(2)] public byte playerId;
        [ProtoMember(3)] public List<Shared.SpawnItem> spawnItems = [];
        [ProtoMember(4)] public string joinToken = "";
        public char tcpMessageId => TcpMessageId.SetSpawnItems;

        public SetPlayerSpawnItemsRequest()
        {
        }

        public SetPlayerSpawnItemsRequest(int matchId, byte playerId, List<Shared.SpawnItem> spawnItems, string joinToken)
        {
            this.matchId = matchId;
            this.playerId = playerId;
            this.spawnItems = spawnItems;
            this.joinToken = joinToken;
        }
    }
}
