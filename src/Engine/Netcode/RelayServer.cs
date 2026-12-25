using Shared;
using System.Collections.Concurrent;

namespace Royale2D
{
    public class RelayServer
    {
        TcpMessageServer tcpServer;
        // Keyed by udpPort
        public ConcurrentDictionary<int, RelayServerMatch> matches = new ConcurrentDictionary<int, RelayServerMatch>();
        // Ports of shut down matches whose sockets aren't closed yet
        public ConcurrentDictionary<int, byte> closingUdpPorts = new ConcurrentDictionary<int, byte>();
        readonly object createMatchLock = new object();
        public const int baseUdpPort = 10000;
        public const int baseTcpPort = 10000;
        public const int DefaultMaxMatches = 10;
        // Called from the main thread and connect tasks, so only the first caller shuts down
        int disconnectedFlag;
        public bool disconnected => Volatile.Read(ref disconnectedFlag) == 1;
        bool inProc;
        // Each match takes a UDP port counting up from baseUdpPort, so this also bounds the port range hosts need to open
        readonly int maxMatches;

        public RelayServer(bool inProc, int maxMatches = DefaultMaxMatches)
        {
            this.inProc = inProc;
            this.maxMatches = maxMatches;
            tcpServer = new TcpMessageServer(baseTcpPort, HandleTcpMessage);
        }

        void HandleTcpMessage(TcpMessageConnection connection, string message)
        {
            char messageId = message[0];
            message = message.Substring(1);

            try
            {
                if (messageId == TcpMessageId.Create)
                {
                    CreateMatchRequest request = NetcodeSerialization.DeserializeBase64<CreateMatchRequest>(message);
                    TcpResponse<CreateMatchResponse> response = CreateMatch(request, connection.remoteIp);
                    connection.Send(NetcodeSerialization.SerializeBase64(response));
                }
                else if (messageId == TcpMessageId.Join)
                {
                    JoinMatchRequest request = NetcodeSerialization.DeserializeBase64<JoinMatchRequest>(message);
                    string joinIp = connection.remoteIp;
                    PostToMatch(connection,request.matchId, match => JoinMatch(match, request, joinIp));
                }
                else if (messageId == TcpMessageId.Start)
                {
                    StartMatchRequest request = NetcodeSerialization.DeserializeBase64<StartMatchRequest>(message);
                    PostToMatch(connection,request.matchId, match => StartMatch(match, request));
                }
                else if (messageId == TcpMessageId.ChangeAlliance)
                {
                    ChangePlayerAllianceRequest request = NetcodeSerialization.DeserializeBase64<ChangePlayerAllianceRequest>(message);
                    PostToMatch(connection,request.matchId, match => ChangePlayerAlliance(match, request));
                }
                else if (messageId == TcpMessageId.ChangeMatchSettings)
                {
                    ChangeMatchSettingsRequest request = NetcodeSerialization.DeserializeBase64<ChangeMatchSettingsRequest>(message);
                    PostToMatch(connection,request.matchId, match => ChangeMatchSettings(match, request));
                }
                else if (messageId == TcpMessageId.SetRestarting)
                {
                    SetMatchRestartingRequest request = NetcodeSerialization.DeserializeBase64<SetMatchRestartingRequest>(message);
                    PostToMatch(connection,request.matchId, match => SetMatchRestarting(match, request));
                }
                else if (messageId == TcpMessageId.SetSpawnItems)
                {
                    SetPlayerSpawnItemsRequest request = NetcodeSerialization.DeserializeBase64<SetPlayerSpawnItemsRequest>(message);
                    PostToMatch(connection, request.matchId, match => SetPlayerSpawnItems(match, request));
                }
                else if (messageId == TcpMessageId.GetOpenMatches)
                {
                    TcpResponse<GetOpenMatchesResponse> response = GetOpenMatches();
                    connection.Send(NetcodeSerialization.SerializeBase64(response));
                }
                else if (messageId == TcpMessageId.Ping)
                {
                    PingRequest request = NetcodeSerialization.DeserializeBase64<PingRequest>(message);
                    TcpResponse<bool> response = Ping(request);
                    connection.Send(NetcodeSerialization.SerializeBase64(response));
                }
                else
                {
                    throw new Exception("Invalid message id");
                }
            }
            catch (Exception ex)
            {
                // An exception escaping this handler closes the connection, so reply with an error instead of rethrowing.
                LogRequestException($"Exception when processing message with id {messageId}: {ex}");
                ReplyWithError(connection, messageId);
            }
        }

