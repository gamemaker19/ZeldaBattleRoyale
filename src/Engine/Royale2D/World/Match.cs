using Shared;
using System.Runtime;


namespace Royale2D
{
    // Match is the high-level wrapper encapsulating a match (whether online or offline) and all its data
    public abstract class Match
    {
        public static Match? current;
        public WorldHost? worldHost;
        public World? world => worldHost?.world;

        // True as soon as Start() is called, even while still waiting out the start delay before the world exists
        public bool started => startTimestamp != null;
        public bool isRestarting;
        // Minimum real time from Start() to the world starting. Loading the world (map assets, skins, etc) counts toward it, since it's created early (see pendingWorldHost)
        // This is to prevent a quick jarring transition and make loading the match feel more like LTTP loading the game from main menu
        static double StartDelaySeconds => Debug.main != null ? 0 : 2;
        // Lets the screen go black before loading freezes it, instead of leaving the lobby frozen on screen
        const double BlackScreenSecondsBeforeLoading = 0.1;
        long? startTimestamp;
        // Created during the start delay so its loading isn't added on top of it, and only used (updated, rendered) once the delay is over
        WorldHost? pendingWorldHost;
        public MatchSettings settings;
        // The single shared gameplay RNG stream. ONLY core deterministic gameplay may draw from it, since any extra or missing draw desyncs everything after it.
        // For cosmetic or setup randomness use a separate NetcodeSafeRng instance (i.e. seeded from settings.rngSeed with a salt), never this one
        public NetcodeSafeRng netcodeSafeRng;
        public byte mainPlayerId;
        public List<SyncedPlayerData> players = new List<SyncedPlayerData>();
        public SyncedPlayerData mainPlayer
        {
            get
            {
                foreach (SyncedPlayerData player in players)
                {
                    if (player.id == mainPlayerId) return player;
                }
                throw new InvalidOperationException($"Main player {mainPlayerId} not found in match players");
            }
        }
        public bool savedReplayAfterMatchEnd;
        public bool autoSavedLastReplayOnDeath;
        // Picked on the first auto save, so the save at the end of the match replaces the one from when the player died
        public FilePath? autoSaveReplayFilePath;
        // Background write of lastreplay.bin once the match is over. Never cleared, so it only runs once
        public Task<bool>? lastReplayFinalSaveTask;
        // Null for replays, which play back what was recorded instead, and for training, which is never saved as one
        public readonly ReplayDebugRecorder? replayDebugRecorder;

        // Full, uncapped chat history for the match, used by the chat log menu. Unlike chatFeed, entries here never expire or get removed
        public List<ChatFeedEntry> chatLog = new List<ChatFeedEntry>();
        public readonly ChatFeed chatFeed = new();

        // Basic anti-spam: at most one sent message per second. Real time rather than world frames, so it still expires while the world
        // isn't stepping (debug paused, waiting for players)
        const double ChatCooldownSeconds = 1;
        long? lastChatSentTimestamp;

        public Match(MatchSettings settings, SyncedPlayerData mainPlayer)
        {
            this.settings = settings;
            netcodeSafeRng = new NetcodeSafeRng(settings.rngSeed);
            mainPlayerId = mainPlayer.id;
            players.Add(mainPlayer);
            replayDebugRecorder = this is ReplayMatch || settings.isTraining ? null : new ReplayDebugRecorder();
        }

        // Bots show their skin's name, numbered when several share one, or BotX with skins disabled and in replays, which can't tell offline
        // bots from online ones. Debug runs keep the internal names that debug tools and reports go by. Never saved, always derived
        protected void DeriveBotDisplayNames()
        {
            if (Debug.main != null) return;

            string? monoSkinName = GetMonoSkinName();
            Dictionary<string, int> nameCounts = [];
            for (int i = 0; i < players.Count; i++)
            {
                string baseName = GetBaseDisplayName(players[i], monoSkinName);
                nameCounts[baseName] = nameCounts.GetValueOrDefault(baseName) + 1;
            }

            Dictionary<string, int> nameNumbers = [];
            int botNumber = 0;
            for (int i = 0; i < players.Count; i++)
            {
                SyncedPlayerData player = players[i];
                if (!player.isBot) continue;
                botNumber++;

                if (Options.main.disableSkins || this is ReplayMatch)
                {
                    player.displayNameOverride = "Bot" + botNumber;
                    continue;
                }

                string baseName = GetBaseDisplayName(player, monoSkinName);
                if (nameCounts[baseName] == 1)
                {
                    player.displayNameOverride = baseName;
                    continue;
                }

                int number = nameNumbers.GetValueOrDefault(baseName) + 1;
                nameNumbers[baseName] = number;
                // Intentionally not trimmed, so the numbered name can go past MaxPlayerNameLength
                player.displayNameOverride = baseName + " " + number;
            }
        }

