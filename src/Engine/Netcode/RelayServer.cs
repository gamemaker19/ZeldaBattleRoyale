using Lidgren.Network;
using Shared;

namespace Royale2D
{
    // Runs a single match inside the host's game
    public class RelayServer
    {
        public const int UdpPort = 10000;

        readonly object matchLock = new object();
        RelayServerMatch match;
        public bool disconnected => match.disconnected;
        // Null for a LAN match
        public readonly MatchRegistration? registration;

        public RelayServer(MatchSettings settings, string hostJoinToken, MatchRegistration? registration = null)
        {
            this.registration = registration;
            match = StartMatch(settings, hostJoinToken, OpenUdpServer());
        }

        // The new match takes over the old one's socket, so the other players can rejoin at the same address
        public void RestartMatch(MatchSettings settings, string hostJoinToken)
        {
            lock (matchLock)
            {
                NetServer udpServer = match.TryRetire() ? match.server : OpenUdpServer();
                match = StartMatch(settings, hostJoinToken, udpServer);
            }
        }

        RelayServerMatch StartMatch(MatchSettings settings, string hostJoinToken, NetServer udpServer)
        {
            settings.matchId = registration == null ? 1 : registration.matchId;
            settings.matchName = MatchSettings.SanitizeMatchName(settings.matchName);
            var newMatch = new RelayServerMatch(this, settings, hostJoinToken, udpServer);
            newMatch.Start();
            Log("Started match on map " + settings.mapName + " and port " + UdpPort);
            return newMatch;
        }

        NetServer OpenUdpServer()
        {
            NetPeerConfiguration config = new NetPeerConfiguration(Versions.BackCompatId);
            config.MaximumConnections = NetcodeConfig.MaxConnections * 2;
            config.MaximumTransmissionUnit = NetcodeConfig.MaxUdpPacketBytes;
            config.Port = UdpPort;
            config.AutoFlushSendQueue = false;
            config.PingInterval = NetcodeConfig.PingIntervalSeconds;
            config.ConnectionTimeout = NetcodeConfig.RelayConnectionTimeoutSeconds;
            config.AcceptIncomingConnections = true;
            if (registration != null)
            {
                config.EnableMessageType(NetIncomingMessageType.UnconnectedData);
                // Lets Lidgren answer introductions. It can't check that they're from the master server, so anyone who knows this address
                // can make it send a few small packets elsewhere
                config.EnableMessageType(NetIncomingMessageType.NatIntroductionSuccess);
            }
#if DEBUG
            config.SimulatedMinimumLatency = NetcodeConfig.SimulatedMinimumLatency;
            config.SimulatedLoss = NetcodeConfig.SimulatedLoss;
            config.SimulatedDuplicatesChance = NetcodeConfig.SimulatedDuplicatesChance;
#endif
            NetServer udpServer = new NetServer(config);
            try
            {
                udpServer.Start();
            }
            catch (Exception ex)
            {
                Log($"Failed to open UDP port {UdpPort}: {ex}", true);
                throw new Exception($"Couldn't open UDP port {UdpPort} for the match. Another program, or another match on this computer, may be using it.", ex);
            }
            return udpServer;
        }

        public void Disconnect(string message)
        {
            lock (matchLock)
            {
                match.Disconnect(message);
            }
        }

        const long RequestExceptionLogIntervalMs = 10000;
        long? lastRequestExceptionLogTime;
        int skippedRequestExceptions;

        // Anyone can cause these by sending bad requests, so they're throttled or they'd push everything else out of the log. Match thread only
        public void LogRequestException(string message)
        {
            long now = Environment.TickCount64;
            if (now - lastRequestExceptionLogTime < RequestExceptionLogIntervalMs)
            {
                skippedRequestExceptions++;
                return;
            }

            if (skippedRequestExceptions > 0) message += $"\n({skippedRequestExceptions} earlier request exceptions weren't logged)";
            lastRequestExceptionLogTime = now;
            skippedRequestExceptions = 0;
            Log(message, true);
        }

        public void Log(string message, bool logInRelease = false)
        {
            message = "Relay Server: " + message;
            if (logInRelease)
            {
                Logger.LogRelease(message);
            }
            else
            {
                Logger.Log(message);
            }
        }
    }
}
