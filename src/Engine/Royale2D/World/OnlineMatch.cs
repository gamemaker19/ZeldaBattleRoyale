using Lidgren.Network;
using Shared;

namespace Royale2D
{
    public class OnlineMatch : Match
    {
        // Identifies this process's Create/Join attempts to RelayServerMatch.AddPlayer so a retried request (e.g.
        // from QuickJoinMenu, or a player re-clicking Join after a timeout) re-attaches to the player it already
        // created server-side instead of adding a duplicate. See PlayerRequestData.joinToken.
        // Also proves to the relay server that a request or connection really comes from this player, so it must never be sent to other clients
        public static readonly string JoinToken = Guid.NewGuid().ToString();

        public RelayServerTcpClient matchTcpClient;   // This is the TCP connection to the relay server.
        public RelayServerUdpClient matchUdpClient;   // This is the UDP connection to the relay server
        public UdpInputSyncPeer? udpInputSyncPeer;

        public OnlineMatchLocalContext localContext;
        public RelayServer? relayServer;              // If running the relay server in the same process, this is the object for it

        // Extra frames of input delay the player picked for this match, which gives their inputs more time to reach the others. It doesn't help
        // others' inputs get here. Not saved, so nobody is left with input lag from a match long ago
        public int extraDelayFrames;
        public static readonly List<string> ExtraDelayFramesOptions = ["0", "1", "2", "3", "4", "5", "6"];

        const int RestartJoinRetryDelayFrames = 60;
        // Early attempts are expected to fail until the host has created the restarted match, so this allows plenty of time for that
        const int MaxRestartJoinAttempts = 15;

        bool leftMatch;
        public bool kickedByHost;
        bool shouldJoinRestartedMatch;
        // The host started in player choice spawn item mode, and the relay server is waiting for everyone's picks before starting the match.
        // Only ever turns on, since the host set it before the relay's sync says so
        public bool choosingSpawnItems;
        Task<OnlineMatch>? restartJoinTask;
        int restartJoinRetryFrames;
        int restartJoinAttempts;
        // The host settings whose asset checksums this client last confirmed match its own
        MatchSettings? lastCheckedSettings;
        public bool disconnected
        {
            get
            {
                bool dc = matchUdpClient.client.ConnectionStatus == NetConnectionStatus.Disconnected;
                return dc;
            }
        }

        public byte? currentHostPlayerId => GetCurrentHostPlayerId();
        public bool isHost => mainPlayer.id == currentHostPlayerId;
        public bool isClient => !isHost;
        public bool isBotInputOwner => botInputOwnerPlayerId == mainPlayer.id;
        public string lobbyServerText => localContext.lobbyServerText;
        public OnlineWorldHost? onlineWorldHost => worldHost as OnlineWorldHost;
        public bool desyncDetected;
        public int desyncFrameNum = -1;
        // Set by the relay server. Only the host can change it, so it's simple last-write-wins state
        public bool isPaused;
        // Chosen by the relay server when the match starts, since each client's view of who is disconnected can differ
        public byte? botInputOwnerPlayerId;
        // The host waits for the relay server's start sync like everyone else, so it starts from the same players and settings
        public bool startRequested;

        OnlineMatch(OnlineMatchLocalContext localContext, MatchSettings settings, RelayServerTcpClient matchTcpClient, int matchUdpPort, SyncedPlayerData mainPlayer, RelayServer? relayServer) :
            base(settings, mainPlayer)
        {
            try
            {
                this.matchTcpClient = matchTcpClient;
                this.localContext = localContext;
                this.relayServer = relayServer;

                matchUdpClient = new RelayServerUdpClient(localContext.relayServerIp, matchUdpPort, Options.main.GetUdpTimeoutSeconds(), OnReceiveUdpMessage, OnDisconnectedFromRelayServer);
                matchUdpClient.Connect(mainPlayer.id, JoinToken);
            }
            catch
            {
                Disconnect("error", true);
                throw;
            }
        }

        public static OnlineMatch Create(OnlineMatchLocalContext localContext, MatchSettings matchSettings)
        {
            return Create(localContext, matchSettings, null);
        }

