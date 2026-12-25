using Lidgren.Network;
using Shared;
using System.Collections.Concurrent;
using System.Diagnostics;
using System.Security.Cryptography;

namespace Royale2D
{
    public class RelayServerMatch
    {
        public const int MaxPlayerCount = 16;
        public const string MatchFullError = "Match is full. Max 16 players.";

        // IMPORTANT THREAD SAFETY NOTE:
        // Everything in this class (players, settings, matchStarted, ...) is owned by this match's own thread (Work). Other threads, e.g. the
        // TCP server handlers, must not read or write it; they Post() a command and the match thread runs it. This invariant avoids lock spam
        // Exception: matchStarted/choosingSpawnItems/isRestarting are volatile because RelayServer reads them from the TCP thread to find and list matches.
        public RelayServer relayServer;
        public MatchSettings settings;
        public volatile bool matchStarted;
        // Player choice spawn items: the host started it, and it starts for real once every player has picked. Settings and players are locked
        public volatile bool choosingSpawnItems;
        // No more joining, team changes or settings changes
        public bool lobbyClosed => matchStarted || choosingSpawnItems;
        public volatile bool isRestarting;
        public bool desyncDetected;
        public int desyncFrameNum = -1;
        public bool isPaused;
        // Picked once at start and sent to every client, so they all agree on it even if the host disconnects around then
        public byte? botInputOwnerPlayerId;
        public int udpPort;
        public NetServer server;
        public List<ServerPlayer> players = new List<ServerPlayer>();
        public List<ServerPlayerSyncedInputs> playerSyncedInputs => players.Select(p => p.syncedInputs).ToList();
        public int nonDisconnectedPlayerCount => players.Count(p => !p.data.disconnected);
        public byte? currentHostPlayerId => GetCurrentHostPlayerId();
        public bool isFull => players.Count >= MaxPlayerCount;

        // If and when we get a separate relay server project, measure its CPU usage from this value. Benchmark with the async approach.
        const int sleepTimeMs = 1;

        public float deltaTime;

        public float inputSyncTime;
        public float flushTime;
        public float playerSyncTime;
        const float MatchSyncIntervalSeconds = 0.5f;
        public float timeWithNoPlayers;

        Thread? thread;
        readonly ConcurrentQueue<(Action run, Action abort)> commands = new ConcurrentQueue<(Action run, Action abort)>();

        public RelayServerMatch(RelayServer relayServer, MatchSettings settings, int udpPort)
        {
            this.relayServer = relayServer;
            this.settings = settings;
            this.udpPort = udpPort;

            NetPeerConfiguration config = new NetPeerConfiguration(Versions.BackCompatId);
            config.MaximumConnections = NetcodeConfig.MaxConnections * 2;
            config.MaximumTransmissionUnit = NetcodeConfig.MaxUdpPacketBytes;
            config.Port = udpPort;
            config.AutoFlushSendQueue = false;
            config.PingInterval = NetcodeConfig.PingIntervalSeconds;
            config.ConnectionTimeout = NetcodeConfig.RelayConnectionTimeoutSeconds;
            config.AcceptIncomingConnections = true;
#if DEBUG
            config.SimulatedMinimumLatency = NetcodeConfig.SimulatedMinimumLatency;
            config.SimulatedLoss = NetcodeConfig.SimulatedLoss;
            config.SimulatedDuplicatesChance = NetcodeConfig.SimulatedDuplicatesChance;
#endif
            server = new NetServer(config);
            server.Start();
        }

        public void Start()
        {
            thread = new Thread(Work);
            thread.IsBackground = true;
            thread.Start();
        }

        // The only way for another thread (e.g. a TCP handler) to act on this match: the command runs on the match thread at the start of its next Update().
        // If the match shuts down first, abort runs instead (on any thread), so it must never throw
        public void Post(Action run, Action abort)
        {
            commands.Enqueue((run, abort));
            // Queued after the match thread's final drain, it would otherwise never be answered
            if (disconnected)
            {
                AbortQueuedCommands();
            }
        }

        void AbortQueuedCommands()
        {
            while (commands.TryDequeue(out (Action run, Action abort) command))
            {
                command.abort();
            }
        }

        public void Work()
        {
            Stopwatch stopwatch = new Stopwatch();
            while (!disconnected)
            {
                stopwatch.Restart();
                try
                {
                    Update();
                }
                catch (Exception ex)
                {
                    // An unhandled exception on this thread would kill the whole relay process, so shut down just this match and let the thread exit.
                    ShutDownAfterException(ex);
                    break;
                }

                // Wakes as soon as a message arrives, so relayed inputs aren't held for a sleep, which can be ~15ms on Windows
                int sleepTime = sleepTimeMs - (int)stopwatch.ElapsedMilliseconds;
                if (sleepTime > 0) server.MessageReceivedEvent.WaitOne(sleepTime);
                // Not whole milliseconds, since messages often wake it sooner than one, which would count as no time
                deltaTime = (float)stopwatch.Elapsed.TotalSeconds;
                //Log("Sleep time: " + sleepTime.ToString());
            }

            AbortQueuedCommands();

            // Lidgren closes the socket later on its own thread, so the port stays reserved until then or a new match could fail to bind it
            stopwatch.Restart();
            while (server.Status != NetPeerStatus.NotRunning && stopwatch.ElapsedMilliseconds < 5000)
            {
                Thread.Sleep(10);
            }
            relayServer.closingUdpPorts.TryRemove(udpPort, out _);
        }

        void ShutDownAfterException(Exception ex)
        {
            try
            {
                string error = $"Match {settings.matchId} crashed, shutting it down: {ex}";
                Log(error, true);
            }
            catch
            {
                // Logging failed too, nothing more we can do about it.
            }

            try
            {
                Disconnect(MatchDisconnectMessages.RelayMatchCrashedReason);
            }
            catch
            {
                // Best effort, nothing more we can do. The Work loop breaks either way.
            }
        }