        static string GetBaseDisplayName(SyncedPlayerData player, string? monoSkinName)
        {
            return player.isBot ? Assets.GetSkin(monoSkinName ?? player.skin).shortName : player.name;
        }

        // The lowest id human is the offline player or the online host
        public virtual string? GetMonoSkinName()
        {
            if (!settings.gameModeSettings.monoSkin) return null;
            SyncedPlayerData? host = null;
            foreach (SyncedPlayerData player in players)
            {
                if (!player.isBot && (host == null || player.id < host.id)) host = player;
            }
            return host?.skin;
        }

        public bool IsGladiator() => Assets.maps.TryGetValue(settings.mapName, out MapWorkspace? map) && map.mapModel.gameMode == GameModeType.Gladiator;

        // Training changes the world outside synced inputs, and debug hotkeys do too, so neither would play back the same
        public bool CanSaveReplay() => this is not ReplayMatch && !settings.isTraining && !Debug.ReplaySavingBlockedByDebugHotkeys();

        public void Start()
        {
            startTimestamp = System.Diagnostics.Stopwatch.GetTimestamp();
            // Online matches replace settings with the relay server's start sync, so the seed may differ from the one the match was created with
            netcodeSafeRng = new NetcodeSafeRng(settings.rngSeed);
            OnStart();
            // Cleared now rather than once the world exists, so start/back inputs can't act on this match while it's pending
            Menu.ChangeMenu(null);
        }

        protected virtual void OnStart()
        {
        }

        protected abstract WorldHost CreateWorldHost();

        public virtual void Update()
        {
        }

        // Subclasses call this at the start of Update
        protected void UpdatePendingStart()
        {
            if (worldHost != null || startTimestamp is not long timestamp) return;
            if (pendingWorldHost == null)
            {
                if (System.Diagnostics.Stopwatch.GetElapsedTime(timestamp).TotalSeconds < Math.Min(BlackScreenSecondsBeforeLoading, StartDelaySeconds)) return;
                pendingWorldHost = CreateWorldHost();
                CollectLoadingGarbage();
            }
            // Checked after loading, so loading counts toward the delay
            if (System.Diagnostics.Stopwatch.GetElapsedTime(timestamp).TotalSeconds < StartDelaySeconds) return;
            worldHost = pendingWorldHost;
        }

        // A full compacting collect while the screen is still black from loading, so the previous match's and loading's garbage
        // isn't left for a gen2 collection to hitch on mid-match
        static void CollectLoadingGarbage()
        {
            GCSettings.LargeObjectHeapCompactionMode = GCLargeObjectHeapCompactionMode.CompactOnce;
            GC.Collect(GC.MaxGeneration, GCCollectionMode.Forced, blocking: true, compacting: true);
            GC.WaitForPendingFinalizers();
        }

        public bool IsChatOnCooldown()
        {
            return lastChatSentTimestamp is long timestamp && System.Diagnostics.Stopwatch.GetElapsedTime(timestamp).TotalSeconds < ChatCooldownSeconds;
        }

        // Offline chat only shows locally, so the host's chat mode doesn't apply
        ChatMode chatMode => this is OfflineMatch ? ChatMode.Global : settings.chatMode;

        // The dev console overrides every chat option, including replays and the match's chat mode
        public bool IsChatEnabled()
        {
            return DevConsole.enabled || (this is not ReplayMatch && chatMode != ChatMode.Disabled);
        }

        public bool CanOpenChat(bool teammatesOnly)
        {
            return DevConsole.enabled || (ShowsTextChat() && IsChatAllowed(teammatesOnly));
        }

        // The player's own Online Chat option, which only changes what they see and can send. Offline chat has no one else to hide
        bool ShowsTextChat()
        {
            return this is not OnlineMatch || Options.main.onlineChat == OnlineChatSetting.Enabled;
        }

        public bool ShowsVoiceCommands()
        {
            return this is not OnlineMatch || Options.main.onlineChat != OnlineChatSetting.Disabled;
        }

        // The lobby only has all chat, which team only matches allow there too
        bool IsChatAllowed(bool teammatesOnly)
        {
            if (this is ReplayMatch || chatMode == ChatMode.Disabled) return false;
            if (teammatesOnly) return started && (settings.isTeams || IsPlayerInSpecChat(mainPlayer));
            return chatMode == ChatMode.Global || !started;
        }

