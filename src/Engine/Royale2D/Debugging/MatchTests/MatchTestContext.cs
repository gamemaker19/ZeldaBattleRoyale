namespace Royale2D
{
    // What a MatchTest's check sees. One per process, for the whole match
    public class MatchTestContext
    {
        public readonly World world;
        public readonly OnlineMatch match;
        public readonly int playerIndex;
        public int elapsedFrames;
        public bool timedOut;

        // Lobby, join and match start traffic is fixed per match, so counting it would make short matches look more expensive
        public const int NetRateStartFrame = 2 * 60;
        long netRateStartSentBytes;
        long netRateStartReceivedBytes;
        bool netRateStarted;

        public bool isHost => playerIndex == 0;
        public bool desyncDetected => match.desyncDetected;
        public float elapsedSeconds => elapsedFrames / 60f;

        public MatchTestContext(World world, OnlineMatch match, int playerIndex)
        {
            this.world = world;
            this.match = match;
            this.playerIndex = playerIndex;
        }

        // Called every world frame by the runner
        public void UpdateNetRateStart()
        {
            if (netRateStarted || world.frameNum < NetRateStartFrame) return;
            netRateStarted = true;
            (netRateStartSentBytes, netRateStartReceivedBytes) = match.GetTotalNetBytes();
        }

        // Bytes per game second since NetRateStartFrame, or null before then
        public (float sent, float received)? GetNetRatesPerGameSec()
        {
            float seconds = (world.frameNum - NetRateStartFrame) / 60f;
            if (!netRateStarted || seconds <= 0) return null;

            (long sent, long received) = match.GetTotalNetBytes();
            return ((sent - netRateStartSentBytes) / seconds, (received - netRateStartReceivedBytes) / seconds);
        }

        public bool IsMatchOver()
        {
            return world.gameMode.IsOver();
        }

        public int LivingCharacterCount()
        {
            return world.characters.Count(c => c.IsAlive());
        }

        // Other human players the relay server has marked as gone
        public List<SyncedPlayerData> GetDepartedPlayers()
        {
            return match.players.Where(p => !p.isBot && p.id != match.mainPlayerId && p.disconnected).ToList();
        }
    }
}