        public void Update()
        {
            while (commands.TryDequeue(out (Action run, Action abort) command))
            {
                command.run();
            }

            NetIncomingMessage? im;
            while ((im = server.ReadMessage()) != null)
            {
                // handle incoming message
                switch (im.MessageType)
                {
                    case NetIncomingMessageType.Data:
                        IUdpMessage? udpMessage = null;
                        ushort peerInputLength;
                        bool isPeerInput;
                        try
                        {
                            // Peer inputs are most of the traffic, so they're forwarded without deserializing them. Recipients drop
                            // malformed ones (see UdpHelper.TryGet). Shouldn't need to batch here either, clients batch before sending
                            isPeerInput = UdpHelper.TryReadPeerInputHeader(im, peerInputRecipients, out peerInputLength);
                            if (!isPeerInput) udpMessage = UdpHelper.Get(im);
                        }
                        catch (Exception ex)
                        {
                            // Malformed client data is an input problem, not a bug in the match: nothing has been touched yet, so drop it and kick the sender.
                            Log($"Malformed UDP message from {im.SenderEndPoint}, disconnecting sender: {ex.Message}", true);
                            im.SenderConnection?.Disconnect("Malformed message.");
                            break;
                        }

                        if (isPeerInput)
                        {
                            ForwardPeerInput(im, peerInputLength);
                        }
                        else if (udpMessage is ClientToServerDcFramesUM dfm)
                        {
                            ProcessDisconnectFrameMessage(dfm, im.SenderConnection);
                        }
                        else if (udpMessage is ClientToServerDesyncDetectUM ddm)
                        {
                            ProcessDesyncDetectMessage(ddm, im.SenderConnection);
                        }
                        else if (udpMessage is ClientToServerTextMessageUM textMessage)
                        {
                            ProcessTextMessage(textMessage, im.SenderConnection);
                        }
                        else if (udpMessage is ClientToServerMapMarkerUM mapMarkerMessage)
                        {
                            ProcessMapMarkerMessage(mapMarkerMessage, im.SenderConnection);
                        }
                        else if (udpMessage is ClientToServerHostCommandUM hostCommandUM)
                        {
                            ProcessHostCommand(hostCommandUM, im.SenderConnection);
                        }
                        else if (udpMessage is ClientToServerSetPausedUM setPausedUM)
                        {
                            if (GetHostFromConnection(im.SenderConnection) == null) break;
                            isPaused = setPausedUM.paused;
                            Log(isPaused ? "Match paused." : "Match unpaused.");
                            // Broadcast on the next update instead of waiting out the sync interval
                            playerSyncTime = MatchSyncIntervalSeconds;
                        }
                        break;
                    case NetIncomingMessageType.StatusChanged:
                        NetConnectionStatus status = (NetConnectionStatus)im.ReadByte();
                        if (status == NetConnectionStatus.Connected)
                        {
                            NetConnection connection = im.SenderConnection!;
                            if (!TryParseHailMessage(connection, out bool isNatPunchthruConnection, out string ipv6, out string localIpv4, out byte playerId, out string joinToken))
                            {
                                Log($"Invalid hail message from {im.SenderEndPoint}, disconnecting sender.", true);
                                connection.Disconnect("Invalid hail message.");
                                break;
                            }

                            Log($"Client connected to server: {im.SenderEndPoint}, player id {playerId}" + (isNatPunchthruConnection ? ", NAT punchthrough registration" : ""), true);

                            ServerPlayer? player = players.FirstOrDefault(p => p.data.id == playerId);
                            if (player != null && !player.HasJoinToken(joinToken))
                            {
                                // Otherwise anyone could take over another player's connection, i.e. the host's, by claiming their id
                                Log($"Wrong join token for player id {playerId} from {im.SenderEndPoint}, disconnecting sender.", true);
                                connection.Disconnect("Invalid join token.");
                            }
                            else if (player != null)
                            {
                                if (isNatPunchthruConnection)
                                {
                                    RegisterNatPunchthruConnection(player, connection, im.SenderEndPoint, ipv6, localIpv4);
                                }
                                else if (player.data.disconnected)
                                {
                                    // Clients never reconnect, and its drop would skip the disconnected player, leaving the connection set and the match never shutting down
                                    Log($"Connection for disconnected player id {playerId} from {im.SenderEndPoint}, disconnecting sender.", true);
                                    connection.Disconnect("Player already disconnected.");
                                }
                                else
                                {
                                    player.udpConnection = im.SenderConnection;
                                }
                            }
                            else
                            {
                                Log($"Unknown player id {playerId} from {im.SenderEndPoint}, disconnecting sender.", true);
                                connection.Disconnect("Unknown player.");
                            }
                        }
                        else if (status == NetConnectionStatus.Disconnected)
                        {
                            string reason = im.ReadString();
                            Log("Disconnect request received. Reason: " + reason);
                            ServerPlayer? natPunchthruPlayer = GetPlayerFromNatPunchthruConnection(im.SenderConnection);
                            if (natPunchthruPlayer != null)
                            {
                                Log("NAT punchthrough registration disconnected for player " + natPunchthruPlayer.data.id + ". Reason: " + reason, !MatchDisconnectMessages.IsIntentionalDisconnect(reason));
                                // The registered endpoints stay, since they belong to the player's direct P2P socket, not this connection, and clients never re-register
                                natPunchthruPlayer.natPunchthruConnection = null;
                                break;
                            }

                            ServerPlayer? player = GetPlayerFromConnection(im.SenderConnection);
                            if (player != null && !player.data.disconnected)
                            {
                                Log("Player " + player.data.id + " disconnected from match " + settings.matchId + ". Reason: " + reason, true);
                                if (!OnPlayerLost(player, reason)) return;
                            }
                        }
                        break;
                    default:
                        break;
                }
                server.Recycle(im);
            }

            if (!matchStarted && !choosingSpawnItems) RemoveUnconnectedPlayers();

            // Before the match starts, players still connecting keep it alive until RemoveUnconnectedPlayers gives up on them,
            // so a creator with a slow handshake (or a raised UDP timeout) isn't shut down first
            if (!HasPlayer() || (matchStarted && !HasConnectedPlayer()))
            {
                timeWithNoPlayers += deltaTime;
                if (timeWithNoPlayers > NetcodeConfig.NoPlayersDisconnectSeconds)
                {
                    Disconnect("No players detected, shutting down.");
                    return;
                }
            }
            else
            {
                timeWithNoPlayers = 0;
            }

            if (choosingSpawnItems && !matchStarted && players.All(p => p.data.IsSpectator() || p.data.pickedSpawnItems))
            {
                Log("Every player picked their spawn items, starting match");
                StartMatch();
            }

            playerSyncTime += deltaTime;
            if (playerSyncTime > MatchSyncIntervalSeconds)
            {
                playerSyncTime = 0;

                foreach (ServerPlayer player in players)
                {
                    if (player.udpConnection != null)
                    {
                        player.data.ping = player.udpConnection.GetUshortPing(false);
                    }
                }

                List<SyncedPlayerData> playerDatas = players.Select(p => p.data).ToList();
                foreach (ServerPlayer recipient in players)
                {
                    if (recipient.udpConnection == null) continue;
                    var matchSync = new ServerToClientMatchSyncUM(playerDatas, settings, matchStarted, choosingSpawnItems, desyncDetected, isRestarting, desyncFrameNum, isPaused, botInputOwnerPlayerId);
                    matchSync.p2pKeys = GetP2PKeys(recipient);
                    UdpHelper.Send(server, recipient.udpConnection, matchSync);
                }
            }

            flushTime += deltaTime;
            if (flushTime >= 0)
            {
                flushTime = 0;
                server.FlushSendQueue();
            }
        }

