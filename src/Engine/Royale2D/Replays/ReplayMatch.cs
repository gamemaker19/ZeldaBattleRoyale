using Shared;

namespace Royale2D
{
    public class ReplayMatch : Match
    {
        public ReplayData replay;
        public readonly ReplayDebugReader debugReader;
        public bool isAtEnd;
        public bool desyncDetected;

        public ReplayMatch(ReplayData replay) : base(CreateSettings(replay), CreateReplayViewerPlayer(replay))
        {
            this.replay = replay;
            debugReader = new ReplayDebugReader(replay);
            AddReplayPlayers();
            DeriveBotDisplayNames();
        }

        protected override WorldHost CreateWorldHost()
        {
            return new ReplayWorldHost(this);
        }

        public override void Update()
        {
            UpdatePendingStart();
            worldHost?.Update();
        }

        static MatchSettings CreateSettings(ReplayData replay)
        {
            return new MatchSettings(replay.mapName, replay.gameModeSettings)
            {
                rngSeed = replay.rngSeed,
                isTeams = replay.isTeams,
                chatMode = replay.chatMode
            };
        }

        // Replays record the mono skin as every player's skin, and the host may have been an unrecorded spectator
        public override string? GetMonoSkinName() => null;

        static SyncedPlayerData CreateReplayViewerPlayer(ReplayData replay)
        {
            if (!ReplayFiles.TryGetUnusedPlayerId(replay, out byte playerId))
            {
                throw new Exception("Replay has no available player id for the replay viewer.");
            }

            return new SyncedPlayerData("Replay Viewer", playerId, Options.main.skin, false, SyncedPlayerData.SpectatorAlliance);
        }

        void AddReplayPlayers()
        {
            for (int i = 0; i < replay.players.Count; i++)
            {
                ReplayPlayerData replayPlayer = replay.players[i];
                players.Add(new SyncedPlayerData(
                    replayPlayer.name,
                    replayPlayer.id,
                    replayPlayer.skin,
                    replayPlayer.isBot,
                    replayPlayer.alliance)
                {
                    spawnItems = replayPlayer.spawnItems,
                    swapItemsWhenFull = replayPlayer.swapItemsWhenFull
                });
            }
        }
    }

    public class ReplayWorldHost : WorldHost
    {
        public int frameNum;
        const int ReplayDesyncFramePauseLead = 5;
        // Alerts only count down on world steps, so it stays up while paused and clears this long after unpausing
        const int PauseAlertFrames = 3 * 60;
        static readonly int[] PlaybackSpeeds = [1, 2, 4, 8, 16];
        static readonly string[] PlaybackSpeedTexts = ["1x", "2x", "4x", "8x", "16x"];

        ReplayMatch replayMatch;
        Dictionary<int, SyncedInputReader> playerIdToInputsThisFrame = [];
        public readonly int maxRecordedFrameCount;
        int nextChatEntryIndex;
        int playbackSpeedIndex;
        // Separate from the menu pause, so closing the in-game menu doesn't resume a replay the viewer paused
        public bool viewerPaused;
        // Everything replays draw over the game, except the desync warning
        public bool overlayHidden;
        bool wasMenuOpen;

        public string playbackSpeedText => PlaybackSpeedTexts[playbackSpeedIndex];

        public ReplayWorldHost(ReplayMatch match) : base(match)
        {
            replayMatch = match;
            AssertCharactersMatchRecording();
            replayMatch.replay.chatEntries.Sort((a, b) => a.frameNumber.CompareTo(b.frameNumber));
            maxRecordedFrameCount = GetMaxRecordedFrameCount();
        }

        // Recordings only contain the match's characters, so they must map 1:1, in order, onto the replay's characters or it desyncs
        void AssertCharactersMatchRecording()
        {
            List<ReplayPlayerData> recordedPlayers = replayMatch.replay.players;
            bool matches = world.characters.Count == recordedPlayers.Count;
            for (int i = 0; matches && i < recordedPlayers.Count; i++)
            {
                matches = world.characters[i].playerId == recordedPlayers[i].id;
            }

            if (!matches)
            {
                throw new Exception("Replay characters don't match the recorded match's characters.");
            }
        }

        protected override bool menuPausesWorld => true;

        protected override bool IsPaused() => base.IsPaused() || viewerPaused;

        protected override void UpdateHost()
        {
            UpdatePlaybackControls();

            for (int i = 0; i < PlaybackSpeeds[playbackSpeedIndex]; i++)
            {
                if (!TryStep()) return;
            }
        }