        static OnlineMatch Create(OnlineMatchLocalContext localContext, MatchSettings matchSettings, RelayServer? existingRelayServer)
        {
            matchSettings.networkMode = GetMatchNetworkMode(localContext.mode);
            AssetChecksums.Stamp(matchSettings);
            RelayServer? relayServer = existingRelayServer;
            if (relayServer?.disconnected == true)
            {
                relayServer = null;
            }

            bool createdRelayServer = false;
            RelayServerTcpClient? matchTcpClient = null;
            try
            {
                if (relayServer == null && localContext.inProcRelayServer)
                {
                    relayServer = new RelayServer(true);
                    createdRelayServer = true;
                }

                matchTcpClient = new RelayServerTcpClient(localContext.relayServerIp, Options.main.GetTcpTimeoutSeconds());
                PlayerRequestData playerRequestData = Options.main.getPlayerRequestData();
                playerRequestData.joinToken = JoinToken;
                CreateMatchResponse matchResponse = matchTcpClient.SendTcpRequest<CreateMatchResponse>(new CreateMatchRequest(matchSettings, playerRequestData));

                SyncedPlayerData mainPlayer = matchResponse.playerData;

                OnlineMatch match = new OnlineMatch(localContext, matchResponse.settings, matchTcpClient, matchResponse.udpPort, mainPlayer, relayServer);
                if (matchResponse.playerDatas.Count > 0)
                {
                    match.players = matchResponse.playerDatas;
                }
                return match;
            }
            catch
            {
                if (createdRelayServer)
                {
                    relayServer?.Disconnect("error");
                }
                matchTcpClient?.Disconnect("error");
                throw;
            }
        }

        public static OnlineMatch Join(int matchId, OnlineMatchLocalContext localContext)
        {
            RelayServerTcpClient? matchTcpClient = null;
            try
            {
                matchTcpClient = new RelayServerTcpClient(localContext.relayServerIp, Options.main.GetTcpTimeoutSeconds());
                PlayerRequestData playerRequestData = Options.main.getPlayerRequestData();
                playerRequestData.joinToken = JoinToken;
                JoinMatchResponse matchResponse = matchTcpClient.SendTcpRequest<JoinMatchResponse>(new JoinMatchRequest(matchId, playerRequestData));

                SyncedPlayerData mainPlayer = matchResponse.playerData;
                OnlineMatch match = new OnlineMatch(localContext, matchResponse.settings, matchTcpClient, matchResponse.udpPort, mainPlayer, null);

                // Checked after connecting so disconnecting cleanly removes this player from the relay's match
                string assetMismatchError = AssetChecksums.GetMismatchError(matchResponse.settings);
                if (assetMismatchError != "")
                {
                    match.Disconnect(assetMismatchError, false);
                    throw new AssetMismatchException(assetMismatchError);
                }
                match.lastCheckedSettings = matchResponse.settings;

                // Without the full list until the first match sync arrives, the joiner would briefly compute itself as host
                if (matchResponse.playerDatas.Count > 0)
                {
                    match.players = matchResponse.playerDatas;
                }
                return match;
            }
            catch
            {
                matchTcpClient?.Disconnect("error");
                throw;
            }
        }

        public static OnlineMatch JoinFirstOpenMatch(OnlineMatchLocalContext localContext)
        {
            List<OpenMatchInfo> openMatches = GetOpenMatches(localContext.relayServerIp);
            if (openMatches.Count == 0)
            {
                throw new Exception("No open matches found.");
            }
            return Join(openMatches[0].matchId, localContext);
        }

        // The relay server's matches that haven't started yet, sorted by id
        public static List<OpenMatchInfo> GetOpenMatches(string relayServerIp)
        {
            RelayServerTcpClient? matchTcpClient = null;
            try
            {
                matchTcpClient = new RelayServerTcpClient(relayServerIp, Options.main.GetTcpTimeoutSeconds());
                return matchTcpClient.SendTcpRequest<GetOpenMatchesResponse>(new GetOpenMatchesRequest()).matches;
            }
            finally
            {
                matchTcpClient?.Disconnect("done");
            }
        }

        static MatchNetworkMode GetMatchNetworkMode(CreateOrJoinMenuMode mode)
        {
            return mode == CreateOrJoinMenuMode.Internet ? MatchNetworkMode.Internet : MatchNetworkMode.Lan;
        }

