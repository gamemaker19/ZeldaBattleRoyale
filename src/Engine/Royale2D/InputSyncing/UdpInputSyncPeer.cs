using Lidgren.Network;
using Shared;
using System.Net;

namespace Royale2D
{
    public enum DirectP2PConnectionMode
    {
        Lan,
        Ipv6,
        Ipv4NatPunchthru
    }

    public struct DirectP2PEndpoint
    {
        public string ip;
        public int port;
        public DirectP2PConnectionMode mode;
        public bool acceptorPunches;

        public DirectP2PEndpoint(string ip, int port, DirectP2PConnectionMode mode, bool acceptorPunches)
        {
            this.ip = ip;
            this.port = port;
            this.mode = mode;
            this.acceptorPunches = acceptorPunches;
        }
    }

    public class PlayerConnection
    {
        public int remotePlayerId;
        public DirectP2PConnectionMode mode;
        public NetConnection? connection;
        public int connectAttempts;
        public double nextConnectAttemptTime;
        public bool connectedOnce;
        // When the current connection was established, -1 while not connected
        public double connectedTime = -1;
        public double lastReceiveTime;
        public bool slowerThanRelay;
        public bool failed;
        // When the accepting side stops punching for this mode, -1 before it starts
        public double punchUntilTime = -1;

        public PlayerConnection(int remotePlayerId, DirectP2PConnectionMode mode)
        {
            this.remotePlayerId = remotePlayerId;
            this.mode = mode;
        }
    }

    // Direct P2P UDP connection to all other players, only used if P2P match setting is on, functioning as a useful IP routing path shortcut
    // for input syncing to reduce delay netcode input lag by half or more (this is huge!) by avoiding having to go thru relay server first.
    // The downside is more connections and complexity, and if you want this to work over the internet, it requires Ipv6 or NAT punchthru,
    // both of which are not 100% reliable or available. If playing on a VPN, direct connections should generally work without Ipv6 or NAT punchthru
    // as every ip address on that private network should be visible to every other one without any fuss
    // Note, there will always be a relay server connection for syncing less time sensitive data, and it will fall back to that if the direct connection breaks
    // or if it's actually slower (uncommon but not rare enough to ignore)
    public class UdpInputSyncPeer
    {
        const int MaxConnectAttempts = 5;
        const double ConnectRetrySeconds = 2;
        const double PunchIntervalSeconds = 1;
        const double StableConnectionSeconds = 10;
        // Inputs are sent every frame, so this much silence means the direct connection has likely stalled
        const double DirectSilenceSeconds = 0.25;
        // Hysteresis so round trip time noise doesn't keep flipping between the two
        const double SlowerThanRelayEnterSeconds = 0.02;
        const double SlowerThanRelayExitSeconds = 0.005;
        const string ReplacingDuplicateConnectionReason = "Replacing duplicate direct P2P connection.";
        const string BetterConnectionExistsReason = "Already connected via a better direct P2P mode.";

        public NetPeer peer;
        public int flushFrames;
        public Action<IUdpMessage> receiveCallback;
        public Action disconnectCallback;
        public List<PlayerConnection> playerConnections = new List<PlayerConnection>();
        readonly byte mainPlayerId;
        NetConnection? natPunchthruRegistrationConnection;
        bool natPunchthruRegistrationAttempted;
        // Gets the registration connection through the host's router. Null when the host is reachable without it
        HostIntroducer? registrationIntroducer;
        bool ipv6Enabled;
        bool isInternetMatch;
        readonly List<DirectP2PEndpoint> endpointsBuffer = new List<DirectP2PEndpoint>();

        public UdpInputSyncPeer(SyncedPlayerData mainPlayer, Action<IUdpMessage> receiveCallback, Action disconnectCallback)
        {
            this.receiveCallback = receiveCallback;
            this.disconnectCallback = disconnectCallback;
            mainPlayerId = mainPlayer.id;

            mainPlayer.ipv6 = Helpers.GetLocalIpv6Address();
            mainPlayer.localIpv4 = Helpers.GetLocalIpv4Address();
            try
            {
                peer = CreatePeer(mainPlayer.id, true);
                ipv6Enabled = !string.IsNullOrEmpty(mainPlayer.ipv6);
                Logger.LogRelease("Direct P2P peer started in IPv6 dual-stack mode" + (ipv6Enabled ? ", advertising IPv6 " + mainPlayer.ipv6 : ", no local IPv6 address found to advertise") + ".");
            }
            catch (Exception ex)
            {
                Logger.LogRelease("Failed to start direct P2P peer in IPv6 dual-stack mode, falling back to default IPv4 mode. Reason: " + ex.Message);
                mainPlayer.ipv6 = "";
                peer = CreatePeer(mainPlayer.id, false);
                ipv6Enabled = false;
            }
        }