        public Dictionary<int, Dictionary<int, string>> frameToGameState = new();
        public int nextDesyncFrameToEvaluate = NetcodeConfig.DesyncDetectFrameInterval;

        public void ProcessTextMessage(ClientToServerTextMessageUM textMessage, NetConnection? senderConnection)
        {
            ServerPlayer? sender = GetPlayerFromConnection(senderConnection);
            if (sender == null || sender.data.id != textMessage.senderPlayerId || sender.data.disconnected || sender.data.muted)
            {
                return;
            }

            if (settings.chatMode == ChatMode.Disabled ||
                textMessage.recipientPlayerIds == null ||
                string.IsNullOrEmpty(textMessage.message) ||
                (settings.chatMode == ChatMode.TeamOnly && matchStarted && !IsTeamOnlyChatMessage(textMessage.message)))
            {
                return;
            }

            List<byte> validRecipientPlayerIds = GetValidRecipientPlayerIds(textMessage.senderPlayerId, textMessage.recipientPlayerIds);
            if (validRecipientPlayerIds.Count == 0)
            {
                return;
            }

            var serverTextMessage = new ServerToClientTextMessageUM(textMessage.senderPlayerId, validRecipientPlayerIds, textMessage.message, textMessage.sentFrame);
            for (int i = 0; i < validRecipientPlayerIds.Count; i++)
            {
                NetConnection? recipientConnection = GetConnectionFromPlayerId(validRecipientPlayerIds[i]);
                if (recipientConnection != null)
                {
                    UdpHelper.Send(server, recipientConnection, serverTextMessage);
                }
            }
        }

        public void ProcessMapMarkerMessage(ClientToServerMapMarkerUM markerMessage, NetConnection? senderConnection)
        {
            ServerPlayer? sender = GetPlayerFromConnection(senderConnection);
            if (sender == null || sender.data.id != markerMessage.senderPlayerId || sender.data.disconnected || markerMessage.recipientPlayerIds == null)
            {
                return;
            }

            List<byte> validRecipientPlayerIds = GetValidRecipientPlayerIds(markerMessage.senderPlayerId, markerMessage.recipientPlayerIds);
            var serverMarkerMessage = new ServerToClientMapMarkerUM(markerMessage.senderPlayerId, markerMessage.markerId, markerMessage.remove, markerMessage.x, markerMessage.y);
            for (int i = 0; i < validRecipientPlayerIds.Count; i++)
            {
                NetConnection? recipientConnection = GetConnectionFromPlayerId(validRecipientPlayerIds[i]);
                if (recipientConnection != null)
                {
                    UdpHelper.Send(server, recipientConnection, serverMarkerMessage);
                }
            }
        }

        // For a player whose relay connection is gone or being closed. Returns false if the whole match shut down
        bool OnPlayerLost(ServerPlayer player, string reason)
        {
            player.udpConnection = null;
            player.natPunchthruConnection?.Disconnect(reason);
            player.natPunchthruConnection = null;
            player.data.natPunchthruPort = null;
            player.data.ipv6 = "";
            player.data.localIpv4 = "";

            if (matchStarted)
            {
                // If the match starts, don't hard-remove the player, set their disconnected flag to true.
                // This gives them a chance to rejoin, and also makes the client and server logic simplier
                player.data.disconnectType = MatchDisconnectMessages.GetPlayerDisconnectType(reason);
                player.data.disconnected = true;
            }
            else if (choosingSpawnItems)
            {
                // Simpler than carrying on without them, which could also leave a match that's won instantly
                Disconnect(MatchDisconnectMessages.PlayerLeftChoosingSpawnItemsReason);
                return false;
            }
            else
            {
                players.Remove(player);
            }
            return true;
        }

        // Kicked players can't join the lobby again from the same game process or address
        readonly HashSet<string> bannedJoinTokens = new HashSet<string>();
        readonly HashSet<string> bannedIps = new HashSet<string>();

        public bool IsBanned(string joinToken, string ip)
        {
            return (joinToken != "" && bannedJoinTokens.Contains(joinToken)) || (ip != "" && bannedIps.Contains(ip));
        }

        // The sender is known from its connection, never from a claimed id, so only the host's own client can send host commands
        ServerPlayer? GetHostFromConnection(NetConnection? connection)
        {
            ServerPlayer? sender = GetPlayerFromConnection(connection);
            return sender != null && !sender.data.disconnected && sender.data.id == currentHostPlayerId ? sender : null;
        }

        void ProcessHostCommand(ClientToServerHostCommandUM hostCommand, NetConnection? senderConnection)
        {
            ServerPlayer? host = GetHostFromConnection(senderConnection);
            if (host == null)
            {
                Log("Ignoring host command from a player who isn't the host: " + senderConnection?.RemoteEndPoint, true);
                return;
            }

            ServerPlayer? target = players.FirstOrDefault(p => p.data.id == hostCommand.targetPlayerId);
            if (target == null || target == host || target.data.isBot || target.data.disconnected)
            {
                return;
            }

            if (hostCommand.command == HostCommand.Kick)
            {
                // Losing a player while choosing spawn items ends the match
                if (choosingSpawnItems && !matchStarted) return;
                Kick(target, host);
            }
            else
            {
                target.data.muted = hostCommand.command == HostCommand.Mute;
                Log("Player " + target.data.id + (target.data.muted ? " muted" : " unmuted") + " by the host.");
            }

            // Broadcast on the next update instead of waiting out the sync interval
            playerSyncTime = MatchSyncIntervalSeconds;
        }