        public void SendChatMessage(string message, bool teammatesOnly)
        {
            if (this is ReplayMatch)
            {
                return;
            }

            if (string.IsNullOrEmpty(message))
            {
                return;
            }

            if (IsChatOnCooldown())
            {
                return;
            }

            int sentFrame = GetCurrentReplayFrameNumber();

            // The relay server would drop it anyway, so say why instead of showing a message nobody gets
            if (this is OnlineMatch && mainPlayer.muted)
            {
                AddLocalChatFeedEntry("You were muted by the host.", sentFrame);
                return;
            }

            bool specChat = teammatesOnly && IsPlayerInSpecChat(mainPlayer);
            string chatPrefix = GetChatMessagePrefix(teammatesOnly, specChat);
            // Sent without the name, which receivers add from the sender's player id, so no one can chat as someone else.
            // Always starts with a channel tag, so an all chat message starting with "T-" or "S-" isn't read as one
            string prefixedMessage = (teammatesOnly ? chatPrefix : AllChatTag) + message;
            string localMessage = chatPrefix + mainPlayer.name + ": " + message;

            bool blockedByOptions = !IsChatAllowed(teammatesOnly);

            // With the dev console on, a message the match's chat options don't allow still shows locally, but is never sent to other players
            if (blockedByOptions && !DevConsole.enabled)
            {
                return;
            }

            lastChatSentTimestamp = System.Diagnostics.Stopwatch.GetTimestamp();

            List<byte> recipientPlayerIds = GetChatRecipientPlayerIds(teammatesOnly, specChat);
            AddLocalChatFeedEntry(localMessage, sentFrame);

            if (!blockedByOptions && this is OnlineMatch onlineMatch && recipientPlayerIds.Count > 0)
            {
                var textMessage = new ClientToServerTextMessageUM(mainPlayerId, recipientPlayerIds, prefixedMessage, sentFrame);
                UdpHelper.Send(onlineMatch.matchUdpClient.client, textMessage);
            }
        }

        public void AddChatMessageFromNetwork(ServerToClientTextMessageUM message)
        {
            SyncedPlayerData? sender = players.FirstOrDefault(p => p.id == message.senderPlayerId);
            if (sender == null || !ShowsTextChat()) return;

            string text = message.message;
            if (text.Length < AllChatTag.Length) return;
            string tag = text.Substring(0, AllChatTag.Length);
            if (tag != AllChatTag && tag != "T-" && tag != "S-") return;
            string chatPrefix = tag == AllChatTag ? "" : tag;
            AddLocalChatFeedEntry(chatPrefix + sender.name + ": " + text.Substring(tag.Length), message.sentFrame);
        }

        const string AllChatTag = "A-";

        // Comes from synced inputs, so every client adds it itself, chat disabled or not. Replays already have it in their recorded chat
        public void AddVoiceCommandChatEntry(Character speaker, VoiceCommand command)
        {
            if (this is ReplayMatch || mainPlayer.IsSpectator() || mainPlayer.alliance != speaker.alliance) return;
            AddLocalChatFeedEntry("[V] " + GetChatMessagePrefix(teammatesOnly: true, specChat: false) + speaker.player.displayName + ": " + command.text, GetCurrentReplayFrameNumber());
        }

        // Kill feed events, which the chat log lists too as an exception, though they aren't chat. Only external ones are
        // recorded in replays, since a replay's simulation announces the rest again
        public void AddEventToChatLog(string message, bool isExternal)
        {
            AddToChatLog(new ChatFeedEntry(message, GetCurrentReplayFrameNumber()) { isEvent = true, isExternalEvent = isExternal });
        }

        // Kept in frame order, since a message can arrive over the network after events from later frames. Entries from outside the
        // match (frame -1) just go at the end, and nothing is moved before them
        public void AddToChatLog(ChatFeedEntry entry)
        {
            int index = chatLog.Count;
            if (entry.frameNumber >= 0)
            {
                while (index > 0 && chatLog[index - 1].frameNumber > entry.frameNumber) index--;
            }
            chatLog.Insert(index, entry);
        }

        // A local notice outside the match, like lobby chat
        public void AddLobbyNotice(string message)
        {
            AddLocalChatFeedEntry(message, -1);
        }

        void AddLocalChatFeedEntry(string message, int frameNumber)
        {
            AddToChatLog(new ChatFeedEntry(message, frameNumber));
            chatFeed.Add(new ChatFeedEntry(message, frameNumber));
        }