        static NetPeer CreatePeer(int mainPlayerId, bool dualStack)
        {
            NetPeerConfiguration config = new NetPeerConfiguration(Versions.BackCompatId);
            config.MaximumConnections = NetcodeConfig.MaxConnections * 2;
            config.MaximumTransmissionUnit = NetcodeConfig.MaxUdpPacketBytes;
            config.Port = GetUdpPeerListenPort(mainPlayerId);
            config.AutoFlushSendQueue = false;
            config.PingInterval = NetcodeConfig.PingIntervalSeconds;
            config.ConnectionTimeout = NetcodeConfig.ConnectionTimeoutSeconds;
            config.AcceptIncomingConnections = true;
            if (dualStack)
            {
                config.LocalAddress = IPAddress.IPv6Any;
                config.DualStack = true;
            }
#if DEBUG
            config.SimulatedMinimumLatency = NetcodeConfig.SimulatedMinimumLatency;
            config.SimulatedLoss = NetcodeConfig.SimulatedLoss;
            config.SimulatedDuplicatesChance = NetcodeConfig.SimulatedDuplicatesChance;
#endif
            NetPeer peer = new NetPeer(config);
            peer.Start();
            return peer;
        }

        public void InitUdpConnections(OnlineMatch match)
        {
            isInternetMatch = match.settings.networkMode == MatchNetworkMode.Internet;
            TryStartNatPunchthruRegistration(match);
            UpdateConnections(match);
        }

        public void UpdateConnections(OnlineMatch match)
        {
            if (registrationIntroducer != null && natPunchthruRegistrationConnection != null && natPunchthruRegistrationConnection.Status != NetConnectionStatus.Connected)
            {
                registrationIntroducer.Update(peer);
            }

            double now = NetTime.Now;
            SyncedPlayerData mainPlayer = match.mainPlayer;
            foreach (SyncedPlayerData otherPlayer in match.players)
            {
                if (!IsRemoteUdpPlayer(match, otherPlayer)) continue;

                // All available modes are tried at once rather than one after another. Punchthrough only works when both sides
                // send at the same time, which a sequential fallback can't guarantee since each side's earlier modes fail at different times
                PlayerConnection? connected = GetBestConnectedPlayerConnection(otherPlayer.id);
                GetDirectP2PEndpoints(match, mainPlayer, otherPlayer, endpointsBuffer);
                foreach (DirectP2PEndpoint endpoint in endpointsBuffer)
                {
                    if (connected != null && GetModePriority(endpoint.mode) <= GetModePriority(connected.mode)) continue;

                    // Only one side connects: Lidgren drops a Connect that arrives while its own Connect to the same endpoint is pending,
                    // so two sides connecting at once deadlock. Routers and firewalls usually only let in traffic from where they've sent to,
                    // so for internet direct modes the accepting side sends punch packets to the connecting side to let its Connect in
                    if (mainPlayer.id < otherPlayer.id)
                    {
                        // Without a key the other side would refuse the connect, so the relay server is used
                        if (match.GetP2PKey(otherPlayer.id) is ulong key) TryConnect(otherPlayer, endpoint, key, now);
                    }
                    else if (endpoint.acceptorPunches)
                    {
                        TryPunch(otherPlayer, endpoint, now);
                    }
                }
            }
        }

