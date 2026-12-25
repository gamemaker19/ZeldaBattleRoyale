using ProtoBuf;

namespace Royale2D
{
    [ProtoContract]
    public class PlayerRequestData
    {
        [ProtoMember(1)] public string name = "";
        [ProtoMember(2)] public string skin = "";
        // Stable per-process id (see OnlineMatch.JoinToken) so a retried Create/Join request - after the server
        // already added a player but the client never got/processed the response - re-attaches to that same
        // player instead of the server creating a duplicate. Never persisted or shown to players.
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