        // Error reply must use the same TcpResponse<T> as the request's normal reply so the client can deserialize it.
        void ReplyWithError(TcpMessageConnection connection, char messageId)
        {
            const string error = "The server ran into an error handling that request.";
            try
            {
                if (messageId == TcpMessageId.Create)
                {
                    connection.Send(NetcodeSerialization.SerializeBase64(new TcpResponse<CreateMatchResponse>(error)));
                }
                else if (messageId == TcpMessageId.Join)
                {
                    connection.Send(NetcodeSerialization.SerializeBase64(new TcpResponse<JoinMatchResponse>(error)));
                }
                else if (messageId == TcpMessageId.GetOpenMatches)
                {
                    connection.Send(NetcodeSerialization.SerializeBase64(new TcpResponse<GetOpenMatchesResponse>(error)));
                }
                else
                {
                    connection.Send(NetcodeSerialization.SerializeBase64(new TcpResponse<bool>(error)));
                }
            }
            catch (Exception replyEx)
            {
                Log($"Failed to send error reply for message id {messageId}: {replyEx.Message}", true);
            }
        }

        public int GetFirstAvailableUdpPort()
        {
            int port = baseUdpPort;
            while (matches.ContainsKey(port) || closingUdpPorts.ContainsKey(port))
            {
                port++;
            }
            return port;
        }

        public int GetFirstAvailableMatchId()
        {
            int matchId = 1;
            // Restarting matches still reserve their id, since the restarted match takes it over
            while (matches.Values.Any(m => m.settings.matchId == matchId))
            {
                matchId++;
            }
            return matchId;
        }

        public TcpResponse<CreateMatchResponse> CreateMatch(CreateMatchRequest request, string joinIp)
        {
            // Each TCP connection is served on its own thread, so Creates can be concurrent. The match id and port allocation must be atomic with registering the match.
            lock (createMatchLock)
            {
                if (disconnected)
                {
                    return new TcpResponse<CreateMatchResponse>("The relay server is shutting down.");
                }

                // Restarts are let through when full, since the match they replace already counts and is about to end
                bool isRestart = IsRestartOf(request.settings.matchId);
                if (!isRestart && matches.Count >= maxMatches)
                {
                    Log($"Refused to create a match: the server is at its limit of {maxMatches}");
                    return new TcpResponse<CreateMatchResponse>($"The server is full ({maxMatches} matches). Try again later.");
                }

                request.settings.matchId = isRestart ? request.settings.matchId
                    : request.settings.isPrivate ? GetRandomAvailableMatchId() : GetFirstAvailableMatchId();
                request.settings.matchName = MatchSettings.SanitizeMatchName(request.settings.matchName);

                int udpPort = GetFirstAvailableUdpPort();
                RelayServerMatch match;
                try
                {
                    match = new RelayServerMatch(this, request.settings, udpPort);
                }
                catch (Exception ex)
                {
                    // i.e. another program holds the port. Named for the player since a generic error gives them nothing to go on
                    Log($"Failed to open UDP port {udpPort} for match {request.settings.matchId}: {ex}", true);
                    return new TcpResponse<CreateMatchResponse>($"The server couldn't open UDP port {udpPort} for the match: {ex.Message}");
                }
                CreateMatchResponse response;
                try
                {
                    ServerPlayer player = match.AddPlayer(request.playerRequestData, joinIp);
                    // Build the response before Start(): once the match thread is running it owns match.players, and a join could modify it.
                    response = new CreateMatchResponse(match.settings, match.udpPort, player.data, match.players.Select(p => p.data).ToList());
                }
                catch
                {
                    // The constructor already bound the port, and an unregistered match is never shut down otherwise.
                    // Started after disconnecting so its thread just keeps the port reserved until the socket closes
                    match.Disconnect("Match creation failed.");
                    match.Start();
                    throw;
                }
                // Add before Start(): if the match dies on its first tick it removes itself, and adding it afterwards would leave a dead match listed.
                matches[match.udpPort] = match;
                match.Start();

                Log("Creating match " + request.settings.matchId + " on map " + request.settings.mapName + " and port " + match.udpPort);
                return new TcpResponse<CreateMatchResponse>(response);
            }
        }

        // A restart asks for the id of a restarting match, which the new match takes over
        bool IsRestartOf(int requestedMatchId)
        {
            return requestedMatchId > 0 &&
                !matches.Values.Any(m => m.settings.matchId == requestedMatchId && !m.isRestarting) &&
                matches.Values.Any(m => m.settings.matchId == requestedMatchId && m.isRestarting);
        }