        // In the lobby the player is removed like a leave, in-game they're marked disconnected like a dropped connection
        void Kick(ServerPlayer target, ServerPlayer host)
        {
            if (target.joinToken != "") bannedJoinTokens.Add(target.joinToken);
            // Players sharing the host's address (same network, or local test instances) would lock out the host's own network
            if (target.joinIp != "" && target.joinIp != host.joinIp) bannedIps.Add(target.joinIp);

            Log("Player " + target.data.id + " kicked from match " + settings.matchId + " by the host.", true);
            // Handled here rather than when the connection reports closing, which then finds no player for it and does nothing
            NetConnection? connection = target.udpConnection;
            OnPlayerLost(target, MatchDisconnectMessages.KickedReason);
            connection?.Disconnect(MatchDisconnectMessages.KickedReason);
        }

        List<byte> GetValidRecipientPlayerIds(byte senderPlayerId, List<byte> recipientPlayerIds)
        {
            var validRecipientPlayerIds = new List<byte>();
            for (int i = 0; i < recipientPlayerIds.Count; i++)
            {
                byte recipientPlayerId = recipientPlayerIds[i];
                if (recipientPlayerId == senderPlayerId || validRecipientPlayerIds.Contains(recipientPlayerId))
                {
                    continue;
                }

                ServerPlayer? recipient = players.FirstOrDefault(p => p.data.id == recipientPlayerId);
                if (recipient?.udpConnection != null && !recipient.data.isBot && !recipient.data.disconnected)
                {
                    validRecipientPlayerIds.Add(recipientPlayerId);
                }
            }

            return validRecipientPlayerIds;
        }

        bool IsTeamOnlyChatMessage(string message)
        {
            return message.StartsWith("T-", StringComparison.Ordinal) || message.StartsWith("S-", StringComparison.Ordinal);
        }

        // Clients are never further apart than their delay frames, so this only bounds what a modified client can make the relay store
        const int MaxDesyncFramesAhead = 100 * NetcodeConfig.DesyncDetectFrameInterval;

        public void ProcessDesyncDetectMessage(ClientToServerDesyncDetectUM ddm, NetConnection? senderConnection)
        {
            ServerPlayer? sender = GetPlayerFromConnection(senderConnection);
            int frameNum = ddm.lastCompleteFrameNum;
            if (desyncDetected || sender == null || sender.data.isBot || sender.data.disconnected ||
                frameNum % NetcodeConfig.DesyncDetectFrameInterval != 0 || frameNum < nextDesyncFrameToEvaluate ||
                frameNum > nextDesyncFrameToEvaluate + MaxDesyncFramesAhead)
            {
                return;
            }

            if (!frameToGameState.TryGetValue(frameNum, out Dictionary<int, string>? playerIdToHash))
            {
                playerIdToHash = new Dictionary<int, string>();
                frameToGameState.Add(frameNum, playerIdToHash);
            }

            playerIdToHash.TryAdd(sender.data.id, ddm.gameStateHash);
            EvaluateReadyDesyncFrames();
        }

        void EvaluateReadyDesyncFrames()
        {
            while (frameToGameState.TryGetValue(nextDesyncFrameToEvaluate, out Dictionary<int, string>? playerIdToHash)
                && HasAllExpectedDesyncHashes(playerIdToHash))
            {
                if (IsDesyncFrameMismatched(playerIdToHash))
                {
                    desyncDetected = true;
                    desyncFrameNum = nextDesyncFrameToEvaluate;
                    LogDesyncFrame(playerIdToHash);
                    return;
                }

                frameToGameState.Remove(nextDesyncFrameToEvaluate);
                nextDesyncFrameToEvaluate += NetcodeConfig.DesyncDetectFrameInterval;
            }
        }

        bool HasAllExpectedDesyncHashes(Dictionary<int, string> playerIdToHash)
        {
            for (int i = 0; i < players.Count; i++)
            {
                SyncedPlayerData player = players[i].data;
                if (!player.isBot && !player.disconnected && !playerIdToHash.ContainsKey(player.id))
                {
                    return false;
                }
            }

            return true;
        }

        bool IsDesyncFrameMismatched(Dictionary<int, string> playerIdToHash)
        {
            string? expectedHash = null;
            for (int i = 0; i < players.Count; i++)
            {
                SyncedPlayerData player = players[i].data;
                if (player.isBot || player.disconnected)
                {
                    continue;
                }

                string gameStateHash = playerIdToHash[player.id];
                expectedHash ??= gameStateHash;
                if (expectedHash != gameStateHash)
                {
                    return true;
                }
            }

            return false;
        }

        void LogDesyncFrame(Dictionary<int, string> playerIdToHash)
        {
            const int maxLoggedHashChars = 100;
            List<string> hashTexts = new List<string>();
            for (int i = 0; i < players.Count; i++)
            {
                SyncedPlayerData player = players[i].data;
                if (!player.isBot && !player.disconnected && playerIdToHash.TryGetValue(player.id, out string? hash))
                {
                    // Sent by the client, so it could be anything
                    hash = (hash ?? "").ReplaceLineEndings(" ");
                    if (hash.Length > maxLoggedHashChars) hash = hash.Substring(0, maxLoggedHashChars);
                    hashTexts.Add($"player {player.id}: {hash}");
                }
            }
            Log($"Desync detected in match {settings.matchId} at frame {desyncFrameNum}. Hashes: {string.Join(", ", hashTexts)}", true);
        }