        public void UpdateReceive(OnlineMatch match)
        {
            NetIncomingMessage? im;
            while ((im = peer.ReadMessage()) != null)
            {
                // handle incoming message
                switch (im.MessageType)
                {
                    case NetIncomingMessageType.Data:
                        // Peers only send inputs, so anything else, or anything from a connection that isn't a player's, is dropped unread:
                        // a peer could otherwise forge the relay server's messages. The sender is the connection's player, never the claimed one
                        PlayerConnection? receivingConnection = GetPlayerConnection(im.SenderConnection);
                        if (receivingConnection == null || im.LengthBytes == 0 || im.PeekByte() != UdpMessageId.PeerToPeerInput) break;

                        receivingConnection.lastReceiveTime = NetTime.Now;
                        if (UdpHelper.TryGet(im) is PeerToPeerInputUM peerInput)
                        {
                            peerInput.senderId = (byte)receivingConnection.remotePlayerId;
                            receiveCallback.Invoke(peerInput);
                        }
                        break;
                    case NetIncomingMessageType.StatusChanged:
                        NetConnectionStatus status = (NetConnectionStatus)im.ReadByte();
                        if (status == NetConnectionStatus.Connected)
                        {
                            if (im.SenderConnection == natPunchthruRegistrationConnection)
                            {
                                Logger.LogRelease($"NAT punchthrough registration connection succeeded with relay at {im.SenderEndPoint}");
                                break;
                            }

                            NetConnection connection = im.SenderConnection!;
                            SyncedPlayerData? player = null;
                            if (TryGetConnectionOwner(connection, match, out int playerId, out DirectP2PConnectionMode mode))
                            {
                                player = GetKnownRemoteUdpPlayerById(match, playerId);
                            }
                            if (player == null)
                            {
                                Logger.LogRelease($"Ignoring direct P2P connection from an unknown sender or with a wrong key from {im.SenderEndPoint}");
                                connection.Disconnect("Unknown direct P2P sender.");
                                break;
                            }

                            if (player.disconnected)
                            {
                                Logger.LogRelease($"Ignoring direct P2P connection from match-disconnected player {player.id} at {im.SenderEndPoint}");
                                connection.Disconnect("Player is disconnected from match.");
                                break;
                            }

                            PlayerConnection playerConnection = GetOrAddPlayerConnection(player.id, mode);

                            // Both sides apply the same rule to the same connections, so they converge on the same one
                            if (HasBetterConnection(player.id, connection, mode))
                            {
                                if (playerConnection.connection == connection) playerConnection.connection = null;
                                connection.Disconnect(BetterConnectionExistsReason);
                                break;
                            }
                            DisconnectOtherPlayerConnections(player.id, connection, mode);

                            playerConnection.connection = connection;
                            playerConnection.connectedOnce = true;
                            playerConnection.connectedTime = NetTime.Now;
                            playerConnection.lastReceiveTime = NetTime.Now;
                            playerConnection.slowerThanRelay = false;
                            playerConnection.failed = false;
                            string fallbackSuccessContext = mode == DirectP2PConnectionMode.Ipv4NatPunchthru && IsConnectionFailed(player.id, DirectP2PConnectionMode.Ipv6) ? " after IPv6 direct P2P failed" : "";
                            Logger.LogRelease($"Successfully connected via {GetConnectionTypeLabel(mode)} to player {player.id} at {im.SenderEndPoint}{fallbackSuccessContext}");
                        }
                        else if (status == NetConnectionStatus.Disconnected)
                        {
                            if (im.SenderConnection == natPunchthruRegistrationConnection)
                            {
                                string natPunchthruRegistrationDisconnectReason = im.ReadString();
                                if (IsUnexpectedDisconnect(natPunchthruRegistrationDisconnectReason)) Logger.LogRelease($"NAT punchthrough registration connection failed or disconnected from relay at {im.SenderEndPoint}. Reason: {natPunchthruRegistrationDisconnectReason}");
                                natPunchthruRegistrationConnection = null;
                                break;
                            }

                            string directP2PDisconnectReason = im.ReadString();
                            PlayerConnection? disconnectedPlayerConnection = GetPlayerConnection(im.SenderConnection);
                            if (disconnectedPlayerConnection != null)
                            {
                                SyncedPlayerData? disconnectedPlayer = GetKnownRemoteUdpPlayerById(match, disconnectedPlayerConnection.remotePlayerId);
                                disconnectedPlayerConnection.connection = null;

                                // A connection that stayed up a while gets the full set of attempts to reconnect. One that drops right
                                // after connecting (e.g. rejected by the other side) keeps counting, so it can't retry forever.
                                // The timeout is included since a connection that goes silent right away still lasts that long
                                double connectedTime = disconnectedPlayerConnection.connectedTime;
                                disconnectedPlayerConnection.connectedTime = -1;
                                if (connectedTime >= 0 && NetTime.Now - connectedTime >= NetcodeConfig.ConnectionTimeoutSeconds + StableConnectionSeconds)
                                {
                                    disconnectedPlayerConnection.connectAttempts = 0;
                                    // Every mode's, since the others' ran out while this connection made them unnecessary
                                    foreach (PlayerConnection playerConnection in playerConnections)
                                    {
                                        if (playerConnection.remotePlayerId == disconnectedPlayerConnection.remotePlayerId) playerConnection.punchUntilTime = -1;
                                    }
                                }

                                if (disconnectedPlayer?.disconnected == true)
                                {
                                    if (IsUnexpectedDisconnect(directP2PDisconnectReason)) Logger.LogRelease($"{GetConnectionTypeLabel(disconnectedPlayerConnection.mode)} connection closed with match-disconnected player {disconnectedPlayerConnection.remotePlayerId} at {im.SenderEndPoint}. Reason: {directP2PDisconnectReason}. Not reconnecting.");
                                }
                                else if (disconnectedPlayerConnection.connectAttempts >= MaxConnectAttempts)
                                {
                                    ReportConnectionFailure(disconnectedPlayerConnection, im.SenderEndPoint?.ToString() ?? "");
                                }
                                else if (disconnectedPlayerConnection.connectedOnce)
                                {
                                    disconnectedPlayerConnection.nextConnectAttemptTime = NetTime.Now + ConnectRetrySeconds;
                                    if (IsUnexpectedDisconnect(directP2PDisconnectReason)) Logger.LogRelease($"{GetConnectionTypeLabel(disconnectedPlayerConnection.mode)} connection broke with player {disconnectedPlayerConnection.remotePlayerId} at {im.SenderEndPoint}. Reason: {directP2PDisconnectReason}");
                                    disconnectCallback.Invoke();
                                }
                                else
                                {
                                    disconnectedPlayerConnection.nextConnectAttemptTime = NetTime.Now + ConnectRetrySeconds;
                                    if (IsUnexpectedDisconnect(directP2PDisconnectReason)) Logger.LogRelease($"{GetConnectionTypeLabel(disconnectedPlayerConnection.mode)} connection attempt {disconnectedPlayerConnection.connectAttempts}/{MaxConnectAttempts} failed with player {disconnectedPlayerConnection.remotePlayerId} at {im.SenderEndPoint}. Reason: {directP2PDisconnectReason}");
                                }
                            }
                            else
                            {
                                if (IsUnexpectedDisconnect(directP2PDisconnectReason)) Logger.LogRelease($"Direct P2P connection to {im.SenderEndPoint} failed. Reason: {directP2PDisconnectReason}");
                            }
                        }
                        break;
                    default:
                        break;
                }
                peer.Recycle(im);
            }
        }