        public int GetCurrentReplayFrameNumber()
        {
            return worldHost switch
            {
                OfflineWorldHost offlineWorldHost => offlineWorldHost.frameNum,
                OnlineWorldHost onlineWorldHost => onlineWorldHost.inputSyncer.frameNum,
                ReplayWorldHost replayWorldHost => replayWorldHost.frameNum,
                _ => world?.frameNum ?? -1
            };
        }

        List<byte> GetChatRecipientPlayerIds(bool teammatesOnly, bool specChat)
        {
            var recipientPlayerIds = new List<byte>();
            for (int i = 0; i < players.Count; i++)
            {
                SyncedPlayerData player = players[i];
                if (player.id == mainPlayerId || player.isBot || player.disconnected)
                {
                    continue;
                }

                if (!teammatesOnly ||
                    (specChat && IsPlayerInSpecChat(player)) ||
                    (!specChat && player.alliance == mainPlayer.alliance))
                {
                    recipientPlayerIds.Add(player.id);
                }
            }

            return recipientPlayerIds;
        }

        // Connected human teammates of the local player, empty outside of team modes
        public List<byte> GetAllyHumanPlayerIds()
        {
            var allyPlayerIds = new List<byte>();
            if (!settings.isTeams || mainPlayer.IsSpectator()) return allyPlayerIds;

            for (int i = 0; i < players.Count; i++)
            {
                SyncedPlayerData player = players[i];
                if (player.id == mainPlayerId || player.isBot || player.disconnected || player.IsSpectator()) continue;
                if (player.alliance == mainPlayer.alliance) allyPlayerIds.Add(player.id);
            }
            return allyPlayerIds;
        }

        string GetChatMessagePrefix(bool teammatesOnly, bool specChat)
        {
            if (!teammatesOnly)
            {
                return "";
            }

            return specChat ? "S-" : "T-";
        }

        bool IsPlayerInSpecChat(SyncedPlayerData player)
        {
            if (player.IsSpectator())
            {
                return true;
            }

            if (world == null)
            {
                return false;
            }

            if (!settings.isTeams)
            {
                Character? character = GetCharacterByPlayerId(player.id);
                return character != null && !character.IsAlive();
            }

            return !IsAllianceAlive(player.alliance);
        }

        bool IsAllianceAlive(int alliance)
        {
            if (world == null)
            {
                return true;
            }

            for (int i = 0; i < world.characters.Count; i++)
            {
                Character character = world.characters[i];
                if (character.alliance == alliance && character.IsAlive())
                {
                    return true;
                }
            }

            return false;
        }

        public Character? GetCharacterByPlayerId(byte playerId)
        {
            if (world == null)
            {
                return null;
            }

            for (int i = 0; i < world.characters.Count; i++)
            {
                Character character = world.characters[i];
                if (character.playerId == playerId)
                {
                    return character;
                }
            }

            return null;
        }

        public void Render()
        {
            world?.Render();
        }

        // If forceLeaveMessage is set, this means the player was "forced" to leave unexpectedly, and we should show a message to them why
        // If changeMenuAfterLeave is true, this will change the menu automatically after leaving
        public virtual void Leave(string forceLeaveMessage, bool changeMenuAfterLeave)
        {
            // Before anything is torn down, since saving reads the world
            ReplayFiles.AutoSaveLastReplay(this, leaving: true);
            current = null;

            SoundManager.StopAll();
            // Also a world still waiting out the start delay, i.e. a forced leave right after starting
            World? worldToCleanUp = (worldHost ?? pendingWorldHost)?.world;
            worldToCleanUp?.botWorkScheduler.Stop();
            worldToCleanUp?.textureManager?.Cleanup();
            worldToCleanUp?.DisposeTilesetTextures();
            Assets.UnloadMapAssets();

            Logger.Log("Leaving match. Reason: " + forceLeaveMessage);

            if (changeMenuAfterLeave)
            {
                // Stop first so a match track that matches the menu track restarts. Set explicitly since a forced leave shows a message menu first
                MusicManager.main.ChangeMusic("");
                MusicManager.main.PlayMainMenuMusic();
                if (string.IsNullOrEmpty(forceLeaveMessage))
                {
                    Menu.ChangeMenu(new MainMenu());
                }
                else
                {
                    Menu.ChangeMenu(new MessageMenu(new MainMenu(), "ATTENTION", "", forceLeaveMessage));
                }
            }
        }
    }
}