        public void ProcessDisconnectFrameMessage(ClientToServerDcFramesUM dfm, NetConnection? senderConnection)
        {
            ServerPlayer? sender = GetPlayerFromConnection(senderConnection);
            if (sender == null || sender.data.disconnected) return;

            ServerPlayerSyncedInputs senderSP = sender.syncedInputs;
            ServerPlayerSyncedInputs? disconnectingSP = playerSyncedInputs.FirstOrDefault(p => p.id == dfm.disconnectorId);
            if (disconnectingSP == null)
            {
                Log($"Ignoring disconnect frames with unknown disconnector id {dfm.disconnectorId} from player {sender.data.id}.", true);
                return;
            }

            if (disconnectingSP.disconnected)
            {
                if (!disconnectingSP.playerToFinalFramesTheySaw.ContainsKey(senderSP))
                {
                    if (!disconnectingSP.playerToPartialFinalFramesTheySaw.TryGetValue(senderSP, out DcFrameInputAggregate? aggregate))
                    {
                        aggregate = new DcFrameInputAggregate();
                        disconnectingSP.playerToPartialFinalFramesTheySaw[senderSP] = aggregate;
                    }

                    aggregate.Merge(dfm.inputs, dfm.totalInputCount);
                    if (aggregate.complete)
                    {
                        bool valid = AreValidDisconnectFrames(aggregate.inputs);
                        if (!valid) Log($"Ignoring invalid disconnect frames from player {sender.data.id} for player {disconnectingSP.id}.", true);
                        // An empty report is one a player can legitimately send, so a bad one doesn't hold up everyone else's
                        disconnectingSP.playerToFinalFramesTheySaw[senderSP] = valid ? aggregate.inputs : new Dictionary<int, FrameInput>();
                    }
                }

                List<ServerPlayerSyncedInputs> nonDisconnectedPlayerKeys = disconnectingSP.playerToFinalFramesTheySaw.Keys.ToList().FindAll(p => !p.disconnected);

                // Only synthesize the completed final disconnect frames for a disconnected player if we have all the data from all other non-disconnected players
                if (nonDisconnectedPlayerKeys.Count >= nonDisconnectedPlayerCount)
                {
                    Log("Synthesized disconnect frames for player " + disconnectingSP.id + " with " + nonDisconnectedPlayerKeys.Count + " non-disconnected players.");
                    Dictionary<int, FrameInput> synthesizedDisconnectFrames = disconnectingSP.GetSynthesizedDisconnectFrames();
                    SendSynthesizedDisconnectFrames(senderSP.id, disconnectingSP.id, synthesizedDisconnectFrames);
                }
            }
        }

        // A player reports a contiguous run of frames: from maxDelayFrames + 3 before its own frame up to the last it got, which is at most two
        // delays ahead (the disconnector can't run more than a delay ahead of it, and sends inputs a delay ahead). The rest is margin.
        // Without this, a modified client could pick a disconnected player's inputs far into the future, or leave a gap clients can't play
        bool AreValidDisconnectFrames(Dictionary<int, FrameInput> inputs)
        {
            if (inputs.Count == 0) return true;

            int maxFrameCount = 4 * Math.Max(settings.maxDelayFrames, settings.delayFrames) + 60;
            int firstFrame = inputs.Keys.Min();
            int lastFrame = inputs.Keys.Max();
            return firstFrame >= 0 && inputs.Count <= maxFrameCount && lastFrame - firstFrame + 1 == inputs.Count;
        }

        public void SendSynthesizedDisconnectFrames(byte recipientId, byte disconnectingPlayerId, Dictionary<int, FrameInput> synthesizedDisconnectFrames)
        {
            NetConnection? recipientConnection = GetConnectionFromPlayerId(recipientId);
            if (recipientConnection != null)
            {
                SendSynthesizedDisconnectFramesSplitBySize(recipientConnection, recipientId, disconnectingPlayerId, synthesizedDisconnectFrames);
            }
        }

        void SendSynthesizedDisconnectFramesSplitBySize(NetConnection recipientConnection, byte recipientId, byte disconnectingPlayerId, Dictionary<int, FrameInput> synthesizedDisconnectFrames)
        {
            int totalInputCount = synthesizedDisconnectFrames.Count;
            if (totalInputCount == 0)
            {
                SendServerDisconnectFrameChunkWithRealSizeFallback(recipientConnection, recipientId, disconnectingPlayerId, new Dictionary<int, FrameInput>(), totalInputCount);
                return;
            }

            Dictionary<int, FrameInput> chunk = new Dictionary<int, FrameInput>();
            int estimatedChunkByteSize = ServerToClientDcFramesUM.BaseByteSizeEstimate;
            List<int> frameNums = synthesizedDisconnectFrames.Keys.ToList();
            frameNums.Sort();
            for (int i = 0; i < frameNums.Count; i++)
            {
                int frameNum = frameNums[i];
                FrameInput input = synthesizedDisconnectFrames[frameNum];
                int entryByteSize = PeerToPeerInputUM.GetInputFrameEntryEstimatedByteSize(input);
                if (chunk.Count > 0 && estimatedChunkByteSize + entryByteSize > NetcodeConfig.PeerInputChunkTargetBytes)
                {
                    SendServerDisconnectFrameChunkWithRealSizeFallback(recipientConnection, recipientId, disconnectingPlayerId, chunk, totalInputCount);
                    chunk = new Dictionary<int, FrameInput>();
                    estimatedChunkByteSize = ServerToClientDcFramesUM.BaseByteSizeEstimate;
                }

                chunk[frameNum] = input;
                estimatedChunkByteSize += entryByteSize;
            }

            if (chunk.Count > 0)
            {
                SendServerDisconnectFrameChunkWithRealSizeFallback(recipientConnection, recipientId, disconnectingPlayerId, chunk, totalInputCount);
            }
        }

        void SendServerDisconnectFrameChunkWithRealSizeFallback(NetConnection recipientConnection, byte recipientId, byte disconnectingPlayerId, Dictionary<int, FrameInput> inputChunk, int totalInputCount)
        {
            ServerToClientDcFramesUM disconnectFrameMessage = new ServerToClientDcFramesUM(recipientId, disconnectingPlayerId, inputChunk, totalInputCount);
            byte[] payloadBytes = UdpHelper.SerializePayload(disconnectFrameMessage);
            int packetByteSize = UdpHelper.GetPacketByteSize(disconnectFrameMessage, payloadBytes);
            if (packetByteSize <= NetcodeConfig.MaxUdpPacketBytes)
            {
                UdpHelper.SendSerialized(server, recipientConnection, disconnectFrameMessage, payloadBytes);
                return;
            }

            if (inputChunk.Count <= 1)
            {
                Log($"Warning: single {nameof(FrameInput)} in {nameof(ServerToClientDcFramesUM)} is {packetByteSize} bytes, over MTU {NetcodeConfig.MaxUdpPacketBytes} bytes. Skipping it because frame-level splitting cannot split one frame input.", true);
                return;
            }

            SplitServerDisconnectFrameChunkAndRetry(recipientConnection, recipientId, disconnectingPlayerId, inputChunk, totalInputCount);
        }

