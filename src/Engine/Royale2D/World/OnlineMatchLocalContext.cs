namespace Royale2D
{
    public enum CreateOrJoinMenuMode
    {
        Lan,
        Internet
    }

    public class OnlineMatchLocalContext
    {
        const string LocalRelayServerIp = "localhost";

        public CreateOrJoinMenuMode mode;

        // Should the relay server be run in-process?
        public bool inProcRelayServer;

        // Ip address (or hostname) of the relay server to connect to. Can be "localhost" for creating to, or connecting to a server locally (the latter is mostly for debug purposes)
        public string relayServerIp = "";
        // Shown in the lobby. LAN shows the ip since others type it in to join. Internet shows the name instead, so screenshots and
        // streams don't give away the address of a self hosted server
        public string lobbyServerText = "";

        // The master server that lists the match. Null for LAN
        public string? masterServerHost;
        // The match to join through the master server
        public int matchId;

        // Blocks on DNS. Null for LAN matches and the host's own connection, which don't need introducing
        public HostIntroducer? CreateIntroducer()
        {
            if (masterServerHost == null || inProcRelayServer) return null;
            return new HostIntroducer(MasterServerClient.Resolve(masterServerHost), matchId, Helpers.GetLocalIpv4Address());
        }

        static string GetIpText(string ip) => string.IsNullOrEmpty(ip) ? "" : "Ip: " + ip;

        public static OnlineMatchLocalContext CreateForLanHost()
        {
            string localDisplayIp = Helpers.GetLocalIpv4AddressForDisplay();
            return new OnlineMatchLocalContext
            {
                mode = CreateOrJoinMenuMode.Lan,
                inProcRelayServer = true,
                relayServerIp = LocalRelayServerIp,
                lobbyServerText = GetIpText(localDisplayIp)
            };
        }

        public static OnlineMatchLocalContext CreateForLanJoin(string relayServerIp)
        {
            return new OnlineMatchLocalContext
            {
                mode = CreateOrJoinMenuMode.Lan,
                inProcRelayServer = false,
                relayServerIp = relayServerIp,
                lobbyServerText = GetIpText(relayServerIp)
            };
        }

        public static OnlineMatchLocalContext CreateForInternetHost(InternetServerInfo server)
        {
            return new OnlineMatchLocalContext
            {
                mode = CreateOrJoinMenuMode.Internet,
                inProcRelayServer = true,
                relayServerIp = LocalRelayServerIp,
                masterServerHost = server.host,
                lobbyServerText = "Server: " + server.displayName
            };
        }

        public static OnlineMatchLocalContext CreateForInternetJoin(InternetServerInfo server, int matchId)
        {
            return new OnlineMatchLocalContext
            {
                mode = CreateOrJoinMenuMode.Internet,
                inProcRelayServer = false,
                masterServerHost = server.host,
                matchId = matchId,
                lobbyServerText = "Server: " + server.displayName
            };
        }
    }
}