        public void UpdateSend()
        {
            peer.FlushSendQueue();
        }

        public bool IsConnected(int playerId)
        {
            return GetBestConnectedPlayerConnection(playerId) != null;
        }

        public ushort? GetDirectPing(int playerId)
        {
            NetConnection? connection = GetBestConnectedPlayerConnection(playerId)?.connection;
            return connection == null ? null : NetcodeExtensions.GetUshortPing(connection, false);
        }

        // Inputs always go over the direct connection when there is one, which also keeps its silence check meaningful. They're
        // also sent via the relay while it seems stalled or is slower than the relay, and the receiver keeps whichever copy arrives first
        public bool ShouldAlsoSendViaRelay(int playerId, double? relayRoundtripSeconds)
        {
            PlayerConnection? playerConnection = GetBestConnectedPlayerConnection(playerId);
            if (playerConnection == null) return true;
            if (NetTime.Now - playerConnection.lastReceiveTime > DirectSilenceSeconds) return true;

            double directRoundtripSeconds = playerConnection.connection!.AverageRoundtripTime;
            if (directRoundtripSeconds < 0 || relayRoundtripSeconds == null) return false;

            double margin = playerConnection.slowerThanRelay ? SlowerThanRelayExitSeconds : SlowerThanRelayEnterSeconds;
            playerConnection.slowerThanRelay = directRoundtripSeconds > relayRoundtripSeconds.Value + margin;
            return playerConnection.slowerThanRelay;
        }

        public NetConnection GetPlayerNetPeer(int playerId)
        {
            PlayerConnection? playerConnection = GetBestConnectedPlayerConnection(playerId);
            if (playerConnection != null)
            {
                return playerConnection.connection!;
            }

            throw new Exception("Player connection not found.");
        }

        PlayerConnection? GetBestConnectedPlayerConnection(int playerId)
        {
            PlayerConnection? ipv6Connection = GetConnectedPlayerConnection(playerId, DirectP2PConnectionMode.Ipv6);
            if (ipv6Connection != null)
            {
                return ipv6Connection;
            }

            PlayerConnection? lanConnection = GetConnectedPlayerConnection(playerId, DirectP2PConnectionMode.Lan);
            if (lanConnection != null)
            {
                return lanConnection;
            }

            return GetConnectedPlayerConnection(playerId, DirectP2PConnectionMode.Ipv4NatPunchthru);
        }

        // Punchthrough is last since it goes through the router's NAT, while the others are a straight path
        static int GetModePriority(DirectP2PConnectionMode mode)
        {
            return mode switch
            {
                DirectP2PConnectionMode.Ipv6 => 2,
                DirectP2PConnectionMode.Lan => 1,
                _ => 0
            };
        }