        // Private matches aren't listed, and a random id makes them hard to find by guessing. Their range is above where public ids
        // count up to, so a private match never shows as a gap in the public numbering
        int GetRandomAvailableMatchId()
        {
            HashSet<int> usedIds = matches.Values.Select(m => m.settings.matchId).ToHashSet();
            int rangeSize = NetcodeConfig.MaxPrivateMatchId - NetcodeConfig.MinPrivateMatchId + 1;
            int start = Random.Shared.Next(rangeSize);
            // Random start then the next free id, so it can only fail if every id in the range is taken
            for (int i = 0; i < rangeSize; i++)
            {
                int matchId = NetcodeConfig.MinPrivateMatchId + ((start + i) % rangeSize);
                if (!usedIds.Contains(matchId))
                {
                    return matchId;
                }
            }
            throw new Exception("No private match ids are free.");
        }

        // Match state is owned by the match's own thread, so the TCP thread never touches it: it queues the work onto the match, and the
        // match thread runs it and sends the reply. The handlers below (JoinMatch, StartMatch, ...) therefore always run on the match thread.
        void PostToMatch<T>(TcpMessageConnection connection, int matchId, Func<RelayServerMatch, TcpResponse<T>> handler)
        {
            RelayServerMatch? match = GetActiveMatch(matchId);
            if (match == null)
            {
                Log(matchId + " not found");
                connection.Send(NetcodeSerialization.SerializeBase64(new TcpResponse<T>(MatchNotFoundError)));
                return;
            }

            match.Post(run: () =>
            {
                // This runs on the match thread, where an exception would shut the whole match down, so it must never escape.
                TcpResponse<T> response;
                try
                {
                    response = handler(match);
                }
                catch (Exception ex)
                {
                    LogRequestException($"Exception when processing request for match {matchId}: {ex}");
                    response = new TcpResponse<T>("The server ran into an error handling that request.");
                }

                try
                {
                    connection.Send(NetcodeSerialization.SerializeBase64(response));
                }
                catch (Exception ex)
                {
                    Log($"Failed to send reply for match {matchId}: {ex.GetType().Name}: {ex.Message}", true);
                }
            }, abort: () =>
            {
                try
                {
                    connection.Send(NetcodeSerialization.SerializeBase64(new TcpResponse<T>(MatchNotFoundError)));
                }
                catch
                {
                    // The client gave up already
                }
            });
        }

        const string MatchNotFoundError = "Match not found. It may have ended, or the match ID is wrong.";

        TcpResponse<JoinMatchResponse> JoinMatch(RelayServerMatch match, JoinMatchRequest request, string joinIp)
        {
            if (match.lobbyClosed)
            {
                Log("Match " + request.matchId + " has already started.");
                return new TcpResponse<JoinMatchResponse>("The match has already started.");
            }

            if (match.IsBanned(request.playerRequestData.joinToken, joinIp))
            {
                Log("Refused a kicked player's join to match " + request.matchId + " from " + joinIp, true);
                return new TcpResponse<JoinMatchResponse>("You can't join this match.");
            }

            if (match.isFull)
            {
                Log("Match " + request.matchId + " is full.");
                return new TcpResponse<JoinMatchResponse>(RelayServerMatch.MatchFullError);
            }

            ServerPlayer player = match.AddPlayer(request.playerRequestData, joinIp);
            
            Log("Returning match " + match.settings.matchId + " on map " + match.settings.mapName + " and port " + match.udpPort);
            return new TcpResponse<JoinMatchResponse>(new JoinMatchResponse(match.settings, match.udpPort, player.data, match.players.Select(p => p.data).ToList()));
        }

        TcpResponse<bool> StartMatch(RelayServerMatch match, StartMatchRequest request)
        {
            if (!match.IsCurrentHost(request.requesterPlayerId, request.requesterJoinToken))
            {
                return new TcpResponse<bool>("Only the host can start the match.");
            }

            if (!match.AreAllPlayersConnected() || match.settings.isP2P && !match.TryPrepareP2PPlayerData())
            {
                return new TcpResponse<bool>("Some players are still connecting. Try again in a moment.");
            }

            // The match thread starts it once everyone has picked
            if (match.settings.gameModeSettings.spawnItemMode == Shared.SpawnItemMode.PlayerChoice)
            {
                Log("Waiting for players to pick their spawn items");
                match.choosingSpawnItems = true;
                return new TcpResponse<bool>(true);
            }

            Log("Starting match");
            match.StartMatch();

            return new TcpResponse<bool>(true);
        }

