namespace Royale2D
{
    public static class MatchDisconnectMessages
    {
        public const string ManualLeaveReason = "Manually left";
        public const string CrashedReason = "Game crashed.";
        public const string RelayMatchCrashedReason = "Relay server error.";
        public const string ServerShutdownReason = "Server shutdown.";
        public const string RestartingMatchReason = "Restarting match.";
        public const string PlayerLeftChoosingSpawnItemsReason = "A player left while choosing items.";
        public const string KickedReason = "Kicked by the host.";
        const string HostLeftAlert = "The host left, so the match ended.";

        public static PlayerDisconnectType GetPlayerDisconnectType(string reason)
        {
            return reason switch
            {
                ManualLeaveReason => PlayerDisconnectType.Left,
                KickedReason => PlayerDisconnectType.Kicked,
                _ => PlayerDisconnectType.Disconnected,
            };
        }

        // Someone chose to end the connection (left, closed the game, restarted, stopped the server), as opposed to a network failure or error.
        // A remote player's process being killed outright never sends a reason, so it shows up as a timeout and counts as unintentional
        public static bool IsIntentionalDisconnect(string reason)
        {
            return reason is ManualLeaveReason or RestartingMatchReason or ServerShutdownReason or HostLeftAlert or PlayerLeftChoosingSpawnItemsReason or KickedReason;
        }

        // reason is the disconnect reason from the relay server's connection, either sent by the server or Lidgren's own (i.e. a timeout)
        public static string GetMatchDisconnectAlert(string reason, bool isClient)
        {
            // A host running the relay in-process shuts it down with its own leave reason when it leaves
            if (reason == ManualLeaveReason && isClient)
            {
                return HostLeftAlert;
            }

            if (reason == CrashedReason && isClient)
            {
                return "The host's game crashed, so the match ended.";
            }

            if (reason == RelayMatchCrashedReason)
            {
                return "The server ran into an error and closed the match.";
            }

            if (reason == ServerShutdownReason)
            {
                return "The server was shut down.";
            }

            if (reason == KickedReason)
            {
                return "You were kicked from the match by the host.";
            }

            if (reason == PlayerLeftChoosingSpawnItemsReason)
            {
                return "A player left while choosing items, so the match ended.";
            }

            if (reason.Contains("timed out", StringComparison.OrdinalIgnoreCase))
            {
                return "Lost connection to the server: it stopped responding. Check your internet connection.";
            }

            return string.IsNullOrEmpty(reason) ? "Disconnected from the match." : "Disconnected from the match: " + reason;
        }

        public static string GetKillFeedText(SyncedPlayerData player)
        {
            if (player.disconnectType == PlayerDisconnectType.Left)
            {
                return player.name + " left match.";
            }

            if (player.disconnectType == PlayerDisconnectType.Kicked)
            {
                return player.name + " was kicked by the host.";
            }

            return player.name + " disconnected from match.";
        }
    }
}