        // Item left/right, menu back and menu select tertiary go unused while spectating, unlike the other menu select buttons, which free look uses
        void UpdatePlaybackControls()
        {
            // Menus update first, so the press that backs out of one would also count here
            bool menuJustClosed = wasMenuOpen && Menu.current == null;
            wasMenuOpen = Menu.current != null;
            if (Menu.current != null) return;

            if (!menuJustClosed && world.fullscreenMap?.isOpen != true && Game.input.IsFreshPressed(Control.MenuBack))
            {
                overlayHidden = !overlayHidden;
            }
            if (Game.input.IsPressed(Control.MenuSelectTertiary))
            {
                viewerPaused = !viewerPaused;
            }
            if (Game.input.IsPressed(Control.ItemLeft))
            {
                playbackSpeedIndex = Math.Max(playbackSpeedIndex - 1, 0);
            }
            else if (Game.input.IsPressed(Control.ItemRight))
            {
                playbackSpeedIndex = Math.Min(playbackSpeedIndex + 1, PlaybackSpeeds.Length - 1);
            }
        }

        bool TryStep()
        {
            if (IsPaused()) return false;

            AddChatEntriesThroughFrame(frameNum);

            if (frameNum >= maxRecordedFrameCount)
            {
                replayMatch.isAtEnd = true;
                return false;
            }

            playerIdToInputsThisFrame.Clear();
            for (int i = 0; i < replayMatch.replay.players.Count; i++)
            {
                ReplayPlayerData player = replayMatch.replay.players[i];
                int bits = frameNum < player.frameInputBits.Count ? player.frameInputBits[frameNum] : 0;
                playerIdToInputsThisFrame[player.id] = new SyncedInputReader(new FrameInput(bits));
            }

            world.Update(frameNum, playerIdToInputsThisFrame);
            frameNum++;
            CheckStateHash();
            PauseIfDesyncFrameReached();
            if (frameNum >= maxRecordedFrameCount)
            {
                replayMatch.isAtEnd = true;
            }
            return true;
        }

        void CheckStateHash()
        {
            if (replayMatch.desyncDetected || frameNum % NetcodeConfig.DesyncDetectFrameInterval != 0) return;

            int hashIndex = (frameNum / NetcodeConfig.DesyncDetectFrameInterval) - 1;
            List<string> stateHashes = replayMatch.replay.stateHashes;
            if (hashIndex >= stateHashes.Count) return;

            if (world.GetStateHashDigest() != stateHashes[hashIndex])
            {
                replayMatch.desyncDetected = true;
                Logger.Log($"Replay desync detected at frame {frameNum}.");
            }
        }

        // The desync hash is taken after frameNum increments, so at this point the world matches the state that was hashed
        void PauseIfDesyncFrameReached()
        {
            string unpauseKey = Game.input.GetInputText(Control.MenuSelectTertiary);
            if (Debug.main?.pauseOnReplayDesyncReached == true && frameNum == replayMatch.replay.desyncFrameNum)
            {
                viewerPaused = true;
                Logger.Log($"Replay reached desync frame {frameNum} ({Helpers.FormatFrameTime(frameNum)}), pausing. Press {unpauseKey} to unpause.");
                world.hud.SetAlert1($"Paused at the recorded desync frame {frameNum}. {unpauseKey}: unpause", PauseAlertFrames);
            }

            // Not a desync: the dev picked this frame in AdHocDebugScenarios, i.e. to jump to a moment in the replay
            int debugDesyncFrame = Debug.main?.replayDesyncFrame ?? 0;
            if (debugDesyncFrame != 0 && frameNum == debugDesyncFrame - ReplayDesyncFramePauseLead)
            {
                viewerPaused = true;
                Logger.Log($"Replay paused at {Helpers.FormatFrameTime(frameNum)} (frame {frameNum}), {ReplayDesyncFramePauseLead} frames before Debug.replayDesyncFrame {debugDesyncFrame} " +
                    $"set in AdHocDebugScenarios. This is a debug pause, not a detected desync. Press {unpauseKey} to unpause.");
                world.hud.SetAlert1($"Paused at {Helpers.FormatFrameTime(frameNum)} (replayDesyncFrame, not a desync). {unpauseKey}: unpause", PauseAlertFrames);
            }
        }

        int GetMaxRecordedFrameCount()
        {
            int frameCount = 0;
            for (int i = 0; i < replayMatch.replay.players.Count; i++)
            {
                frameCount = Math.Max(frameCount, replayMatch.replay.players[i].frameInputBits.Count);
            }

            return frameCount;
        }

        void AddChatEntriesThroughFrame(int frameNum)
        {
            while (nextChatEntryIndex < replayMatch.replay.chatEntries.Count)
            {
                ReplayChatEntry chatEntry = replayMatch.replay.chatEntries[nextChatEntryIndex];
                if (chatEntry.frameNumber > frameNum)
                {
                    return;
                }

                nextChatEntryIndex++;
                if (chatEntry.isEvent)
                {
                    world.hud.AddEventEntry(chatEntry.message, isExternal: true);
                    continue;
                }

                var feedEntry = new ChatFeedEntry(chatEntry.message, chatEntry.frameNumber);
                replayMatch.AddToChatLog(feedEntry);
                replayMatch.chatFeed.Add(new ChatFeedEntry(chatEntry.message, chatEntry.frameNumber));
            }
        }
    }
}
