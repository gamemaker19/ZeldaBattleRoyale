using ProtoBuf;

namespace Royale2D
{
    [ProtoContract]
    public class PlayerRequestData
    {
        [ProtoMember(1)] public string name = "";
        [ProtoMember(2)] public string skin = "";
        // Stable per-process id (see OnlineMatch.JoinToken) so a retried join re-attaches to the player it already created.
        // Never persisted or shown to players.
        [ProtoMember(3)] public string joinToken = "";
        [ProtoMember(5)] public bool swapItemsWhenFull;

        public PlayerRequestData() { }

        public PlayerRequestData(string name, string skin, bool swapItemsWhenFull)
        {
            this.name = name;
            this.skin = skin;
            this.swapItemsWhenFull = swapItemsWhenFull;
        }
    }
}