        TcpResponse<bool> ChangePlayerAlliance(RelayServerMatch match, ChangePlayerAllianceRequest request)
        {
            if (match.lobbyClosed)
            {
                return new TcpResponse<bool>("The match has already started.");
            }

            if (!match.IsCurrentHost(request.requesterPlayerId, request.requesterJoinToken))
            {
                return new TcpResponse<bool>("Only the host can change teams.");
            }

            return match.ChangePlayerAlliance(request.playerId, request.alliance);
        }

        TcpResponse<bool> ChangeMatchSettings(RelayServerMatch match, ChangeMatchSettingsRequest request)
        {
            if (match.lobbyClosed)
            {
                return new TcpResponse<bool>("The match has already started.");
            }

            if (!match.IsCurrentHost(request.requesterPlayerId, request.requesterJoinToken))
            {
                return new TcpResponse<bool>("Only the host can change match settings.");
            }

            return match.ChangeMatchSettings(request.settings);
        }

        // Players only send their own picks
        TcpResponse<bool> SetPlayerSpawnItems(RelayServerMatch match, SetPlayerSpawnItemsRequest request)
        {
            if (!match.choosingSpawnItems || match.matchStarted)
            {
                return new TcpResponse<bool>("Spawn items can't be picked right now.");
            }

            if (!match.IsPlayer(request.playerId, request.joinToken))
            {
                return new TcpResponse<bool>("Only the player can pick their own spawn items.");
            }

            return match.SetPlayerSpawnItems(request.playerId, request.spawnItems);
        }

        TcpResponse<bool> SetMatchRestarting(RelayServerMatch match, SetMatchRestartingRequest request)
        {
            if (!match.IsCurrentHost(request.requesterPlayerId, request.requesterJoinToken))
            {
                return new TcpResponse<bool>("Only the host can restart the match.");
            }

            match.isRestarting = true;
            return new TcpResponse<bool>(true);
        }

        public TcpResponse<GetOpenMatchesResponse> GetOpenMatches()
        {
            List<OpenMatchInfo> openMatches = new();
            foreach (RelayServerMatch match in matches.Values)
            {
                // Read once, since the match thread can swap in new settings
                MatchSettings settings = match.settings;
                if (!match.lobbyClosed && !match.isRestarting && !settings.isPrivate)
                {
                    openMatches.Add(new OpenMatchInfo(settings.matchId, settings.matchName));
                }
            }

            openMatches.Sort((a, b) => a.matchId.CompareTo(b.matchId));
            return new TcpResponse<GetOpenMatchesResponse>(new GetOpenMatchesResponse(openMatches));
        }

        public TcpResponse<bool> Ping(PingRequest request)
        {
            return new TcpResponse<bool>(true);
        }

        RelayServerMatch? GetActiveMatch(int matchId)
        {
            return matches.Values.FirstOrDefault(m => m.settings.matchId == matchId && !m.isRestarting);
        }

        public void RemoveMatch(RelayServerMatch relayServerMatch)
        {
            // Key and value must both match so a repeated call can't remove a newer match that reused the port
            matches.TryRemove(new KeyValuePair<int, RelayServerMatch>(relayServerMatch.udpPort, relayServerMatch));
        }

        public void Disconnect(string message)
        {
            if (Interlocked.Exchange(ref disconnectedFlag, 1) == 0)
            {
                Log("Shutting down relay server.", true);
                // So a concurrent create can't add a match after this loop, leaving it holding its port
                lock (createMatchLock)
                {
                    foreach (RelayServerMatch match in matches.Values)
                    {
                        match?.Disconnect(message);
                    }
                }

                tcpServer?.Stop();
            }
        }

        const long RequestExceptionLogIntervalMs = 10000;
        readonly object requestExceptionLogLock = new object();
        long? lastRequestExceptionLogTime;
        int skippedRequestExceptions;

        // Anyone can cause these by sending bad requests, so they're throttled or they'd push everything else out of the log. Any thread
        void LogRequestException(string message)
        {
            lock (requestExceptionLogLock)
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
            }
            Log(message, true);
        }

        public void Log(string message, bool logInRelease = false)
        {
            if (inProc)
            {
                message = "Relay Server: " + message;
            }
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