        protected override void OnStart()
        {
            if (settings.isP2P && Debug.main?.disableDirectConnections != true)
            {
                try
                {
                    udpInputSyncPeer ??= new UdpInputSyncPeer(mainPlayer, OnReceiveUdpMessage, OnDirectP2PDisconnect);
                    // NOTE: this isn't blocking, so the match starts locally without direct connections immediately ready yet.
                    // However, this should be fine - it falls back to relay server until the direct connections are initialized,
                    // so the worse input lag will only happen for a little bit, i.e. battle bus phase where it matters less anyway
                    udpInputSyncPeer.InitUdpConnections(this);
                }
                catch (Exception ex)
                {
                    Logger.LogRelease("Failed to start direct P2P peer, using relay server fallback. Reason: " + ex.Message);
                    udpInputSyncPeer = null;
                }
            }

            // Here rather than in the lobby menu so every player hears it when the match begins, not just the host who started it
            Game.PlaySound("sword shine 1");
            AddLightweightBotPlayers();
        }

        protected override WorldHost CreateWorldHost()
        {
            return new OnlineWorldHost(this);
        }

        void AddLightweightBotPlayers()
        {
            RemoveExistingBotPlayers();
            players.Sort((a, b) => a.id.CompareTo(b.id));

            byte nextPlayerId = GetNextLightweightBotPlayerId();
            int botNumber = 1;
            NetcodeSafeRng botSkinRng = Assets.CreateBotSkinRng(settings.rngSeed);
            if (settings.isTeams && !IsGladiator())
            {
                int botTeamSize = Math.Clamp(settings.botTeamSize, OfflineMatch.MinOpponentTeamSize, OfflineMatch.MaxTeamSize);
                int maxBotTeamCount = Math.Max(0, OfflineMatch.MaxBotCount / botTeamSize);
                int botTeamCount = Math.Clamp(settings.botTeamCount, 0, maxBotTeamCount);
                settings.botTeamSize = botTeamSize;
                settings.botTeamCount = botTeamCount;
                settings.cpuCount = botTeamCount * botTeamSize;

                int firstBotAlliance = GetFirstLightweightBotAlliance();
                for (int team = 0; team < botTeamCount; team++)
                {
                    int alliance = firstBotAlliance + team;
                    for (int teamIndex = 0; teamIndex < botTeamSize; teamIndex++)
                    {
                        AddLightweightBotPlayer(nextPlayerId, botNumber, alliance, botSkinRng);
                        nextPlayerId++;
                        botNumber++;
                    }
                }
            }
            else
            {
                int botCount = GetLightweightBotCount();
                settings.cpuCount = botCount;
                settings.botTeamCount = 0;
                List<int>? botAlliances = settings.isTeams ? GetEvenedOutBotAlliances(botCount) : null;
                for (int i = 0; i < botCount; i++)
                {
                    AddLightweightBotPlayer(nextPlayerId, botNumber, botAlliances?[i] ?? nextPlayerId, botSkinRng);
                    nextPlayerId++;
                    botNumber++;
                }
            }
        }


        public static int GetMaxBotFillTo(bool isGladiator) => isGladiator ? MaxGladiatorPlayerCount : OfflineMatch.MaxBotCount + 1;

        public const int MaxGladiatorPlayerCount = 4;

        // Bots added when the match starts. Battle royale teams add whole bot teams. Every process works it out from the same synced players
        public int GetLightweightBotCount()
        {
            if (settings.isTeams && !IsGladiator())
            {
                int botTeamSize = Math.Clamp(settings.botTeamSize, OfflineMatch.MinOpponentTeamSize, OfflineMatch.MaxTeamSize);
                return Math.Clamp(settings.botTeamCount, 0, OfflineMatch.MaxBotCount / botTeamSize) * botTeamSize;
            }
            if (settings.botFillTo is int fillTo)
            {
                fillTo = Math.Clamp(fillTo, 0, GetMaxBotFillTo(IsGladiator()));
                return Math.Clamp(fillTo - GetNonSpectatorHumanCount(), 0, OfflineMatch.MaxBotCount);
            }
            return Math.Clamp(settings.cpuCount, 0, OfflineMatch.MaxBotCount);
        }

