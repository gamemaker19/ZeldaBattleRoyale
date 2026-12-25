using System.Net.Sockets;
using Shared;

namespace Royale2D
{
    // Turns low-level relay connection failures into messages a player can act on. The raw cause is logged so bug reports still have it.
    public static class RelayErrorMessages
    {
        // Lidgren's own reject reason when the client and server app identifiers (game versions) differ
        const string WrongApplicationIdentifierReason = "Wrong application identifier!";

        public static string ForTcpConnectFailure(Exception e, string host)
        {
            Logger.LogRelease($"TCP connect to relay server {host}:{RelayServer.baseTcpPort} failed: {e}");

            SocketError socketError = e is SocketException socketException ? socketException.SocketErrorCode : SocketError.Success;
            if (e is TimeoutException || socketError == SocketError.TimedOut)
            {
                return $"No response from the server. Check the address, and that its firewall allows TCP port {RelayServer.baseTcpPort}.";
            }

            switch (socketError)
            {
                case SocketError.ConnectionRefused:
                    return "The server refused the connection. Make sure the relay server is running and the address is right.";
                case SocketError.HostNotFound:
                case SocketError.NoData:
                case SocketError.TryAgain:
                    return "Couldn't find that server address.";
                case SocketError.NetworkUnreachable:
                case SocketError.HostUnreachable:
                case SocketError.NetworkDown:
                    // Mac's Local Network privacy setting fails LAN connects as unreachable, even when the network is fine
                    if (OperatingSystem.IsMacOS())
                    {
                        return "Couldn't reach the server. Check your connection, and that the game is allowed in System Settings > Privacy & Security > Local Network.";
                    }
                    return "Couldn't reach the server. Check your internet connection.";
                default:
                    return "Couldn't connect to the server: " + e.Message;
            }
        }

        public static string ForTcpRequestFailure(Exception e)
        {
            Logger.LogRelease($"Relay server TCP request failed: {e}");

            if (e is IOException { InnerException: SocketException { SocketErrorCode: SocketError.TimedOut } })
            {
                return "The server took too long to respond.";
            }

            if (e is IOException or SocketException or ObjectDisposedException)
            {
                return "Lost connection to the server.";
            }

            return e.Message;
        }

        // rejectReason is the disconnect reason the server sent back, or null/empty if it never responded
        public static string ForUdpConnectFailure(string? rejectReason, string host, int port)
        {
            Logger.LogRelease($"UDP connect to relay server {host}:{port} failed. Reject reason: {(string.IsNullOrEmpty(rejectReason) ? "none" : rejectReason)}");

            if (rejectReason == WrongApplicationIdentifierReason)
            {
                return "Client and server versions are incompatible with each other.";
            }

            if (!string.IsNullOrEmpty(rejectReason))
            {
                return "The server rejected the connection: " + rejectReason;
            }

            return $"The server didn't respond over UDP. Check that its firewall allows UDP port {port}.";
        }
    }
}