        bool HasBetterConnection(int playerId, NetConnection currentConnection, DirectP2PConnectionMode currentMode)
        {
            for (int i = 0; i < playerConnections.Count; i++)
            {
                PlayerConnection playerConnection = playerConnections[i];
                if (playerConnection.remotePlayerId == playerId &&
                    GetModePriority(playerConnection.mode) > GetModePriority(currentMode) &&
                    playerConnection.connection != currentConnection &&
                    playerConnection.connection?.Status == NetConnectionStatus.Connected)
                {
                    return true;
                }
            }
            return false;
        }

        PlayerConnection? GetConnectedPlayerConnection(int playerId, DirectP2PConnectionMode mode)
        {
            for (int i = 0; i < playerConnections.Count; i++)
            {
                PlayerConnection playerConnection = playerConnections[i];
                if (playerConnection.remotePlayerId == playerId &&
                    playerConnection.mode == mode &&
                    playerConnection.connection?.Status == NetConnectionStatus.Connected)
                {
                    return playerConnection;
                }
            }
            return null;
        }

        PlayerConnection? GetPlayerConnection(NetConnection? connection)
        {
            if (connection == null) return null;

            for (int i = 0; i < playerConnections.Count; i++)
            {
                PlayerConnection playerConnection = playerConnections[i];
                if (playerConnection.connection == connection)
                {
                    return playerConnection;
                }
            }
            return null;
        }

        public bool AllUdpP2PPeersConnected(Match match)
        {
            for (int i = 0; i < match.players.Count; i++)
            {
                SyncedPlayerData player = match.players[i];
                if (IsRemoteUdpPlayer(match, player) && !IsConnected(player.id))
                {
                    return false;
                }
            }

            return true;
        }

        bool disconnected;
        public void Disconnect(string reason, Match match)
        {
            if (!disconnected)
            {
                disconnected = true;
                LogUnfinishedConnections(match);
                peer?.Shutdown(reason);
            }
        }

        // Failures are otherwise only logged after the last attempt, so a match left mid-attempts would leave no outcome in the log
        void LogUnfinishedConnections(Match match)
        {
            HashSet<int> loggedPlayerIds = new HashSet<int>();
            foreach (PlayerConnection playerConnection in playerConnections)
            {
                int playerId = playerConnection.remotePlayerId;
                if (IsConnected(playerId) || !loggedPlayerIds.Add(playerId)) continue;
                if (GetKnownRemoteUdpPlayerById(match, playerId)?.disconnected != false) continue;

                List<string> statuses = new List<string>();
                foreach (PlayerConnection otherConnection in playerConnections)
                {
                    // Modes only the other side attempted have no attempts here to report
                    if (otherConnection.remotePlayerId != playerId || (!otherConnection.failed && otherConnection.connectAttempts == 0)) continue;
                    string status = otherConnection.failed ? "failed" : $"attempt {otherConnection.connectAttempts}/{MaxConnectAttempts} unfinished";
                    statuses.Add(GetConnectionTypeLabel(otherConnection.mode) + " " + status);
                }
                string statusesText = statuses.Count > 0 ? " (" + string.Join(", ", statuses) + ")" : "";
                Logger.LogRelease($"No direct P2P connection with player {playerId} when leaving the match, using the relay server{statusesText}");
            }
        }
    
        // IMPORTANT: do not collapse direct P2P input sync to one shared UDP port or you will block local testing.
        // Local multi-client testing runs several clients on the same machine, and
        // only one process can bind a UDP port at a time. Player-id-derived ports let
        // those clients coexist while still giving LAN peers deterministic endpoints.
        public static int GetUdpPeerListenPort(int playerId)
        {
            return SyncedPlayerData.GetUdpPeerListenPort(playerId);
        }

        void TryStartNatPunchthruRegistration(OnlineMatch match)
        {
            if (natPunchthruRegistrationAttempted || match.settings.networkMode != MatchNetworkMode.Internet)
            {
                return;
            }

            natPunchthruRegistrationAttempted = true;
            registrationIntroducer = match.matchUdpClient.CreateIntroducerForOtherSocket();
            string configuredRelayServerIp = match.matchUdpClient.relayServerIp;
            string relayServerIp = GetIpv4RelayServerIp(configuredRelayServerIp);
            string endpoint = relayServerIp + ":" + match.matchUdpClient.relayServerUdpPort;
            string endpointLog = relayServerIp == configuredRelayServerIp ? endpoint : endpoint + " (resolved from " + configuredRelayServerIp + ")";
            Logger.LogRelease("Attempting NAT punchthrough registration with relay at " + endpointLog);
            try
            {
                SyncedPlayerData mainPlayer = match.mainPlayer;
                char separator = NetcodeConfig.HailSeparator;
                string hail = NetcodeConfig.NatPunchthruHailPrefix + mainPlayer.id + separator + mainPlayer.ipv6 + separator + mainPlayer.localIpv4 + separator + OnlineMatch.JoinToken;
                NetOutgoingMessage hailMessage = peer.CreateMessage(hail);
                natPunchthruRegistrationConnection = peer.Connect(relayServerIp, match.matchUdpClient.relayServerUdpPort, hailMessage);
            }
            catch (Exception ex)
            {
                Logger.LogRelease("NAT punchthrough registration connection failed with relay at " + endpointLog + ". Reason: " + ex.Message);
                natPunchthruRegistrationConnection = null;
            }
        }

