using System.Diagnostics;
using System.Text;
using Shared;

namespace Royale2D
{
    public partial class Debug
    {
        public QuickStartType quickStartType;
        // Quick started online matches go through the master server at this address, i.e. "localhost", instead of LAN
        public string? quickStartMasterServerHost;

        // Chance (0-1) a sent packet is duplicated; real networks are near 0%, so 0.02+ is an aggressive stress test, not "typical".
        public float simulatedDuplicates;
        // One-way seconds of latency added per send (both sides pay it, so RTT is ~2x this); ~0.01-0.02 = good broadband, ~0.1 = intercontinental, 0.25+ = pathological (satellite/badly congested).
        public float simulatedLatency;
        // Chance (0-1) a sent packet is dropped; ~0.01-0.02 = typical rough connection, 0.05-0.1+ = pathological.
        public float simulatedPacketLoss;

        public int? delayFrames;
        public int? maxDelayFrames;
        public bool frameAdvance;
        public int quickJoinRetrySeconds = 1;
        public int autoStartPlayerCount;
        public bool infiniteTimeouts;
        // Skips direct P2P connections so online matches only use the relay server; not needed when testing locally
        public bool disableDirectConnections;
        bool netcodeStarted;
        public void ApplyNetcodeConfig()
        {
            NetcodeConfig.DefaultCpuCount = cpuCount;
            NetcodeConfig.DefaultIsTeams = isTeams;
            NetcodeConfig.DebugDelayFrames = delayFrames ?? NetcodeConfig.DefaultDelayFrames;
            NetcodeConfig.DebugMaxDelayFrames = maxDelayFrames ?? NetcodeConfig.DefaultMaxDelayFrames;
            NetcodeConfig.DebugTeamSize = teamSize;
            NetcodeConfig.SimulatedMinimumLatency = simulatedLatency;
            NetcodeConfig.SimulatedLoss = simulatedPacketLoss;
            NetcodeConfig.SimulatedDuplicatesChance = simulatedDuplicates;
            NetcodeConfig.DebugInfiniteTimeouts = infiniteTimeouts;
        }

        public void StartNetcodeIfApplicable()
        {
            if (netcodeStarted) return;
            netcodeStarted = true;

            if (quickStartType == QuickStartType.Offline)
            {
                CreateAndStartOfflineMatch();
            }
            else if (quickStartType == QuickStartType.Host)
            {
                QuickCreateServer();
            }
            else if (quickStartType == QuickStartType.Client)
            {
                // Plain Client is used by TestOnline()'s spawned client processes, which start at roughly the same
                // time as the host process - a one-shot QuickJoinServer() can lose that race if the host (which does
                // real setup, e.g. starting the in-proc relay server) isn't ready yet, silently stranding the client
                // at the main menu. QuickJoinMenu retries instead of giving up after one failed attempt.
                Menu.ChangeMenu(new QuickJoinMenu(QuickJoinServerMatch));
            }
            else if (quickStartType == QuickStartType.Replay)
            {
                QuickStartReplay();
            }
            else if (quickStartType == QuickStartType.HostIfDebugging)
            {
                if (Debugger.IsAttached)
                {
                    QuickCreateServer();
                }
                else
                {
                    Menu.ChangeMenu(new QuickJoinMenu(QuickJoinServerMatch));
                }
            }
            else if (quickStartType == QuickStartType.ClientIfDebugging)
            {
                if (Debugger.IsAttached)
                {
                    // In this flow we can just join automatically since host was already expected to have created match with Ctrl+F5
                    QuickJoinServer();
                }
                else
                {
                    QuickCreateServer();
                }
            }
        }

        void QuickCreateServer()
        {
            string mapName = quickStartMapName;
            int? rngSeed = quickStartRngSeed;
            Menu.ChangeMenu(new OnlineMatchConnectMenu(() =>
            {
                MatchSettings settings = new MatchSettings(mapName, Assets.GetDefaultGameModeSettings(mapName, isOnline: true))
                {
                    chatMode = ChatMode.Global
                };
                if (rngSeed != null) settings.rngSeed = rngSeed.Value;
                ApplyForcedViewSettings(settings.gameModeSettings);
                return OnlineMatch.Create(quickStartMasterServerHost == null ? OnlineMatchLocalContext.CreateForLanHost()
                    : OnlineMatchLocalContext.CreateForInternetHost(new InternetServerInfo(quickStartMasterServerHost, quickStartMasterServerHost)), settings);
            }, new MainMenu(), new MainMenu(), "QUICK CREATE"));
        }

        void QuickJoinServer()
        {
            Menu.ChangeMenu(new OnlineMatchConnectMenu(QuickJoinServerMatch, new MainMenu(), new MainMenu(), "QUICK JOIN"));
        }

        OnlineMatch QuickJoinServerMatch()
        {
            if (quickStartMasterServerHost == null) return OnlineMatch.Join(OnlineMatchLocalContext.CreateForLanJoin("localhost"));

            List<OpenMatchInfo> openMatches = MasterServerClient.GetOpenMatches(quickStartMasterServerHost, Options.main.GetRequestTimeoutSeconds());
            if (openMatches.Count == 0) throw new Exception("No open matches found.");
            return OnlineMatch.Join(OnlineMatchLocalContext.CreateForInternetJoin(new InternetServerInfo(quickStartMasterServerHost, quickStartMasterServerHost), openMatches[0].matchId));
        }

        void QuickStartReplay()
        {
            string errorMessage = ReplayFiles.LoadReplayForPlayback(quickStartReplayFileName, out ReplayData? replay, out string loadedFilePath);
            if (errorMessage.IsSet() || replay == null)
            {
                Logger.Log("Failed to quick start replay: " + errorMessage);
                return;
            }

            Logger.Log("Quick starting replay: " + loadedFilePath);
            Match.current = new ReplayMatch(replay);
            Match.current.Start();
        }

        public void DumpAllPlayerInputs(InputSyncer inputSyncer)
        {
            var players = new List<(string name, Dictionary<int, FrameInput> frameToInputs)>();
            players.Add((inputSyncer.localPlayer.name, inputSyncer.localPlayer.frameToInputs));
            foreach (RemotePlayerSyncedInputs remotePlayer in inputSyncer.remotePlayers)
            {
                players.Add((remotePlayer.name, remotePlayer.frameToInputs));
            }
            players.Sort((a, b) => string.CompareOrdinal(a.name, b.name));

            int maxFrame = -1;
            foreach ((string name, Dictionary<int, FrameInput> frameToInputs) in players)
            {
                foreach (int frame in frameToInputs.Keys)
                {
                    maxFrame = Math.Max(maxFrame, frame);
                }
            }

            StringBuilder sb = new StringBuilder();
            for (int frame = 0; frame <= maxFrame; frame++)
            {
                foreach ((string name, Dictionary<int, FrameInput> frameToInputs) in players)
                {
                    if (frameToInputs.TryGetValue(frame, out FrameInput input))
                    {
                        sb.Append($"Frame {frame}, {name}: {input}\n");
                    }
                }
            }

            string filePath = PathConstants.debugFolderPath.AppendFile($"{inputSyncer.localPlayer.name}_inputs.txt").fullPath;
            File.WriteAllText(filePath, sb.ToString());
        }

        public void DumpEnactedInputs(string localPlayerName)
        {
            string filePath = PathConstants.debugFolderPath.AppendFile($"{localPlayerName}_inputs_enacted.txt").fullPath;
            File.WriteAllText(filePath, enactedInputsSb.ToString());
        }
    }
}