        void SplitServerDisconnectFrameChunkAndRetry(NetConnection recipientConnection, byte recipientId, byte disconnectingPlayerId, Dictionary<int, FrameInput> inputChunk, int totalInputCount)
        {
            int splitCount = inputChunk.Count / 2;
            Dictionary<int, FrameInput> firstChunk = new Dictionary<int, FrameInput>(splitCount);
            Dictionary<int, FrameInput> secondChunk = new Dictionary<int, FrameInput>(inputChunk.Count - splitCount);
            List<int> frameNums = inputChunk.Keys.ToList();
            frameNums.Sort();
            for (int i = 0; i < frameNums.Count; i++)
            {
                int frameNum = frameNums[i];
                if (i < splitCount)
                {
                    firstChunk[frameNum] = inputChunk[frameNum];
                }
                else
                {
                    secondChunk[frameNum] = inputChunk[frameNum];
                }
            }

            SendServerDisconnectFrameChunkWithRealSizeFallback(recipientConnection, recipientId, disconnectingPlayerId, firstChunk, totalInputCount);
            SendServerDisconnectFrameChunkWithRealSizeFallback(recipientConnection, recipientId, disconnectingPlayerId, secondChunk, totalInputCount);
        }

        bool HasPlayer()
        {
            return players.Count > 0;
        }

        bool HasConnectedPlayer()
        {
            for (int i = 0; i < players.Count; i++)
            {
                ServerPlayer player = players[i];
                if (player.udpConnection != null)
                {
                    return true;
                }
            }

            return false;
        }

        // A plain loop, since the relay calls this for every input message it forwards
        public ServerPlayer? GetPlayerFromConnection(NetConnection? conn)
        {
            if (conn == null) return null;
            for (int i = 0; i < players.Count; i++)
            {
                if (players[i].udpConnection == conn) return players[i];
            }
            return null;
        }

        public ServerPlayer? GetPlayerFromNatPunchthruConnection(NetConnection? conn)
        {
            if (conn == null) return null;
            return players.FirstOrDefault(p => p.natPunchthruConnection == conn);
        }

        readonly PeerInputRecipients peerInputRecipients = new();
        readonly List<NetConnection> peerInputRecipientConnections = new();

        // A sender's relayed inputs come as one message listing every player it's for, which goes out to each of them in this match.
        // Each connection is only sent one copy, so listing a player many times can't make the relay send more
        void ForwardPeerInput(NetIncomingMessage im, ushort payloadLength)
        {
            ServerPlayer? sender = GetPlayerFromConnection(im.SenderConnection);
            if (sender == null || sender.data.disconnected) return;

            peerInputRecipientConnections.Clear();
            for (int i = 0; i < peerInputRecipients.count; i++)
            {
                NetConnection? connection = GetConnectionFromPlayerId(peerInputRecipients.ids[i]);
                if (connection == null || connection == im.SenderConnection || peerInputRecipientConnections.Contains(connection)) continue;

                peerInputRecipientConnections.Add(connection);
                UdpHelper.ForwardPeerInput(server, connection, im, peerInputRecipients, i, sender.data.id, payloadLength);
            }
        }

        public NetConnection? GetConnectionFromPlayerId(byte? playerId)
        {
            if (playerId == null) return null;
            // A plain loop, since the relay calls this for every message it forwards
            for (int i = 0; i < players.Count; i++)
            {
                if (players[i].data.id == playerId) return players[i].udpConnection;
            }
            return null;
        }

        // A player whose UDP connect hasn't finished would never send inputs, stalling everyone
        public bool AreAllPlayersConnected()
        {
            for (int i = 0; i < players.Count; i++)
            {
                ServerPlayer player = players[i];
                if (!player.data.isBot && !player.data.disconnected && player.udpConnection?.Status != NetConnectionStatus.Connected) return false;
            }
            return true;
        }

        // Players whose UDP connect failed (TCP joined, UDP blocked or timed out) are never disconnected by Lidgren, so they're removed here
        void RemoveUnconnectedPlayers()
        {
            for (int i = players.Count - 1; i >= 0; i--)
            {
                ServerPlayer player = players[i];
                if (player.data.isBot || player.udpConnection != null) continue;

                player.secondsWithoutUdp += deltaTime;
                if (player.secondsWithoutUdp > NetcodeConfig.UnconnectedPlayerTimeoutSeconds)
                {
                    Log("Player " + player.data.id + " never connected over UDP, removing them from match " + settings.matchId, true);
                    player.natPunchthruConnection?.Disconnect("Never connected.");
                    players.RemoveAt(i);
                }
            }
        }

        public bool TryPrepareP2PPlayerData()
        {
            for (int i = 0; i < players.Count; i++)
            {
                ServerPlayer player = players[i];
                if (player.data.isBot || player.data.disconnected)
                {
                    continue;
                }

                if (player.udpConnection?.Status != NetConnectionStatus.Connected)
                {
                    return false;
                }

                if (string.IsNullOrEmpty(player.data.ip))
                {
                    player.data.ip = player.udpConnection.RemoteEndPoint.Address.ToString();
                }
            }

            return true;
        }

        // The hail message comes straight from the client, so it must never throw on bad input.
        static bool TryParseHailMessage(NetConnection connection, out bool isNatPunchthruConnection, out string ipv6, out string localIpv4, out byte playerId, out string joinToken)
        {
            isNatPunchthruConnection = false;
            ipv6 = "";
            localIpv4 = "";
            playerId = 0;
            joinToken = "";

            NetIncomingMessage? hail = connection.RemoteHailMessage;
            if (hail == null || !hail.ReadString(out string? hailMessage) || hailMessage == null)
            {
                return false;
            }

            isNatPunchthruConnection = hailMessage.StartsWith(NetcodeConfig.NatPunchthruHailPrefix, StringComparison.Ordinal);
            string playerIdStr = isNatPunchthruConnection ? GetNatPunchthruPlayerIdStr(hailMessage, out ipv6, out localIpv4, out joinToken) : GetPlayerIdStr(hailMessage, out joinToken);
            return byte.TryParse(playerIdStr, out playerId);
        }

        // Format: player id + separator + join token
        static string GetPlayerIdStr(string hailMessage, out string joinToken)
        {
            string[] parts = hailMessage.Split(NetcodeConfig.HailSeparator);
            joinToken = parts.Length > 1 ? parts[1] : "";
            return parts[0];
        }