        public int GetNonSpectatorHumanCount()
        {
            int humanCount = 0;
            for (int i = 0; i < players.Count; i++)
            {
                if (!players[i].isBot && !players[i].IsSpectator()) humanCount++;
            }
            return humanCount;
        }

        // Null if the match can start. Otherwise why not, i.e. it would be won instantly by the only player or team
        public string? GetCantStartReason()
        {
            int humanCount = GetNonSpectatorHumanCount();
            if (IsGladiator() && humanCount > MaxGladiatorPlayerCount)
            {
                return $"Gladiator allows at most {MaxGladiatorPlayerCount} non-spectators.";
            }

            int botCount = GetLightweightBotCount();
            if (!settings.isTeams)
            {
                return humanCount + botCount < 2 ? "Need at least 2 non-spectators to start." : null;
            }

            HashSet<int> alliances = [];
            for (int i = 0; i < players.Count; i++)
            {
                if (!players[i].isBot && !players[i].IsSpectator()) alliances.Add(players[i].alliance);
            }

            int teamCount;
            if (IsGladiator())
            {
                alliances.UnionWith(GetEvenedOutBotAlliances(botCount));
                teamCount = alliances.Count;
            }
            else
            {
                // Battle royale bots come in whole teams of their own
                teamCount = alliances.Count + botCount / Math.Clamp(settings.botTeamSize, OfflineMatch.MinOpponentTeamSize, OfflineMatch.MaxTeamSize);
            }
            return teamCount == 0 || (teamCount < 2 && !Debug.IsDebugBuild) ? "Need at least 2 teams to start." : null;
        }

        // Each bot joins the smallest team, with at least two teams so there's someone to fight. Ties go to the newest team, so bots
        // team up with each other before joining humans
        List<int> GetEvenedOutBotAlliances(int botCount)
        {
            SortedDictionary<int, int> allianceToSize = [];
            for (int i = 0; i < players.Count; i++)
            {
                SyncedPlayerData player = players[i];
                if (player.isBot || player.IsSpectator()) continue;
                allianceToSize[player.alliance] = allianceToSize.GetValueOrDefault(player.alliance) + 1;
            }

            int nextBotAlliance = GetFirstLightweightBotAlliance();
            List<int> botAlliances = [];
            for (int i = 0; i < botCount; i++)
            {
                if (allianceToSize.Count < 2)
                {
                    allianceToSize[nextBotAlliance] = 0;
                    nextBotAlliance++;
                }

                int smallestAlliance = allianceToSize.Keys.First();
                foreach ((int alliance, int size) in allianceToSize)
                {
                    if (size <= allianceToSize[smallestAlliance]) smallestAlliance = alliance;
                }

                allianceToSize[smallestAlliance]++;
                botAlliances.Add(smallestAlliance);
            }
            return botAlliances;
        }

        void RemoveExistingBotPlayers()
        {
            for (int i = players.Count - 1; i >= 0; i--)
            {
                if (players[i].isBot)
                {
                    players.RemoveAt(i);
                }
            }
        }

        byte GetNextLightweightBotPlayerId()
        {
            int maxPlayerId = -1;
            for (int i = 0; i < players.Count; i++)
            {
                maxPlayerId = Math.Max(maxPlayerId, players[i].id);
            }
            return (byte)(maxPlayerId + 1);
        }

        int GetFirstLightweightBotAlliance()
        {
            int firstBotAlliance = 0;
            for (int i = 0; i < players.Count; i++)
            {
                SyncedPlayerData player = players[i];
                if (!player.IsSpectator())
                {
                    firstBotAlliance = Math.Max(firstBotAlliance, player.alliance + 1);
                }
            }
            return firstBotAlliance;
        }

        void AddLightweightBotPlayer(byte playerId, int botNumber, int alliance, NetcodeSafeRng botSkinRng)
        {
            players.Add(new SyncedPlayerData("Bot" + botNumber, playerId)
            {
                isBot = true,
                alliance = alliance,
                skin = Assets.GetRandomBotSkinName(botSkinRng, IsGladiator())
            });
        }