        void TryConnect(SyncedPlayerData otherPlayer, DirectP2PEndpoint endpoint, ulong key, double now)
        {
            PlayerConnection playerConnection = GetOrAddPlayerConnection(otherPlayer.id, endpoint.mode);
            if (playerConnection.failed)
            {
                return;
            }

            NetConnection? connection = playerConnection.connection;
            if (connection != null && connection.Status != NetConnectionStatus.Disconnected)
            {
                return;
            }

            if (playerConnection.connectAttempts >= MaxConnectAttempts)
            {
                ReportConnectionFailure(playerConnection, FormatEndpoint(endpoint.ip, endpoint.port));
                return;
            }

            if (now < playerConnection.nextConnectAttemptTime)
            {
                return;
            }

            playerConnection.connectAttempts++;
            playerConnection.nextConnectAttemptTime = now + ConnectRetrySeconds;
            Logger.LogRelease($"Attempting {GetConnectionTypeLabel(endpoint.mode)} connection to player {otherPlayer.id} at {FormatEndpoint(endpoint.ip, endpoint.port)}, attempt {playerConnection.connectAttempts}/{MaxConnectAttempts}");
            try
            {
                playerConnection.connection = peer.Connect(endpoint.ip, endpoint.port, CreateConnectHail(endpoint.mode, key));
            }
            catch (Exception ex)
            {
                playerConnection.connection = null;
                Logger.LogRelease($"{GetConnectionTypeLabel(endpoint.mode)} connection attempt {playerConnection.connectAttempts}/{MaxConnectAttempts} failed with player {otherPlayer.id} at {FormatEndpoint(endpoint.ip, endpoint.port)}. Reason: {ex.Message}");
                if (playerConnection.connectAttempts >= MaxConnectAttempts)
                {
                    ReportConnectionFailure(playerConnection, FormatEndpoint(endpoint.ip, endpoint.port));
                }
            }
        }

        // Punches cover all of the connecting side's attempts, with one attempt's worth of slack since it may start later
        void TryPunch(SyncedPlayerData otherPlayer, DirectP2PEndpoint endpoint, double now)
        {
            PlayerConnection playerConnection = GetOrAddPlayerConnection(otherPlayer.id, endpoint.mode);
            if (playerConnection.failed) return;

            NetConnection? connection = playerConnection.connection;
            if (connection != null && connection.Status != NetConnectionStatus.Disconnected) return;
            if (now < playerConnection.nextConnectAttemptTime) return;

            if (playerConnection.punchUntilTime < 0)
            {
                playerConnection.punchUntilTime = now + (MaxConnectAttempts + 1) * (NetcodeConfig.ConnectionTimeoutSeconds + ConnectRetrySeconds);
                Logger.LogRelease($"Waiting for player {otherPlayer.id} to connect via {GetConnectionTypeLabel(endpoint.mode)}, punching to {FormatEndpoint(endpoint.ip, endpoint.port)}");
            }
            else if (now > playerConnection.punchUntilTime)
            {
                ReportConnectionFailure(playerConnection, FormatEndpoint(endpoint.ip, endpoint.port));
                return;
            }

            playerConnection.nextConnectAttemptTime = now + PunchIntervalSeconds;
            try
            {
                NetOutgoingMessage punch = peer.CreateMessage(1);
                punch.Write(mainPlayerId);
                peer.SendUnconnectedMessage(punch, endpoint.ip, endpoint.port);
            }
            catch (Exception ex)
            {
                Logger.LogRelease($"{GetConnectionTypeLabel(endpoint.mode)} punch to player {otherPlayer.id} at {FormatEndpoint(endpoint.ip, endpoint.port)} failed. Reason: {ex.Message}");
                ReportConnectionFailure(playerConnection, FormatEndpoint(endpoint.ip, endpoint.port));
            }
        }

        // Direct connects carry the sender's player id and mode, so the receiving side knows who connected and how without matching addresses,
        // and the pair's key from the relay server, which proves the id
        NetOutgoingMessage CreateConnectHail(DirectP2PConnectionMode mode, ulong key)
        {
            NetOutgoingMessage hail = peer.CreateMessage(2 + sizeof(ulong));
            hail.Write(mainPlayerId);
            hail.Write((byte)mode);
            hail.Write(key);
            return hail;
        }