        // Format: prefix + player id + separator + ipv6 + separator + local ipv4 + separator + join token, where the addresses may be empty
        static string GetNatPunchthruPlayerIdStr(string hailMessage, out string ipv6, out string localIpv4, out string joinToken)
        {
            string[] parts = hailMessage.Substring(NetcodeConfig.NatPunchthruHailPrefix.Length).Split(NetcodeConfig.HailSeparator);
            joinToken = parts.Length > 3 ? parts[3] : "";
            // Validated since clients connect to them, and a non-IP string would make them do a DNS lookup
            ipv6 = parts.Length > 1 && System.Net.IPAddress.TryParse(parts[1], out System.Net.IPAddress? ipv6Address) &&
                ipv6Address.AddressFamily == System.Net.Sockets.AddressFamily.InterNetworkV6 && !ipv6Address.IsIPv4MappedToIPv6 ? parts[1] : "";
            localIpv4 = parts.Length > 2 && System.Net.IPAddress.TryParse(parts[2], out System.Net.IPAddress? address) &&
                address.AddressFamily == System.Net.Sockets.AddressFamily.InterNetwork ? parts[2] : "";
            return parts[0];
        }

        void RegisterNatPunchthruConnection(ServerPlayer player, NetConnection connection, System.Net.IPEndPoint? endPoint, string ipv6, string localIpv4)
        {
            if (!settings.isP2P)
            {
                Log("Ignoring NAT punchthrough registration for player " + player.data.id + ": match P2P is disabled.", true);
                connection.Disconnect("NAT punchthrough disabled for match.");
                return;
            }

            if (settings.networkMode != MatchNetworkMode.Internet)
            {
                Log("Ignoring NAT punchthrough registration for player " + player.data.id + ": match network mode is " + settings.networkMode + ".", true);
                connection.Disconnect("NAT punchthrough only enabled for Internet matches.");
                return;
            }

            if (endPoint == null)
            {
                Log("Ignoring NAT punchthrough registration for player " + player.data.id + ": missing endpoint.", true);
                connection.Disconnect("Missing NAT punchthrough endpoint.");
                return;
            }

            player.natPunchthruConnection = connection;
            if (!string.IsNullOrEmpty(ipv6))
            {
                player.data.ipv6 = ipv6;
                Log("Registered IPv6 direct P2P endpoint for player " + player.data.id + ": [" + ipv6 + "]:" + player.data.GetUdpPeerListenPort(), true);
            }

            if (localIpv4 != "")
            {
                player.data.localIpv4 = localIpv4;
                Log("Registered local IPv4 direct P2P endpoint for player " + player.data.id + ": " + localIpv4 + ":" + player.data.GetUdpPeerListenPort(), true);
            }

            player.data.ip = endPoint.Address.ToString();
            player.data.natPunchthruPort = (ushort)endPoint.Port;
            Log("Registered NAT punchthrough endpoint for player " + player.data.id + ": " + player.data.ip + ":" + player.data.natPunchthruPort, true);
        }

        // Skins are named after their folders, so this is just far past any real one. An empty skin shows the default
        const int MaxSkinNameLength = 128;

        public ServerPlayer AddPlayer(PlayerRequestData playerRequestData, string joinIp)
        {
            // CreateMatchRequest/JoinMatchRequest aren't guaranteed-once (the response can get lost after this side
            // effect already ran, e.g. a TCP timeout during a burst of near-simultaneous local connects), and a
            // caller that never got a response has no way to tell "the server actually added me" from "it didn't" -
            // so it retries. Re-attach to the existing player from the original attempt instead of adding a
            // duplicate. Empty tokens never match each other, so requests that predate this field (or a client bug
            // that leaves it blank) just fall through to the normal add-new-player path below.
            if (!string.IsNullOrEmpty(playerRequestData.joinToken))
            {
                ServerPlayer? existingPlayer = players.FirstOrDefault(p => p.joinToken == playerRequestData.joinToken);
                if (existingPlayer != null)
                {
                    return existingPlayer;
                }
            }

            byte id = GetFirstAvailablePlayerId();
            int alliance = settings.isTeams ? GetFirstTeamWithRoom() : id;
            // Clients limit these too, but they go out in every match sync, so a modified client's long ones would flood every player
            string name = playerRequestData.name ?? "";
            if (name.Length > NetcodeConfig.MaxPlayerNameLength) name = name.Substring(0, NetcodeConfig.MaxPlayerNameLength);
            string skin = playerRequestData.skin ?? "";
            if (skin.Length > MaxSkinNameLength) skin = "";
            var syncedPlayerData = new SyncedPlayerData(
                GetFirstAvailableName(name),
                id,
                skin,
                false,
                alliance
            )
            {
                swapItemsWhenFull = playerRequestData.swapItemsWhenFull
            };

            var player = new ServerPlayer(syncedPlayerData) { joinToken = playerRequestData.joinToken, joinIp = joinIp };
            players.Add(player);
            return player;
        }

        public TcpResponse<bool> ChangePlayerAlliance(byte playerId, int alliance)
        {
            ServerPlayer? player = players.FirstOrDefault(p => p.data.id == playerId);
            if (player == null)
            {
                return new TcpResponse<bool>("That player is no longer in the match.");
            }

            if (!IsValidAlliance(playerId, alliance))
            {
                return new TcpResponse<bool>("That team isn't available.");
            }

            player.data.alliance = alliance;
            return new TcpResponse<bool>(true);
        }

        public TcpResponse<bool> SetPlayerSpawnItems(byte playerId, List<Shared.SpawnItem> spawnItems)
        {
            ServerPlayer? player = players.FirstOrDefault(p => p.data.id == playerId);
            if (player == null)
            {
                return new TcpResponse<bool>("That player is no longer in the match.");
            }

            bool validSlots = spawnItems.All(s => s.slot >= 0 && s.slot < Shared.GameModeSettings.MaxSpawnItems) && spawnItems.Select(s => s.slot).Distinct().Count() == spawnItems.Count;
            if (!validSlots)
            {
                return new TcpResponse<bool>("Invalid spawn item slots.");
            }

            player.data.spawnItems = spawnItems;
            player.data.pickedSpawnItems = true;
            return new TcpResponse<bool>(true);
        }

        public TcpResponse<bool> ChangeMatchSettings(MatchSettings newSettings)
        {
            newSettings.matchId = settings.matchId;
            // Can't change after creation, since the id was picked for it
            newSettings.isPrivate = settings.isPrivate;
            newSettings.matchName = MatchSettings.SanitizeMatchName(newSettings.matchName);
            settings = newSettings;
            if (!settings.isTeams)
            {
                SetNonSpectatorAlliancesToPlayerIds();
            }
            return new TcpResponse<bool>(true);
        }