        byte? GetCurrentHostPlayerId()
        {
            byte? hostPlayerId = null;
            for (int i = 0; i < players.Count; i++)
            {
                SyncedPlayerData player = players[i];
                if (!player.isBot && !player.disconnected)
                {
                    if (hostPlayerId == null || player.id < hostPlayerId)
                    {
                        hostPlayerId = player.id;
                    }
                }
            }
            return hostPlayerId;
        }

        public override void Update()
        {
            // Before the relay server's messages, since once those say a player disconnected, their direct inputs still queued are ignored
            udpInputSyncPeer?.UpdateReceive(this);
            matchUdpClient.UpdateReceive();
            // A received disconnect can leave, and the rest would act on a torn down match, i.e. load a world nothing cleans up
            if (leftMatch) return;
            udpInputSyncPeer?.UpdateConnections(this);

            if (shouldJoinRestartedMatch)
            {
                UpdateJoinRestartedMatch();
                return;
            }

            UpdatePendingStart();
            worldHost?.Update();
            if (!leftMatch && onlineWorldHost?.inputSyncer.missedFinalFrames == true)
            {
                Leave("Your connection fell too far behind to keep watching the match.", true);
                return;
            }

            matchUdpClient.UpdateSend();
            udpInputSyncPeer?.UpdateSend();
        }

        // The host can change the map in the lobby, so a client re-checks whenever the host's checksums change, and leaves if its files differ.
        // Returns false if it left
        bool TryAcceptAssetChecksums(MatchSettings newSettings)
        {
            // Messages already queued in the same receive loop can still arrive after leaving
            if (leftMatch) return false;

            if (lastCheckedSettings != null &&
                lastCheckedSettings.mapName == newSettings.mapName &&
                lastCheckedSettings.mapChecksum == newSettings.mapChecksum &&
                lastCheckedSettings.spritesChecksum == newSettings.spritesChecksum)
            {
                return true;
            }

            string assetMismatchError = AssetChecksums.GetMismatchError(newSettings);
            if (assetMismatchError != "")
            {
                Leave(assetMismatchError, true);
                return false;
            }

            lastCheckedSettings = newSettings;
            return true;
        }

        public void OnReceiveUdpMessage(IUdpMessage udpMessage)
        {
            // Messages read in the same batch as a disconnect still arrive after it left, i.e. a start sync would close the leave message
            if (leftMatch) return;
            if (udpMessage is ServerToClientMatchSyncUM matchSyncUM)
            {
                if (matchSyncUM.isRestarting && !isRestarting)
                {
                    Logger.Log("Match is restarting.");
                    if (isClient)
                    {
                        shouldJoinRestartedMatch = true;
                    }
                }
                isRestarting = matchSyncUM.isRestarting;

                if (!started && !isHost && !TryAcceptAssetChecksums(matchSyncUM.settings))
                {
                    return;
                }

                if (!matchSyncUM.matchStarted && !started)
                {
                    settings = matchSyncUM.settings;
                    players = matchSyncUM.playerDatas;
                    choosingSpawnItems |= matchSyncUM.choosingSpawnItems;
                }
                else if (matchSyncUM.matchStarted && !started)
                {
                    Logger.Log("Received message from relay server to start match. Starting...");
                    settings = matchSyncUM.settings;
                    players = matchSyncUM.playerDatas;
                    botInputOwnerPlayerId = matchSyncUM.botInputOwnerPlayerId;
                    SetP2PKeys(matchSyncUM);
                    Start();
                }
                else if (matchSyncUM.matchStarted && started)
                {
                    SyncPlayerDatasAfterStart(matchSyncUM.playerDatas);
                    isPaused = matchSyncUM.isPaused;
                }
                bool desyncDetectedNow = !desyncDetected && matchSyncUM.desyncDetected;
                desyncDetected = matchSyncUM.desyncDetected;
                desyncFrameNum = matchSyncUM.desyncFrameNum;
                if (desyncDetectedNow)
                {
                    Logger.LogRelease($"Desync detected at frame {desyncFrameNum}, as player {mainPlayer.id}");
#if DEBUG
                    onlineWorldHost?.inputSyncer?.WriteDesyncStateHashDumpOnce(desyncFrameNum);
#endif
                }
            }
            else if (udpMessage is PeerToPeerInputUM peerInputUM)
            {
                // If our world is null, we can still receive others' input messages if their match/world started earlier than ours due to CPU execution speed or other factors
                // But we are covered by the "ack" system in that case so even if we miss the messages and "swallow" them here, we're fine,
                // the next round of UDP messages will cover us (benefits of a pull system vs a push system!)
                onlineWorldHost?.inputSyncer?.OnReceiveInputMessage(peerInputUM);
            }
            else if (udpMessage is ServerToClientDcFramesUM dcFramesUM)
            {
                onlineWorldHost?.inputSyncer?.OnReceiveDisconnectFrames(dcFramesUM);
            }
            else if (udpMessage is ServerToClientTextMessageUM textMessageUM)
            {
                AddChatMessageFromNetwork(textMessageUM);
            }
            else if (udpMessage is ServerToClientMapMarkerUM mapMarkerUM)
            {
                world?.mapMarkers.OnNetworkMessage(mapMarkerUM);
            }
        }

