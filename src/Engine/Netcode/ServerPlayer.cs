using Lidgren.Network;

namespace Royale2D
{
    public class ServerPlayer
    {
        public SyncedPlayerData data;
        public ServerPlayerSyncedInputs syncedInputs;
        public NetConnection? udpConnection;
        public NetConnection? natPunchthruConnection;
        // The joinToken from the PlayerRequestData that created this player - see RelayServerMatch.AddPlayer and
        // PlayerRequestData.joinToken. Server-local only, never synced to clients, since it proves a request or connection comes from this player.
        public string joinToken = "";
        // The address the player joined from over TCP, for the match's ban list. Server-local only
        public string joinIp = "";
        public float secondsWithoutUdp;

        public ServerPlayer(SyncedPlayerData data)
        {
            this.data = data;
            syncedInputs = new ServerPlayerSyncedInputs(data);
        }

        public bool HasJoinToken(string token)
        {
            return joinToken != "" && token == joinToken;
        }
    }
}