        // A connection this side started is already known. Otherwise it's the other side's, which says who it is in its hail
        bool TryGetConnectionOwner(NetConnection connection, OnlineMatch match, out int playerId, out DirectP2PConnectionMode mode)
        {
            PlayerConnection? playerConnection = GetPlayerConnection(connection);
            if (playerConnection != null)
            {
                playerId = playerConnection.remotePlayerId;
                mode = playerConnection.mode;
                return true;
            }

            playerId = 0;
            mode = default;
            // The hail comes straight from whoever connected, so it must never throw on bad input
            NetIncomingMessage? hail = connection.RemoteHailMessage;
            if (hail == null || hail.LengthBytes < 2 + sizeof(ulong)) return false;
            byte hailPlayerId = hail.ReadByte();
            byte modeByte = hail.ReadByte();
            ulong key = hail.ReadUInt64();
            if (modeByte > (byte)DirectP2PConnectionMode.Ipv4NatPunchthru || match.GetP2PKey(hailPlayerId) != key) return false;
            playerId = hailPlayerId;
            mode = (DirectP2PConnectionMode)modeByte;
            return true;
        }

        static string GetIpv4RelayServerIp(string relayServerIp)
        {
            if (IPAddress.TryParse(relayServerIp, out IPAddress? parsedIp) &&
                parsedIp.AddressFamily == System.Net.Sockets.AddressFamily.InterNetwork)
            {
                return relayServerIp;
            }

            try
            {
                foreach (IPAddress address in Dns.GetHostAddresses(relayServerIp))
                {
                    if (address.AddressFamily == System.Net.Sockets.AddressFamily.InterNetwork)
                    {
                        return address.ToString();
                    }
                }
            }
            catch
            {
            }

            return relayServerIp;
        }

        PlayerConnection GetOrAddPlayerConnection(int playerId, DirectP2PConnectionMode mode)
        {
            for (int i = 0; i < playerConnections.Count; i++)
            {
                PlayerConnection playerConnection = playerConnections[i];
                if (playerConnection.remotePlayerId == playerId && playerConnection.mode == mode)
                {
                    return playerConnection;
                }
            }

            PlayerConnection newPlayerConnection = new PlayerConnection(playerId, mode);
            playerConnections.Add(newPlayerConnection);
            return newPlayerConnection;
        }

        bool IsConnectionFailed(int playerId, DirectP2PConnectionMode mode)
        {
            for (int i = 0; i < playerConnections.Count; i++)
            {
                PlayerConnection playerConnection = playerConnections[i];
                if (playerConnection.remotePlayerId == playerId && playerConnection.mode == mode)
                {
                    return playerConnection.failed;
                }
            }

            return false;
        }

        // Better modes still being attempted are left alone, so they can take over if they connect
        void DisconnectOtherPlayerConnections(int playerId, NetConnection currentConnection, DirectP2PConnectionMode currentMode)
        {
            for (int i = 0; i < playerConnections.Count; i++)
            {
                PlayerConnection playerConnection = playerConnections[i];
                if (playerConnection.remotePlayerId == playerId &&
                    GetModePriority(playerConnection.mode) <= GetModePriority(currentMode) &&
                    playerConnection.connection != null &&
                    playerConnection.connection != currentConnection &&
                    playerConnection.connection.Status != NetConnectionStatus.Disconnected)
                {
                    playerConnection.connection.Disconnect(ReplacingDuplicateConnectionReason);
                    playerConnection.connection = null;
                    playerConnection.connectedTime = -1;
                }
            }
        }

        void ReportConnectionFailure(PlayerConnection playerConnection, string endpoint)
        {
            if (playerConnection.failed)
            {
                return;
            }

            playerConnection.failed = true;
            string attemptsText = playerConnection.punchUntilTime >= 0 ? "while punching (they connect, not us)" : $"after {MaxConnectAttempts} attempts";
            Logger.LogRelease($"Failed to connect via {GetConnectionTypeLabel(playerConnection.mode)} to player {playerConnection.remotePlayerId} at {endpoint} {attemptsText}; {GetFallbackLogMessage(playerConnection)}");
        }

        // Players leaving and this peer's own connection housekeeping close connections on purpose, so only other reasons are worth logging
        static bool IsUnexpectedDisconnect(string reason)
        {
            return !MatchDisconnectMessages.IsIntentionalDisconnect(reason) &&
                reason != ReplacingDuplicateConnectionReason &&
                reason != BetterConnectionExistsReason;
        }