        // Direct P2P keys by player id, from the match sync that started the match. See ServerToClientMatchSyncUM.p2pKeys
        readonly Dictionary<byte, ulong> p2pKeys = new();

        void SetP2PKeys(ServerToClientMatchSyncUM matchSyncUM)
        {
            p2pKeys.Clear();
            if (matchSyncUM.p2pKeys == null) return;
            for (int i = 0; i < matchSyncUM.playerDatas.Count && i < matchSyncUM.p2pKeys.Count; i++)
            {
                if (matchSyncUM.p2pKeys[i] != 0) p2pKeys[matchSyncUM.playerDatas[i].id] = matchSyncUM.p2pKeys[i];
            }
        }

        public ulong? GetP2PKey(byte playerId)
        {
            return p2pKeys.TryGetValue(playerId, out ulong key) ? key : null;
        }

        public bool CanPause()
        {
            return isHost && world != null &&!world.gameMode.IsWinPresented();
        }

        // Takes effect when the relay server's match sync comes back, so every client (host included) applies it the same way
        public void SetPaused(bool paused)
        {
            if (!isHost)
            {
                throw new Exception("Only host can pause match");
            }

            UdpHelper.Send(matchUdpClient.client, new ClientToServerSetPausedUM(paused));
        }

        // The Status column of the lobby and the player list
        public string GetPlayerStatusText(SyncedPlayerData player)
        {
            if (player.id == currentHostPlayerId) return "Host";
            return player.muted ? "Muted" : "";
        }

        // Like pausing, the result arrives with the relay server's next match sync. Kicks are ignored while players choose spawn items
        public void SendHostCommand(byte targetPlayerId, HostCommand command)
        {
            if (!isHost)
            {
                throw new Exception("Only host can kick or mute players");
            }

            UdpHelper.Send(matchUdpClient.client, new ClientToServerHostCommandUM(targetPlayerId, command));
        }

        public void SetRestarting()
        {
            if (!isHost)
            {
                throw new Exception("Only host can mark match as restarting");
            }

            matchTcpClient.SendTcpRequest<bool>(new SetMatchRestartingRequest(settings.matchId, mainPlayer.id, JoinToken));
            isRestarting = true;
        }

        const string RestartNotice = "Host created new match.";

        // Leaves this match for the restart on the main thread, and returns the blocking part (creating the restarted match) to run
        // off it, i.e. through OnlineMatchConnectMenu
        public Func<OnlineMatch> BeginRestart(MatchSettings restartedMatchSettings)
        {
            if (!isHost)
            {
                throw new Exception("Only host can restart match");
            }

            SetRestarting();
            LeaveForRestart();
            OnlineMatchLocalContext restartLocalContext = localContext;
            RelayServer? restartRelayServer = relayServer;
            return () =>
            {
                try
                {
                    // Not shared with the main thread until this returns, so its chat is safe to touch here
                    OnlineMatch restartedMatch = Create(restartLocalContext, restartedMatchSettings, restartRelayServer);
                    restartedMatch.AddLobbyNotice(RestartNotice);
                    return restartedMatch;
                }
                catch
                {
                    // This match is already left, so an embedded relay server would be left holding its port with nothing to host
                    restartRelayServer?.Disconnect("error");
                    throw;
                }
            };
        }

