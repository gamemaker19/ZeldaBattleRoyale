using Shared;

namespace Royale2D
{
    // Turns low-level relay connection failures into messages a player can act on. The raw cause is logged so bug reports still have it.
    public static class RelayErrorMessages
    {
        // Lidgren's own reject reason when the client and server app identifiers (game versions) differ
        const string WrongApplicationIdentifierReason = "Wrong application identifier!";

        public const string PunchFailedError = "Couldn't get through to the host. One of your routers may not allow direct connections. Try another network, or a VPN with the host.";

        public static string ForAddressFailure(Exception e, string host)
        {
            Logger.LogRelease($"Couldn't start connecting to {host}: {e}");
            return "Couldn't find that address.";
        }

        // disconnectReason is null/empty if the host never responded. Once connected, it's the match's own reason for refusing the join
        public static string ForConnectFailure(string? disconnectReason, bool connected, string host, int port, bool viaMasterServer)
        {
            Logger.LogRelease($"UDP connect to {host}:{port} failed. Connected: {connected}, reason: {(string.IsNullOrEmpty(disconnectReason) ? "none" : disconnectReason)}");

            if (disconnectReason == WrongApplicationIdentifierReason)
            {
                return "You and the host are on incompatible game versions.";
            }

            if (!string.IsNullOrEmpty(disconnectReason))
            {
                return connected ? disconnectReason : "The host rejected the connection: " + disconnectReason;
            }

            if (viaMasterServer)
            {
                return PunchFailedError;
            }

            string message = $"No response from the host. Check the address, that the match is still open, and that the host's firewall allows UDP port {port}.";
            // Mac's Local Network privacy setting silently blocks LAN connects, even when the network is fine
            if (OperatingSystem.IsMacOS()) message += " Also check that the game is allowed in System Settings > Privacy & Security > Local Network.";
            return message;
        }
    }
}