        string GetFallbackLogMessage(PlayerConnection failedConnection)
        {
            PlayerConnection? connected = GetBestConnectedPlayerConnection(failedConnection.remotePlayerId);
            if (connected != null)
            {
                return "already connected via " + GetConnectionTypeLabel(connected.mode);
            }

            for (int i = 0; i < playerConnections.Count; i++)
            {
                PlayerConnection playerConnection = playerConnections[i];
                if (playerConnection != failedConnection && playerConnection.remotePlayerId == failedConnection.remotePlayerId && !playerConnection.failed)
                {
                    return "still trying " + GetConnectionTypeLabel(playerConnection.mode);
                }
            }

            return "falling back to relay server";
        }

        // Fills endpoints with every direct P2P mode that can still be tried with this player
        void GetDirectP2PEndpoints(OnlineMatch match, SyncedPlayerData mainPlayer, SyncedPlayerData player, List<DirectP2PEndpoint> endpoints)
        {
            endpoints.Clear();
            if (match.settings.networkMode == MatchNetworkMode.Lan)
            {
                if (!string.IsNullOrEmpty(player.ip) && !IsConnectionFailed(player.id, DirectP2PConnectionMode.Lan))
                {
                    endpoints.Add(new DirectP2PEndpoint(player.ip, player.GetUdpPeerListenPort(), DirectP2PConnectionMode.Lan, false));
                }
                return;
            }

            if (ipv6Enabled && !string.IsNullOrEmpty(player.ipv6) && !IsConnectionFailed(player.id, DirectP2PConnectionMode.Ipv6))
            {
                endpoints.Add(new DirectP2PEndpoint(player.ipv6, player.GetUdpPeerListenPort(), DirectP2PConnectionMode.Ipv6, true));
            }

            // Behind the same router, the public ip only works if the router supports hairpinning (many don't), so use the local network instead
            if (IsBehindSameRouter(mainPlayer, player) &&
                !string.IsNullOrEmpty(player.localIpv4) &&
                !IsConnectionFailed(player.id, DirectP2PConnectionMode.Lan))
            {
                endpoints.Add(new DirectP2PEndpoint(player.localIpv4, player.GetUdpPeerListenPort(), DirectP2PConnectionMode.Lan, true));
            }

            if (!string.IsNullOrEmpty(player.ip) &&
                player.natPunchthruPort != null &&
                !IsConnectionFailed(player.id, DirectP2PConnectionMode.Ipv4NatPunchthru))
            {
                endpoints.Add(new DirectP2PEndpoint(player.ip, player.natPunchthruPort.Value, DirectP2PConnectionMode.Ipv4NatPunchthru, true));
            }
        }

        static bool IsBehindSameRouter(SyncedPlayerData mainPlayer, SyncedPlayerData player)
        {
            // Both come from the relay server's view of each player, so they're formatted the same
            return !string.IsNullOrEmpty(mainPlayer.ip) && mainPlayer.ip == player.ip;
        }

        string GetConnectionTypeLabel(DirectP2PConnectionMode mode)
        {
            if (mode == DirectP2PConnectionMode.Ipv6)
            {
                return "IPv6 direct P2P";
            }

            if (mode == DirectP2PConnectionMode.Ipv4NatPunchthru)
            {
                return "IPv4 NAT punchthrough P2P";
            }

            // In internet matches, this mode is only used between players behind the same router
            return isInternetMatch ? "local network direct P2P" : "LAN direct P2P";
        }

        static bool IsRemoteUdpPlayer(Match match, SyncedPlayerData player)
        {
            return IsKnownRemoteUdpPlayer(match, player) && !player.disconnected;
        }

        static bool IsKnownRemoteUdpPlayer(Match match, SyncedPlayerData player)
        {
            return player.id != match.mainPlayerId && !player.isBot;
        }

        static int GetRemoteUdpPlayerCount(Match match)
        {
            int count = 0;
            for (int i = 0; i < match.players.Count; i++)
            {
                if (IsRemoteUdpPlayer(match, match.players[i]))
                {
                    count++;
                }
            }
            return count;
        }

        static SyncedPlayerData? GetKnownRemoteUdpPlayerById(Match match, int playerId)
        {
            for (int i = 0; i < match.players.Count; i++)
            {
                SyncedPlayerData player = match.players[i];
                if (IsKnownRemoteUdpPlayer(match, player) && player.id == playerId)
                {
                    return player;
                }
            }

            return null;
        }

        static string FormatEndpoint(string ip, int port)
        {
            return ip.Contains(':') ? "[" + ip + "]:" + port : ip + ":" + port;
        }
    }
}
