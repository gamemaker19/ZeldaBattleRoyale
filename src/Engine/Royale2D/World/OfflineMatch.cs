namespace Royale2D
{
    public class OfflineMatch : Match
    {
        public const int MaxBotCount = 99;
        public const int MinTeamCount = 2;
        public const int MinOpponentTeamSize = 2;
        public const int MinPlayerTeamSize = 1;
        public const int MaxTeamSize = 4;

        public List<OfflineReplayInputBuffer> replayInputBuffers = [];
        public List<string> replayStateHashes = [];

        readonly NetcodeSafeRng botSkinRng;

        public OfflineMatch(MatchSettings settings, SyncedPlayerData mainPlayer, int teamCount, int opponentTeamSize, int playerTeamSize) : base(settings, mainPlayer)
        {
            botSkinRng = Assets.CreateBotSkinRng(settings.rngSeed);

            // Offline shares saved custom settings with online, where the setting is hidden outside debug builds. Turned off in the match's own
            // settings so its replay, which isn't an offline match, plays back the same
            if (!Debug.IsDebugBuild) settings.gameModeSettings.respawnIfBotsRemain = false;

            if (settings.isTeams)
            {
                opponentTeamSize = Math.Clamp(opponentTeamSize, MinOpponentTeamSize, MaxTeamSize);
                playerTeamSize = Math.Clamp(playerTeamSize, MinPlayerTeamSize, MaxTeamSize);
                if (mainPlayer.IsSpectator())
                {
                    teamCount = Math.Clamp(teamCount, MinTeamCount, Math.Max(MinTeamCount, MaxBotCount / opponentTeamSize));
                    settings.cpuCount = teamCount * opponentTeamSize;
                    settings.botTeamCount = teamCount;
                    settings.botTeamSize = opponentTeamSize;
                    AddBotOnlyTeams(teamCount, opponentTeamSize);
                }
                else
                {
                    teamCount = ClampTeamCount(teamCount, opponentTeamSize, playerTeamSize);
                    settings.cpuCount = GetTeamBotCount(teamCount, opponentTeamSize, playerTeamSize);
                    settings.botTeamCount = teamCount - 1;
                    settings.botTeamSize = opponentTeamSize;
                    AddTeamBots(teamCount, playerTeamSize, opponentTeamSize);
                }
            }
            else
            {
                settings.cpuCount = Math.Clamp(settings.cpuCount, 0, MaxBotCount);
                settings.botTeamCount = 0;
                AddSoloBots(settings.cpuCount);
            }

            DeriveBotDisplayNames();
        }

        public static int ClampTeamCount(int teamCount, int opponentTeamSize, int playerTeamSize)
        {
            return Math.Clamp(teamCount, MinTeamCount, GetMaxTeamCount(opponentTeamSize, playerTeamSize));
        }

        public static int GetMaxTeamCount(int opponentTeamSize, int playerTeamSize)
        {
            opponentTeamSize = Math.Clamp(opponentTeamSize, MinOpponentTeamSize, MaxTeamSize);
            playerTeamSize = Math.Clamp(playerTeamSize, MinPlayerTeamSize, MaxTeamSize);
            return Math.Max(MinTeamCount, ((MaxBotCount - (playerTeamSize - 1)) / opponentTeamSize) + 1);
        }

        public static int GetTeamBotCount(int teamCount, int opponentTeamSize, int playerTeamSize)
        {
            opponentTeamSize = Math.Clamp(opponentTeamSize, MinOpponentTeamSize, MaxTeamSize);
            playerTeamSize = Math.Clamp(playerTeamSize, MinPlayerTeamSize, MaxTeamSize);
            teamCount = ClampTeamCount(teamCount, opponentTeamSize, playerTeamSize);
            return (playerTeamSize - 1) + ((teamCount - 1) * opponentTeamSize);
        }

        void AddTeamBots(int teamCount, int playerTeamSize, int opponentTeamSize)
        {
            byte id = 1;
            for (int i = 1; i < playerTeamSize; i++)
            {
                AddBot(id, alliance: 0);
                id++;
            }

            for (int alliance = 1; alliance < teamCount; alliance++)
            {
                for (int i = 0; i < opponentTeamSize; i++)
                {
                    AddBot(id, alliance);
                    id++;
                }
            }
        }

        void AddBotOnlyTeams(int teamCount, int teamSize)
        {
            byte id = 1;
            for (int alliance = 0; alliance < teamCount; alliance++)
            {
                for (int i = 0; i < teamSize; i++)
                {
                    AddBot(id, alliance);
                    id++;
                }
            }
        }

        void AddSoloBots(int count)
        {
            for (int i = 0; i < count; i++)
            {
                byte id = (byte)(i + 1);
                AddBot(id, alliance: id);
            }
        }

        void AddBot(byte id, int alliance)
        {
            players.Add(new SyncedPlayerData("CPU " + id, id)
            {
                isBot = true,
                alliance = alliance,
                skin = Assets.GetRandomBotSkinName(botSkinRng, IsGladiator())
            });
        }

        public static Match Create(MatchSettings settings)
        {
            return Create(settings, MinTeamCount, MinOpponentTeamSize, MinOpponentTeamSize, false);
        }

        public static Match Create(MatchSettings settings, int teamCount, int opponentTeamSize, int playerTeamSize)
        {
            return Create(settings, teamCount, opponentTeamSize, playerTeamSize, false);
        }

        public static Match Create(MatchSettings settings, int teamCount, int opponentTeamSize, int playerTeamSize, bool isSpectator)
        {
            var mainPlayer = new SyncedPlayerData(
                Options.main.playerName,
                0,
                Options.main.skin,
                false,
                isSpectator ? SyncedPlayerData.SpectatorAlliance : 0)
            {
                swapItemsWhenFull = Options.main.swapItemsWhenFull
            };
            return new OfflineMatch(settings, mainPlayer, teamCount, opponentTeamSize, playerTeamSize);
        }

        protected override void OnStart()
        {
            InitReplayInputBuffers();
        }

        protected override WorldHost CreateWorldHost()
        {
            return new OfflineWorldHost(this);
        }

        public override void Update()
        {
            UpdatePendingStart();
            worldHost?.Update();
        }

        // Empty in training, so nothing is recorded
        public void RecordReplayInputs(Dictionary<int, SyncedInputReader> playerInputs)
        {
            for (int i = 0; i < replayInputBuffers.Count; i++)
            {
                OfflineReplayInputBuffer inputBuffer = replayInputBuffers[i];
                int bits = playerInputs.TryGetValue(inputBuffer.playerId, out SyncedInputReader input)
                    ? input.current.bits
                    : 0;
                inputBuffer.Add(bits);
            }
        }

        public OfflineReplayInputBuffer? GetReplayInputBuffer(byte playerId)
        {
            for (int i = 0; i < replayInputBuffers.Count; i++)
            {
                OfflineReplayInputBuffer inputBuffer = replayInputBuffers[i];
                if (inputBuffer.playerId == playerId)
                {
                    return inputBuffer;
                }
            }

            return null;
        }

        void InitReplayInputBuffers()
        {
            replayInputBuffers.Clear();
            replayStateHashes.Clear();
            if (settings.isTraining) return;
            for (int i = 0; i < players.Count; i++)
            {
                SyncedPlayerData player = players[i];
                if (!player.IsSpectator())
                {
                    replayInputBuffers.Add(new OfflineReplayInputBuffer(player.id));
                }
            }
        }
    }

    // Fixed size chunks instead of one growing list, so recording never copies earlier frames or puts them on the large object heap
    public class OfflineReplayInputBuffer
    {
        // 16 KB per chunk, under the 85 KB large object heap threshold
        const int ChunkFrames = 4096;

        public byte playerId;
        readonly List<int[]> chunks = [];
        int frameCount;

        public OfflineReplayInputBuffer(byte playerId)
        {
            this.playerId = playerId;
        }

        public void Add(int bits)
        {
            int indexInChunk = frameCount % ChunkFrames;
            if (indexInChunk == 0)
            {
                chunks.Add(new int[ChunkFrames]);
            }
            chunks[^1][indexInChunk] = bits;
            frameCount++;
        }

        public void CopyTo(List<int> output)
        {
            output.EnsureCapacity(output.Count + frameCount);
            for (int i = 0; i < chunks.Count; i++)
            {
                int length = Math.Min(ChunkFrames, frameCount - i * ChunkFrames);
                output.AddRange(chunks[i].AsSpan(0, length));
            }
        }
    }
}