        // Joining blocks for a while, so it runs off the main thread and is polled here each frame, retrying after a delay if it fails
        void UpdateJoinRestartedMatch()
        {
            if (restartJoinTask == null)
            {
                if (restartJoinRetryFrames > 0)
                {
                    restartJoinRetryFrames--;
                    return;
                }

                int matchId = settings.matchId;
                OnlineMatchLocalContext joinLocalContext = localContext;
                restartJoinAttempts++;
                restartJoinTask = Task.Run(() => Logger.WithoutReleaseLogs(() => Join(matchId, joinLocalContext)));
                return;
            }

            if (!restartJoinTask.IsCompleted)
            {
                return;
            }

            Task<OnlineMatch> completedTask = restartJoinTask;
            restartJoinTask = null;
            if (completedTask.Status == TaskStatus.RanToCompletion)
            {
                OnlineMatch restartedMatch = completedTask.Result;
                LeaveForRestart();
                restartedMatch.AddLobbyNotice(RestartNotice);
                Match.current = restartedMatch;
                Menu.ChangeMenu(new MatchLobbyMenu(new MainMenu(), restartedMatch));
                return;
            }

            if (completedTask.Exception?.GetBaseException() is AssetMismatchException assetMismatchException)
            {
                Leave(assetMismatchException.Message, true);
                return;
            }

            string joinError = completedTask.Exception?.GetBaseException().Message ?? "";
            if (restartJoinAttempts >= MaxRestartJoinAttempts)
            {
                Logger.LogRelease($"Gave up joining restarted match after {MaxRestartJoinAttempts} attempts. Last error: {completedTask.Exception?.GetBaseException()}");
                Leave("Couldn't rejoin the match after the host restarted it." + (joinError != "" ? " " + joinError : ""), true);
                return;
            }

            Logger.Log("Failed to join restarted match, will retry: " + joinError);
            restartJoinRetryFrames = RestartJoinRetryDelayFrames;
        }

        void LeaveForRestart()
        {
            if (!leftMatch)
            {
                leftMatch = true;
                Disconnect(MatchDisconnectMessages.RestartingMatchReason, false);
                base.Leave("", false);
                MusicManager.main.ChangeMusic("");
                MusicManager.main.PlayMainMenuMusic();
            }
        }

        public void SyncPlayerDatasAfterStart(List<SyncedPlayerData> serverPlayerDatas)
        {
            // We need to not replace player list after the match has started for two reasons:
            // 1. Some time after match starts the server will stop sending most static player data fields to preserve bandwidth (GMPERF implement this optimization)
            // 2. Also we need to preserve references to SyncedPlayerData in WorldHost's inputSyncer.remotePlayers
            foreach (SyncedPlayerData serverPlayerData in serverPlayerDatas)
            {
                SyncedPlayerData localPlayerData = players.First(p => p.id == serverPlayerData.id);
                if (serverPlayerData.disconnected && !localPlayerData.disconnected)
                {
                    world?.mapMarkers.RemovePlayerMarkers(serverPlayerData.id);
                }
                localPlayerData.disconnected = serverPlayerData.disconnected;
                localPlayerData.disconnectType = serverPlayerData.disconnectType;
                localPlayerData.ping = serverPlayerData.ping;
                localPlayerData.ip = serverPlayerData.ip;
                localPlayerData.natPunchthruPort = serverPlayerData.natPunchthruPort;
                localPlayerData.ipv6 = serverPlayerData.ipv6;
                localPlayerData.localIpv4 = serverPlayerData.localIpv4;
                localPlayerData.muted = serverPlayerData.muted;
            }
        }

        void OnDisconnectedFromRelayServer(string reason)
        {
            kickedByHost = reason == MatchDisconnectMessages.KickedReason;
            Leave(MatchDisconnectMessages.GetMatchDisconnectAlert(reason, isClient), true);
        }

        // We can log a chat/killfeed entry here or indicate something to the user if we'd like? Note that if the other end manually left, this is expected
        void OnDirectP2PDisconnect()
        {
        }