        void SetNonSpectatorAlliancesToPlayerIds()
        {
            for (int i = 0; i < players.Count; i++)
            {
                SyncedPlayerData player = players[i].data;
                if (!player.IsSpectator())
                {
                    player.alliance = player.id;
                }
            }
        }

        bool IsValidAlliance(byte playerId, int alliance)
        {
            if (alliance == SyncedPlayerData.SpectatorAlliance)
            {
                return true;
            }

            if (!settings.isTeams)
            {
                return alliance == playerId;
            }

            return alliance >= 0 && alliance < players.Count;
        }

        int GetFirstTeamWithRoom()
        {
            int team = 0;
            while (players.Count(p => p.data.alliance == team) >= NetcodeConfig.DefaultTeamSize)
            {
                team++;
            }
            return team;
        }

        // Up to 99 bots get the ids after the last player's, which are also their alliances in solo matches, so they must stay under SpectatorAlliance
        const int MaxPlayerId = 27;

        // The lowest id is the host, so a new player gets one above the host's, or they'd take over as host after the original one left.
        // Falls back to the lowest free id if a lobby goes through so many hosts that ids run out
        byte GetFirstAvailablePlayerId()
        {
            byte id = GetFirstFreePlayerId(currentHostPlayerId ?? 0);
            return id <= MaxPlayerId ? id : GetFirstFreePlayerId(0);
        }

        byte GetFirstFreePlayerId(byte id)
        {
            while (players.Any(p => p.data.id == id))
            {
                id++;
            }
            return id;
        }

        public string GetFirstAvailableName(string playerName)
        {
            // Name already in use: append number at end
            while (true)
            {
                if (players.Any(p => p.data.name == playerName))
                {
                    int numberStartIndex = playerName.Length;
                    while (numberStartIndex > 0 && char.IsDigit(playerName[numberStartIndex - 1]))
                    {
                        numberStartIndex--;
                    }

                    if (numberStartIndex < playerName.Length)
                    {
                        string prefix = playerName.Substring(0, numberStartIndex);
                        long number = long.Parse(playerName.Substring(numberStartIndex));
                        string nextNumber = (number + 1).ToString();
                        int maxPrefixLength = Math.Max(0, NetcodeConfig.MaxPlayerNameLength - nextNumber.Length);
                        if (prefix.Length > maxPrefixLength)
                        {
                            prefix = prefix.Substring(0, maxPrefixLength);
                        }
                        playerName = prefix + nextNumber;
                        // Only an all 9s name of max length, whose next number is a digit longer
                        if (playerName.Length > NetcodeConfig.MaxPlayerNameLength) playerName = playerName.Substring(0, NetcodeConfig.MaxPlayerNameLength);
                    }
                    else
                    {
                        if (playerName.Length < NetcodeConfig.MaxPlayerNameLength)
                        {
                            playerName += "1";
                        }
                        else
                        {
                            playerName = playerName.Remove(playerName.Length - 1) + "1";
                        }
                    }
                }
                else
                {
                    break;
                }
            }
            return playerName;
        }

        public void StartMatch()
        {
            botInputOwnerPlayerId = currentHostPlayerId;
            if (settings.isP2P) CreateP2PKeys();
            matchStarted = true;
        }

        // A random key for each pair of players, which only those two are sent. Direct P2P connects must give it, so no one else,
        // including the match's other players, can connect as one of them. Made at start, since no one joins after
        readonly Dictionary<int, ulong> p2pKeys = new();

        static int GetP2PKeyIndex(byte playerId, byte otherPlayerId)
        {
            return Math.Min(playerId, otherPlayerId) * 256 + Math.Max(playerId, otherPlayerId);
        }

        void CreateP2PKeys()
        {
            p2pKeys.Clear();
            for (int i = 0; i < players.Count; i++)
            {
                for (int j = i + 1; j < players.Count; j++)
                {
                    if (players[i].data.isBot || players[j].data.isBot) continue;
                    ulong key;
                    do key = BitConverter.ToUInt64(RandomNumberGenerator.GetBytes(sizeof(ulong))); while (key == 0);
                    p2pKeys[GetP2PKeyIndex(players[i].data.id, players[j].data.id)] = key;
                }
            }
        }

        // Lined up with the match sync's players, 0 where there's no key
        List<ulong>? GetP2PKeys(ServerPlayer recipient)
        {
            if (p2pKeys.Count == 0) return null;
            var keys = new List<ulong>(players.Count);
            foreach (ServerPlayer player in players)
            {
                keys.Add(p2pKeys.GetValueOrDefault(GetP2PKeyIndex(recipient.data.id, player.data.id)));
            }
            return keys;
        }

        // A TCP request's claimed player id is only trusted with that player's join token, which no other client knows
        public bool IsCurrentHost(byte playerId, string joinToken)
        {
            return playerId == currentHostPlayerId && IsPlayer(playerId, joinToken);
        }

        public bool IsPlayer(byte playerId, string joinToken)
        {
            ServerPlayer? player = players.FirstOrDefault(p => p.data.id == playerId);
            return player != null && player.HasJoinToken(joinToken);
        }

        byte? GetCurrentHostPlayerId()
        {
            byte? hostPlayerId = null;
            for (int i = 0; i < players.Count; i++)
            {
                SyncedPlayerData player = players[i].data;
                if (!player.disconnected)
                {
                    if (hostPlayerId == null || player.id < hostPlayerId)
                    {
                        hostPlayerId = player.id;
                    }
                }
            }
            return hostPlayerId;
        }

        // Called from the match thread, the main thread and connect tasks, so only the first caller shuts down
        int disconnectedFlag;
        public bool disconnected => Volatile.Read(ref disconnectedFlag) == 1;
        public void Disconnect(string message)
        {
            if (Interlocked.Exchange(ref disconnectedFlag, 1) == 0)
            {
                relayServer.closingUdpPorts[udpPort] = 0;
                Log("Shutting down match: " + message);
                relayServer.RemoveMatch(this);
                server?.Shutdown(message);
            }
        }

        void Log(string message, bool logInRelease = false)
        {
            relayServer.Log(message, logInRelease);
        }
    }
}
