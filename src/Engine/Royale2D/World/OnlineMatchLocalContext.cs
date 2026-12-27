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
    }
}