        public override void Leave(string forceLeaveMessage, bool changeMenuAfterLeave)
        {
            if (!leftMatch)
            {
                leftMatch = true;
                Disconnect(forceLeaveMessage == "" ? MatchDisconnectMessages.ManualLeaveReason : forceLeaveMessage, true);
                // Nothing polls an in-flight restart join after leaving, so a match it joins would stay connected as a ghost player
                restartJoinTask?.ContinueWith(task =>
                {
                    if (task.Status == TaskStatus.RanToCompletion)
                    {
                        task.Result.Disconnect(MatchDisconnectMessages.ManualLeaveReason, false);
                    }
                }, TaskScheduler.Default);
                restartJoinTask = null;
                base.Leave(forceLeaveMessage, changeMenuAfterLeave);
            }
        }

        public void Disconnect(string reason, bool disconnectRelayServer)
        {
            // Debug only, since failures that lead here are already logged where they happen
            Logger.Log("Disconnecting. Reason: " + reason);
            matchTcpClient?.Disconnect(reason);
            matchUdpClient?.Disconnect(reason);
            udpInputSyncPeer?.Disconnect(reason, this);

            // If the relay server is running locally in-proc (i.e. you are host and not running it separately), this will shut it down, ending the match for everyone
            if (disconnectRelayServer)
            {
                relayServer?.Disconnect(reason);
            }
        }

        // SendInputMessage sends over udpInputSyncPeer instead of matchUdpClient whenever a direct P2P connection is up,
        // so both peers must be summed or this under-reports
        public (long sent, long received) GetTotalNetBytes()
        {
            NetPeerStatistics stats = matchUdpClient.client.Statistics;
            NetPeerStatistics? p2pStats = udpInputSyncPeer?.peer.Statistics;
            return (stats.SentBytes + (p2pStats?.SentBytes ?? 0), stats.ReceivedBytes + (p2pStats?.ReceivedBytes ?? 0));
        }

        // Inputs go direct whenever there's a direct connection, and via the relay server when there isn't, or while it seems stalled
        // or slower than the relay (see UdpInputSyncPeer.ShouldAlsoSendViaRelay)
        public void GetInputRoutes(byte recipientId, out bool direct, out bool viaRelay)
        {
            direct = udpInputSyncPeer?.IsConnected(recipientId) == true;
            viaRelay = !direct || udpInputSyncPeer!.ShouldAlsoSendViaRelay(recipientId, GetRelayRoundtripSeconds(recipientId));
        }

        // Round trip of the route inputs to this player rely on. If they're also sent via the relay, the direct connection is stalled
        // or slower, so it's the relay's. Null if not measured yet
        public int? GetInputRoundtripMs(SyncedPlayerData player)
        {
            GetInputRoutes(player.id, out _, out bool viaRelay);
            ushort? directPing = viaRelay ? null : udpInputSyncPeer?.GetDirectPing(player.id);
            // Relayed inputs travel through both players' connections to the relay
            return directPing ?? mainPlayer.ping + player.ping;
        }

        // A direct message has a single recipient. A relayed one can list several, and the relay server copies it to each
        public void SendInputMessage(PeerToPeerInputUM sendInputMessage, byte[] payloadBytes, bool direct)
        {
            if (direct)
            {
                UdpHelper.SendSerialized(udpInputSyncPeer!.peer, udpInputSyncPeer.GetPlayerNetPeer(sendInputMessage.recipients.ids[0]), sendInputMessage, payloadBytes);
            }
            else
            {
                UdpHelper.SendSerialized(matchUdpClient.client, sendInputMessage, payloadBytes);
            }
        }

        // Inputs relayed to another player go through both players' connections to the relay server. Null if either isn't measured yet
        double? GetRelayRoundtripSeconds(byte otherPlayerId)
        {
            double myRoundtripSeconds = matchUdpClient.client.ServerConnection?.AverageRoundtripTime ?? -1;
            if (myRoundtripSeconds < 0) return null;

            for (int i = 0; i < players.Count; i++)
            {
                if (players[i].id == otherPlayerId)
                {
                    ushort? otherPingMs = players[i].ping;
                    return otherPingMs == null ? null : myRoundtripSeconds + otherPingMs.Value / 1000.0;
                }
            }
            return null;
        }
    }
}
