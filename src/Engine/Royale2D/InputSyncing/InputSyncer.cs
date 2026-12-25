using Shared;

namespace Royale2D
{
    public class InputSyncer
    {
        public LocalPlayerSyncedInputs localPlayer;
        public List<RemotePlayerSyncedInputs> remotePlayers;
        public OnlineWorldHost onlineWorldHost;
        public OnlineMatch onlineMatch => onlineWorldHost.onlineMatch;

        public int frameNum;
        public int lastCompleteFrame;
        public int consecutiveWaitingForPlayersUpdates;

        public int delayFrames;
        public readonly int maxDelayFrames;
        public int frameNumPlusDelay => frameNum + delayFrames;
        readonly Dictionary<int, SyncedInputReader> playerIdToInputsThisFrame = new();
        readonly List<SyncedPlayerData> botPlayers = new();

        // Time sync: a client running ahead of a peer skips a step now and then so neither keeps stalling on the other.
        // The skip interval is longer than the averaging window so a skip shows up in the averages before the next one is considered
        public const int TimeSyncWindowTicks = 30;
        const int TimeSyncMinSkipIntervalTicks = 45;
        const float TimeSyncSkipAdvantage = 1;
        int ticksSinceTimeSyncSkip;

        // Diagnostics only
        public int stallsLastSecond;
        public int timeSyncSkipsLastSecond;
        public int totalTimeSyncSkips;
        int statWindowTicks;
        int stallsThisWindow;
        int timeSyncSkipsThisWindow;
        const int MaxDesyncStateSamples = 30;

        public int sentBytes;
        public int receivedBytes;
        readonly List<DesyncStateSample> desyncStateSamples = new();
        bool desyncStateHashDumpWritten;

        public InputSyncer(
            SyncedPlayerData localPlayer,
            List<SyncedPlayerData> remotePlayers,
            OnlineWorldHost onlineWorldHost,
            int initialDelayFrames,
            int maxDelayFrames)
        {
            this.localPlayer = new LocalPlayerSyncedInputs(localPlayer);
            this.remotePlayers = remotePlayers.Select(rp => new RemotePlayerSyncedInputs(rp)).ToList();
            this.onlineWorldHost = onlineWorldHost;
            this.delayFrames = initialDelayFrames;
            this.maxDelayFrames = maxDelayFrames;

            // Spectators' inputs don't affect the match so they aren't waited on, unless they're the bot input owner whose inputs carry the bots'
            foreach (RemotePlayerSyncedInputs remotePlayer in this.remotePlayers)
            {
                if (remotePlayer.playerData.IsSpectator() && remotePlayer.id != onlineWorldHost.onlineMatch.botInputOwnerPlayerId)
                {
                    remotePlayer.noMoreInputs = true;
                }
            }

            for (int i = 0; i < onlineWorldHost.onlineMatch.players.Count; i++)
            {
                SyncedPlayerData player = onlineWorldHost.onlineMatch.players[i];
                if (player.isBot)
                {
                    botPlayers.Add(player);
                }
            }
        }

        public HashSet<int> desyncDetectFramesUsed = new();
        public List<string> replayStateHashes = [];
        // Null playerInputs means paused: no new local inputs are produced, so every client simulates up to the same last frame anyone captured and stops there
        public void Update(Dictionary<int, SyncedInputReader>? playerInputs)
        {
            if (onlineMatch.disconnected)
            {
                return; // Client at this point is toast.
            }

            if (playerInputs != null)
            {
                localPlayer.CaptureFrameInputIfNotSet(frameNumPlusDelay, GetLocalFrameInput(playerInputs));

                // This for block serves 3 purposes: it initializes initial empty frame inputs on frame 0, fills in empty frame inputs if frame delay increased dynamically,
                // and fills the gap left past the last captured frame after unpausing. Fills carry the currently held buttons so holds aren't broken
                int heldBits = SyncedInputReader.GetHeldBits(localPlayer.frameToInputs[frameNumPlusDelay].bits);
                for (int i = frameNumPlusDelay - 1; i >= frameNumPlusDelay - 1 - maxDelayFrames; i--)
                {
                    if (i >= 0 && !localPlayer.frameToInputs.ContainsKey(i))
                    {
                        localPlayer.frameToInputs[i] = new FrameInput(heldBits);
                    }
                }
            }

            bool matchIsOver = IsMatchOver();
            relayedPlayers.Clear();
            foreach (RemotePlayerSyncedInputs remotePlayer in remotePlayers)
            {
                if (!remotePlayer.disconnected)
                {
                    onlineMatch.GetInputRoutes(remotePlayer.id, out bool direct, out bool viaRelay);
                    if (direct) SendInputs(remotePlayer, true);
                    if (viaRelay) relayedPlayers.Add(remotePlayer);
                }
                else if (!matchIsOver)
                {
                    UpdateDisconnectData(remotePlayer);
                }
            }
            SendRelayedInputs();

            bool waitingForPlayers = IsWaitingForPlayers(matchIsOver);
            // Every client waits while paused. Not counting it keeps the waiting text from flashing right after unpausing
            consecutiveWaitingForPlayersUpdates = waitingForPlayers && playerInputs != null ? consecutiveWaitingForPlayersUpdates + 1 : 0;

            bool timeSyncSkip = false;
            if (playerInputs != null)
            {
                SampleTimeSync();
                timeSyncSkip = !waitingForPlayers && !matchIsOver && ShouldTimeSyncSkip();
                UpdateStats(waitingForPlayers, timeSyncSkip);
            }

            // Local inputs only run out while paused, when this client captured the fewest frames before pausing
            if (!waitingForPlayers && !timeSyncSkip && localPlayer.frameToInputs.ContainsKey(frameNum))
            {
                StepFrame(matchIsOver);
                if (playerInputs != null) CatchUpIfNotWaitedOn(matchIsOver);
            }
        }

        // Once no peer waits on this client (dead or spectating), nothing keeps it in lockstep, so any frame rate shortfall becomes permanent lag
        // behind the peers it still waits on. Extra steps per tick win that back. Local inputs no longer matter, so missing ones are filled blank
        const int CatchUpStartSlackFrames = 2;
        const int MaxCatchUpExtraSteps = 2;
        void CatchUpIfNotWaitedOn(bool matchIsOver)
        {
            if (onlineMatch.botInputOwnerPlayerId == localPlayer.id) return;
            Character? mainChar = onlineWorldHost.world.mainCharacter;
            if (mainChar != null && !mainChar.NoMoreInputs()) return;

            for (int i = 0; i < MaxCatchUpExtraSteps; i++)
            {
                int? framesBehind = GetFramesBehindWaitedOnPeers();
                if (framesBehind == null || framesBehind.Value <= delayFrames + CatchUpStartSlackFrames) return;
                if (IsWaitingForPlayers(matchIsOver)) return;

                if (!localPlayer.frameToInputs.ContainsKey(frameNum))
                {
                    localPlayer.frameToInputs[frameNum] = new FrameInput(0);
                }
                StepFrame(matchIsOver);
            }
        }

        int? GetFramesBehindWaitedOnPeers()
        {
            int? minLastCompleteFrame = null;
            foreach (RemotePlayerSyncedInputs remotePlayer in remotePlayers)
            {
                if (!IsTimeSyncedWith(remotePlayer)) continue;
                int lastCompleteFrame = remotePlayer.GetLastCompleteFrame();
                if (minLastCompleteFrame == null || lastCompleteFrame < minLastCompleteFrame.Value) minLastCompleteFrame = lastCompleteFrame;
            }
            return minLastCompleteFrame - frameNum;
        }

        void StepFrame(bool matchIsOver)
        {
            playerIdToInputsThisFrame.Clear();
            playerIdToInputsThisFrame[localPlayer.id] = localPlayer.GetSyncedInputReader(frameNum);

            foreach (RemotePlayerSyncedInputs remotePlayer in remotePlayers)
            {
                playerIdToInputsThisFrame[remotePlayer.id] = new SyncedInputReader(GetRemoteFrameInput(remotePlayer, matchIsOver));
            }

            AddSyncedBotInputs(GetBotInputOwnerFrameInput(frameNum, matchIsOver));

            onlineWorldHost.world.Update(frameNum, playerIdToInputsThisFrame);

            frameNum++;

            if (frameNum % NetcodeConfig.DesyncDetectFrameInterval == 0 && !desyncDetectFramesUsed.Contains(frameNum))
            {
                desyncDetectFramesUsed.Add(frameNum);
                string stateHash = onlineWorldHost.world.GetStateHash();
                string hash = World.HashStateString(stateHash);
#if DEBUG
                AddDesyncStateSample(frameNum, hash, stateHash);
#endif
                replayStateHashes.Add(hash);
                ClientToServerDesyncDetectUM desyncDetectUM = new ClientToServerDesyncDetectUM(frameNum, hash);
                UdpHelper.Send(onlineMatch.matchUdpClient.client, desyncDetectUM);
            }
        }

        bool IsTimeSyncedWith(RemotePlayerSyncedInputs remotePlayer)
        {
            return !remotePlayer.disconnected && !remotePlayer.noMoreInputs;
        }

        int GetTimeSyncSlack(RemotePlayerSyncedInputs remotePlayer)
        {
            return remotePlayer.GetLastCompleteFrame() - frameNum + delayFrames;
        }

        void SampleTimeSync()
        {
            foreach (RemotePlayerSyncedInputs remotePlayer in remotePlayers)
            {
                if (!IsTimeSyncedWith(remotePlayer) || !remotePlayer.receivedTimeSyncSlack) continue;
                remotePlayer.mySlack = remotePlayer.GetLastCompleteFrame() - frameNum;
                remotePlayer.myTimeSyncSlackAverage.Add(GetTimeSyncSlack(remotePlayer));
                remotePlayer.theirTimeSyncSlackAverage.Add(remotePlayer.theirTimeSyncSlack);
            }
        }

        // Skips stepping this tick if this client is running ahead of its slowest peer, which gives that peer's inputs time to arrive
        bool ShouldTimeSyncSkip()
        {
            ticksSinceTimeSyncSkip++;
            if (ticksSinceTimeSyncSkip < TimeSyncMinSkipIntervalTicks) return false;

            foreach (RemotePlayerSyncedInputs remotePlayer in remotePlayers)
            {
                if (!IsTimeSyncedWith(remotePlayer) || !remotePlayer.theirTimeSyncSlackAverage.isFull) continue;
                if (remotePlayer.timeSyncAdvantage >= TimeSyncSkipAdvantage)
                {
                    ticksSinceTimeSyncSkip = 0;
                    return true;
                }
            }
            return false;
        }

        void UpdateStats(bool waitingForPlayers, bool timeSyncSkip)
        {
            if (waitingForPlayers) stallsThisWindow++;
            if (timeSyncSkip)
            {
                timeSyncSkipsThisWindow++;
                totalTimeSyncSkips++;
            }

            statWindowTicks++;
            if (statWindowTicks >= 60)
            {
                stallsLastSecond = stallsThisWindow;
                timeSyncSkipsLastSecond = timeSyncSkipsThisWindow;
                statWindowTicks = 0;
                stallsThisWindow = 0;
                timeSyncSkipsThisWindow = 0;
            }
        }

        public void WriteDesyncStateHashDumpOnce(int desyncFrameNum)
        {
            if (desyncStateHashDumpWritten)
            {
                return;
            }

            desyncStateHashDumpWritten = true;
            DesyncStateSample? sample = GetDesyncStateSample(desyncFrameNum);
            string filePath = PathConstants.debugFolderPath.AppendFile($"player{localPlayer.id}_desync_state_hash.txt").fullPath;
            System.Text.StringBuilder sb = new System.Text.StringBuilder();
            sb.Append("Player Id: ").Append(localPlayer.id).Append('\n');
            sb.Append("Relay Detected Frame: ").Append(desyncFrameNum).Append('\n');
            if (sample == null)
            {
                sb.Append("Missing local sample for frame ").Append(desyncFrameNum).Append('\n');
            }
            else
            {
                sb.Append("State Hash: ").Append(sample.gameStateHash).Append('\n');
                sb.Append('\n');
                sb.Append("State:\n");
                sb.Append(sample.stateHash);
            }

            File.WriteAllText(filePath, sb.ToString());
            desyncStateSamples.Clear();
        }

        void AddDesyncStateSample(int frameNum, string gameStateHash, string stateHash)
        {
            desyncStateSamples.Add(new DesyncStateSample(frameNum, gameStateHash, stateHash));
            if (desyncStateSamples.Count > MaxDesyncStateSamples)
            {
                desyncStateSamples.RemoveAt(0);
            }
        }

        DesyncStateSample? GetDesyncStateSample(int frameNum)
        {
            for (int i = 0; i < desyncStateSamples.Count; i++)
            {
                DesyncStateSample sample = desyncStateSamples[i];
                if (sample.frameNum == frameNum)
                {
                    return sample;
                }
            }

            return null;
        }

        FrameInput GetLocalFrameInput(Dictionary<int, SyncedInputReader> playerInputs)
        {
            FrameInput frameInput = playerInputs[localPlayer.id].current;
            if (onlineMatch.botInputOwnerPlayerId != localPlayer.id || botPlayers.Count == 0)
            {
                return frameInput;
            }

            var hostBotInputs = new List<uint>(botPlayers.Count);
            for (int i = 0; i < botPlayers.Count; i++)
            {
                if (playerInputs.TryGetValue(botPlayers[i].id, out SyncedInputReader input))
                {
                    hostBotInputs.Add(unchecked((uint)input.current.bits));
                }
                else
                {
                    hostBotInputs.Add(0);
                }
            }

            frameInput.hostBotInputs = hostBotInputs;
            return frameInput;
        }

        // Inputs this client already captured for frameNum, for a player whose inputs it sends: itself, or a bot if it's the bot input owner
        public bool TryGetCapturedInput(byte playerId, int frameNum, out FrameInput frameInput)
        {
            frameInput = default;
            if (!localPlayer.frameToInputs.TryGetValue(frameNum, out FrameInput localFrameInput)) return false;
            if (playerId == localPlayer.id)
            {
                frameInput = localFrameInput;
                return true;
            }

            if (onlineMatch.botInputOwnerPlayerId != localPlayer.id || localFrameInput.hostBotInputs == null) return false;
            for (int i = 0; i < botPlayers.Count && i < localFrameInput.hostBotInputs.Count; i++)
            {
                if (botPlayers[i].id == playerId)
                {
                    frameInput = new FrameInput(localFrameInput.GetHostBotBits(i));
                    return true;
                }
            }
            return false;
        }

        FrameInput? GetBotInputOwnerFrameInput(int frameNum, bool matchIsOver)
        {
            if (onlineMatch.botInputOwnerPlayerId == null)
            {
                return null;
            }

            byte botInputOwnerPlayerId = onlineMatch.botInputOwnerPlayerId.Value;
            if (localPlayer.id == botInputOwnerPlayerId)
            {
                return localPlayer.frameToInputs[frameNum];
            }

            RemotePlayerSyncedInputs? botInputOwner = GetRemotePlayerByIdOrNull(botInputOwnerPlayerId);
            return botInputOwner == null ? null : GetRemoteFrameInput(botInputOwner, matchIsOver);
        }

        void AddSyncedBotInputs(FrameInput? botInputOwnerFrameInput)
        {
            for (int i = 0; i < botPlayers.Count; i++)
            {
                FrameInput botInput = botInputOwnerFrameInput?.hostBotInputs != null && i < botInputOwnerFrameInput.Value.hostBotInputs.Count
                    ? new FrameInput(botInputOwnerFrameInput.Value.GetHostBotBits(i))
                    : new FrameInput(0);
                playerIdToInputsThisFrame[botPlayers[i].id] = new SyncedInputReader(botInput);
            }
        }

        // Sends otherPlayer its own messages, direct or via the relay server
        void SendInputs(RemotePlayerSyncedInputs otherPlayer, bool direct)
        {
            sendRecipients.Clear();
            AddSendRecipient(otherPlayer);
            sendDirect = direct;
            SendInputMessagesSplitBySize(otherPlayer.lastFrameOfMineTheyAcked + 1);
        }

        // The players this tick's inputs go to via the relay server. They share one message, which the relay copies to each, instead of the
        // sender uploading every frame once per player. It starts at the earliest frame any of them still needs, so a player far behind
        // the rest (i.e. lagging or losing packets) gets their own message instead of making everyone's bigger
        readonly List<RemotePlayerSyncedInputs> relayedPlayers = new();
        readonly List<int> relayedStartFrames = new();
        const int RelayedOwnMessageFramesBehind = 8;

        void SendRelayedInputs()
        {
            if (relayedPlayers.Count == 0) return;

            relayedStartFrames.Clear();
            foreach (RemotePlayerSyncedInputs relayedPlayer in relayedPlayers)
            {
                relayedStartFrames.Add(relayedPlayer.lastFrameOfMineTheyAcked + 1);
            }
            relayedStartFrames.Sort();
            int ownMessageStartFrame = relayedStartFrames[relayedStartFrames.Count / 2] - RelayedOwnMessageFramesBehind;

            foreach (RemotePlayerSyncedInputs relayedPlayer in relayedPlayers)
            {
                if (relayedPlayer.lastFrameOfMineTheyAcked + 1 <= ownMessageStartFrame) SendInputs(relayedPlayer, false);
            }

            sendRecipients.Clear();
            int startFrame = int.MaxValue;
            foreach (RemotePlayerSyncedInputs relayedPlayer in relayedPlayers)
            {
                int playerStartFrame = relayedPlayer.lastFrameOfMineTheyAcked + 1;
                if (playerStartFrame <= ownMessageStartFrame) continue;
                AddSendRecipient(relayedPlayer);
                startFrame = Math.Min(startFrame, playerStartFrame);
            }
            sendDirect = false;
            SendInputMessagesSplitBySize(startFrame);
        }

        // Who the messages being built are for, set right before building them
        readonly PeerInputRecipients sendRecipients = new();
        bool sendDirect;

        void AddSendRecipient(RemotePlayerSyncedInputs otherPlayer)
        {
            // Even if there are no new frames to send, we still need to send to ensure we get the ack
            sendRecipients.Add(otherPlayer.id, otherPlayer.GetLastCompleteFrame(), (sbyte)Math.Clamp(GetTimeSyncSlack(otherPlayer), sbyte.MinValue, sbyte.MaxValue));
        }

        // Reused across calls to avoid a per-frame, per-remote-player list allocation for the common case where
        // all the frames to send fit in a single chunk (i.e. no MTU-driven splitting is needed)
        readonly NoAllocList<FrameInput> sendChunk = new();

        // Frames from startFrame on are always contiguous in localPlayer.frameToInputs (inputs are captured
        // frame-by-frame with no gaps), so they can be sent as a single ordered run instead of a keyed map
        void SendInputMessagesSplitBySize(int startFrame)
        {
            int endFrame = frameNum + delayFrames;
            // While paused nothing new is captured, so frameNum can catch up and pass the last captured frame
            while (endFrame >= startFrame && !localPlayer.frameToInputs.ContainsKey(endFrame))
            {
                endFrame--;
            }

            using var sendChunkContext = sendChunk.Use();
            List<FrameInput> sendChunkResults = sendChunkContext.list;
            if (endFrame < startFrame)
            {
                sendChunkResults.Clear();
                SendPeerInputChunkWithRealSizeFallback(startFrame, sendChunkResults);
                return;
            }

            sendChunkResults.Clear();
            int chunkStartFrame = startFrame;
            int baseByteSize = PeerToPeerInputUM.GetEstimatedBaseByteSize(sendRecipients.count);
            int estimatedChunkByteSize = baseByteSize;
            for (int frame = startFrame; frame <= endFrame; frame++)
            {
                FrameInput frameInput = localPlayer.frameToInputs[frame];
                // A chunk's first frame sends every bot input, and later ones only the bots whose input changed
                int entryByteSize = PeerToPeerInputUM.GetEstimatedFirstFrameByteSize(frameInput);
                bool canFollow = false;
                if (sendChunkResults.Count > 0)
                {
                    FrameInput prev = sendChunkResults[sendChunkResults.Count - 1];
                    canFollow = PeerToPeerInputUM.CanFollowInSameMessage(prev, frameInput);
                    if (canFollow) entryByteSize = PeerToPeerInputUM.GetEstimatedFollowingFrameByteSize(prev, frameInput);
                }
                if (sendChunkResults.Count > 0 && (!canFollow || estimatedChunkByteSize + entryByteSize > NetcodeConfig.PeerInputChunkTargetBytes))
                {
                    //Logger.Log("Chunking peer input message.");
                    SendPeerInputChunkWithRealSizeFallback(chunkStartFrame, sendChunkResults);
                    sendChunkResults.Clear();
                    chunkStartFrame = frame;
                    estimatedChunkByteSize = baseByteSize;
                    entryByteSize = PeerToPeerInputUM.GetEstimatedFirstFrameByteSize(frameInput);
                }

                sendChunkResults.Add(frameInput);
                estimatedChunkByteSize += entryByteSize;
            }

            if (sendChunkResults.Count > 0)
            {
                SendPeerInputChunkWithRealSizeFallback(chunkStartFrame, sendChunkResults);
            }
        }

        // frameInputChunk is serialized synchronously below (its bytes are copied into payloadBytes before this
        // returns), so it's safe for the caller to reuse/clear the same list right after this call returns
        void SendPeerInputChunkWithRealSizeFallback(int startFrame, List<FrameInput> frameInputChunk)
        {
            PeerToPeerInputUM sendInputMessage = new PeerToPeerInputUM(startFrame, frameInputChunk, wireFrameBits, wireBotInputChanges,
                localPlayer.id, sendRecipients);
            byte[] payloadBytes = UdpHelper.SerializePayload(sendInputMessage);
#if DEBUG
            AssertDecodesToSameInputs(payloadBytes, frameInputChunk);
#endif
            int packetByteSize = UdpHelper.GetPacketByteSize(sendInputMessage, payloadBytes);
            if (packetByteSize <= NetcodeConfig.MaxUdpPacketBytes)
            {
                sentBytes += sendInputMessage.GetEstimatedByteSize();
                onlineMatch.SendInputMessage(sendInputMessage, payloadBytes, sendDirect);
                return;
            }

            if (frameInputChunk.Count <= 1)
            {
                Logger.LogRelease($"Warning: single {nameof(FrameInput)} in {nameof(PeerToPeerInputUM)} is {packetByteSize} bytes, over MTU {NetcodeConfig.MaxUdpPacketBytes} bytes. Skipping it because frame-level splitting cannot split one frame input.");
                return;
            }

            SplitPeerInputChunkAndRetry(startFrame, frameInputChunk);
        }

        // Reused for every message's wire form. Safe since each message is serialized before the next one is encoded
        readonly List<uint> wireFrameBits = new();
        readonly List<uint> wireBotInputChanges = new();

#if DEBUG
        // A bot input encoding bug would desync bots, so debug builds decode every message they send and compare it to what was encoded
        static void AssertDecodesToSameInputs(byte[] payloadBytes, List<FrameInput> frameInputs)
        {
            PeerToPeerInputUM decoded = NetcodeSerialization.Deserialize<PeerToPeerInputUM>(payloadBytes);
            decoded.Decode();
            int decodedCount = decoded.frameCount;
            if (decodedCount != frameInputs.Count)
            {
                throw new InvalidOperationException($"Input message decoded to {decodedCount} frames, encoded {frameInputs.Count}");
            }
            for (int i = 0; i < decodedCount; i++)
            {
                FrameInput original = frameInputs[i];
                FrameInput result = decoded.GetFrameInput(i);
                bool botInputsMatch = (original.hostBotInputs?.Count ?? 0) == 0
                    ? (result.hostBotInputs?.Count ?? 0) == 0
                    : result.hostBotInputs != null && result.hostBotInputs.SequenceEqual(original.hostBotInputs!);
                if (original.bits != result.bits || !botInputsMatch)
                {
                    throw new InvalidOperationException($"Input message frame {i} decoded to {result}, encoded {original}");
                }
            }
        }
#endif

        // This is a rare, MTU-overflow-driven fallback, so allocating fresh sub-lists here (rather than reusing
        // sendChunkBuffer) is fine
        void SplitPeerInputChunkAndRetry(int startFrame, List<FrameInput> frameInputChunk)
        {
            int splitCount = frameInputChunk.Count / 2;
            List<FrameInput> firstChunk = frameInputChunk.GetRange(0, splitCount);
            List<FrameInput> secondChunk = frameInputChunk.GetRange(splitCount, frameInputChunk.Count - splitCount);

            SendPeerInputChunkWithRealSizeFallback(startFrame, firstChunk);
            SendPeerInputChunkWithRealSizeFallback(startFrame + splitCount, secondChunk);
        }

        // A message relayed to several players can start at frames this client already has, which just get the same inputs again
        public void OnReceiveInputMessage(PeerToPeerInputUM message)
        {
            if (Debug.main?.dropReceivedInputs == true) return;
            receivedBytes += message.GetEstimatedByteSize();
            int recipientIndex = message.recipients.ids.IndexOf(localPlayer.id);
            if (recipientIndex < 0) return;

            RemotePlayerSyncedInputs? otherPlayer = GetRemotePlayerByIdOrNull(message.senderId);
            if (otherPlayer != null && !otherPlayer.disconnected)
            {
                otherPlayer.theirTimeSyncSlack = message.recipients.timeSyncSlacks[recipientIndex];
                otherPlayer.receivedTimeSyncSlack = true;
                for (int i = 0; i < message.frameCount; i++)
                {
                    otherPlayer.frameToInputs[message.startFrame + i] = message.GetFrameInput(i);
                }
                // A modified client could ack a frame that was never sent, which would crash the next send
                int ackedFrame = message.recipients.lastAckedFrames[recipientIndex];
                if (localPlayer.frameToInputs.ContainsKey(ackedFrame))
                {
                    otherPlayer.lastFrameOfMineTheyAcked = Math.Max(otherPlayer.lastFrameOfMineTheyAcked, ackedFrame);
                }
            }
        }

        // This client lagged so far behind that it never got some of a disconnected player's inputs, and no one can resend them, so it can't
        // continue the match. Only happens to a dead player or spectator, since everyone else is waited on
        public bool missedFinalFrames;

        // When a player disconnects, we need consensus across all peers on what their final inputs were before their disconnect to avoid desyncs
        // Some peers may have gotten more of the final inputs of the DC'ing player than others. We need the server to synthesize all such inputs
        // from all remaining peers and sync them back to the rest of the remaining peers
        public void UpdateDisconnectData(RemotePlayerSyncedInputs disconnectedPlayer)
        {
            if (IsMatchOver())
            {
                return;
            }

            if (disconnectedPlayer.disconnectData.finalFrameInputs == null)
            {
                int lastCompletedFrameISaw = disconnectedPlayer.GetLastCompleteFrame();
                var lastCompletedFramesISaw = new Dictionary<int, FrameInput>();

                // Should never be behind more than the number of delay frames - 1, even with respect to a DC'ing player.
                // The extra - 2 is just safety to account for potential off-by-one errors, and maxDelayFrames covers us for dynamic delay frames
                int firstFrame = Math.Max(frameNum - maxDelayFrames - 3, 0);
                // A dead player or spectator can lag further behind, and the relay server would throw out a report that long. The newest frames
                // are the ones that matter, since they decide the last final frame
                firstFrame = Math.Max(firstFrame, lastCompletedFrameISaw - onlineMatch.settings.GetMaxDisconnectFrameCount() + 1);
                for (int i = firstFrame; i <= lastCompletedFrameISaw; i++)
                {
                    lastCompletedFramesISaw[i] = disconnectedPlayer.frameToInputs[i];
                }

                SendDisconnectFramesSplitBySize(disconnectedPlayer.id, lastCompletedFramesISaw);
            }
            else if (!disconnectedPlayer.disconnectData.finalFrameInputsProcessed)
            {
                Logger.Log($"Player {localPlayer.id} obtained disconnect data from player {disconnectedPlayer.id}");
                Dictionary<int, FrameInput> finalFrameInputs = disconnectedPlayer.disconnectData.finalFrameInputs;
                foreach (KeyValuePair<int, FrameInput> entry in finalFrameInputs)
                {
                    disconnectedPlayer.frameToInputs[entry.Key] = entry.Value;
                }

                // Frames received past a gap aren't in the agreed final frames, so peers without them play blank inputs there. Drop them to match.
                // No client can have simulated past the agreed last frame, since that needs every frame before it
                int lastFinalFrame = disconnectedPlayer.disconnectData.GetLastFinalFrame();
                foreach (int frame in disconnectedPlayer.frameToInputs.Keys)
                {
                    if (frame > lastFinalFrame) disconnectedPlayer.frameToInputs.Remove(frame);
                }

                for (int i = frameNum; i <= lastFinalFrame && !disconnectedPlayer.noMoreInputs; i++)
                {
                    if (!disconnectedPlayer.frameToInputs.ContainsKey(i)) missedFinalFrames = true;
                }

                disconnectedPlayer.disconnectData.finalFrameInputsProcessed = true;
            }
        }

        void SendDisconnectFramesSplitBySize(byte disconnectorId, Dictionary<int, FrameInput> inputs)
        {
            int totalInputCount = inputs.Count;
            if (totalInputCount == 0)
            {
                SendClientDisconnectFrameChunkWithRealSizeFallback(new Dictionary<int, FrameInput>(), disconnectorId, totalInputCount);
                return;
            }

            Dictionary<int, FrameInput> chunk = new Dictionary<int, FrameInput>();
            int estimatedChunkByteSize = ClientToServerDcFramesUM.BaseByteSizeEstimate;
            List<int> frameNums = inputs.Keys.ToList();
            frameNums.Sort();
            for (int i = 0; i < frameNums.Count; i++)
            {
                int frameNum = frameNums[i];
                FrameInput input = inputs[frameNum];
                int entryByteSize = PeerToPeerInputUM.GetInputFrameEntryEstimatedByteSize(input);
                if (chunk.Count > 0 && estimatedChunkByteSize + entryByteSize > NetcodeConfig.PeerInputChunkTargetBytes)
                {
                    SendClientDisconnectFrameChunkWithRealSizeFallback(chunk, disconnectorId, totalInputCount);
                    chunk = new Dictionary<int, FrameInput>();
                    estimatedChunkByteSize = ClientToServerDcFramesUM.BaseByteSizeEstimate;
                }

                chunk[frameNum] = input;
                estimatedChunkByteSize += entryByteSize;
            }

            if (chunk.Count > 0)
            {
                SendClientDisconnectFrameChunkWithRealSizeFallback(chunk, disconnectorId, totalInputCount);
            }
        }

        void SendClientDisconnectFrameChunkWithRealSizeFallback(Dictionary<int, FrameInput> inputChunk, byte disconnectorId, int totalInputCount)
        {
            ClientToServerDcFramesUM disconnectFrameMessage = new ClientToServerDcFramesUM(disconnectorId, inputChunk, totalInputCount);
            byte[] payloadBytes = UdpHelper.SerializePayload(disconnectFrameMessage);
            int packetByteSize = UdpHelper.GetPacketByteSize(disconnectFrameMessage, payloadBytes);
            if (packetByteSize <= NetcodeConfig.MaxUdpPacketBytes)
            {
                UdpHelper.SendSerialized(onlineMatch.matchUdpClient.client, disconnectFrameMessage, payloadBytes);
                return;
            }

            if (inputChunk.Count <= 1)
            {
                Logger.LogRelease($"Warning: single {nameof(FrameInput)} in {nameof(ClientToServerDcFramesUM)} is {packetByteSize} bytes, over MTU {NetcodeConfig.MaxUdpPacketBytes} bytes. Skipping it because frame-level splitting cannot split one frame input.");
                return;
            }

            SplitClientDisconnectFrameChunkAndRetry(inputChunk, disconnectorId, totalInputCount);
        }

        void SplitClientDisconnectFrameChunkAndRetry(Dictionary<int, FrameInput> inputChunk, byte disconnectorId, int totalInputCount)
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

            SendClientDisconnectFrameChunkWithRealSizeFallback(firstChunk, disconnectorId, totalInputCount);
            SendClientDisconnectFrameChunkWithRealSizeFallback(secondChunk, disconnectorId, totalInputCount);
        }

        public void OnReceiveDisconnectFrames(ServerToClientDcFramesUM message)
        {
            if (IsMatchOver())
            {
                return;
            }

            RemotePlayerSyncedInputs disconnector = GetRemotePlayerById(message.disconnectingPlayerId);
            if (disconnector.disconnectData != null)
            {
                if (disconnector.disconnectData.finalFrameInputs != null)
                {
                    return;
                }

                disconnector.disconnectData.finalFrameInputsAggregate.Merge(message.synthesizedDisconnectFrames, message.totalInputCount);
                if (disconnector.disconnectData.finalFrameInputsAggregate.complete)
                {
                    disconnector.disconnectData.finalFrameInputs = disconnector.disconnectData.finalFrameInputsAggregate.inputs;
                }
            }
        }

        bool IsMatchOver()
        {
            return onlineWorldHost.world.gameMode.IsWinPresented();
        }

        // Once the match is over, disconnected players aren't waited on, so their inputs can run out
        FrameInput GetRemoteFrameInput(RemotePlayerSyncedInputs remotePlayer, bool matchIsOver)
        {
            if (matchIsOver && remotePlayer.disconnected && !remotePlayer.frameToInputs.ContainsKey(frameNum))
            {
                return new FrameInput(0);
            }

            return remotePlayer.GetInputsForFrame(frameNum);
        }

        bool IsWaitingForPlayers(bool matchIsOver)
        {
            // This tests health to the relay server. In theory, this could degrade but direct peer connections still work for most of gameplay activity
            // However, given the centrality of the relay server for key matters, it's arguably important to make sure its connection is healthy at all times
            if (isWaitingForRelayServer || missedFinalFrames)
            {
                return true;
            }

            foreach (RemotePlayerSyncedInputs remotePlayer in remotePlayers)
            {
                if (IsWaitingOn(remotePlayer, matchIsOver))
                {
                    return true;
                }
            }
            return false;
        }

        bool IsWaitingOn(RemotePlayerSyncedInputs remotePlayer, bool matchIsOver)
        {
            return !(matchIsOver && remotePlayer.disconnected) && remotePlayer.IsWaitingForPlayer(frameNum);
        }

        public bool isWaitingForRelayServer => onlineMatch.matchUdpClient.IsLagging();

        // For the HUD's waiting text
        public void GetWaitedOnPlayerNames(List<string> names)
        {
            names.Clear();
            bool matchIsOver = IsMatchOver();
            foreach (RemotePlayerSyncedInputs remotePlayer in remotePlayers)
            {
                if (IsWaitingOn(remotePlayer, matchIsOver))
                {
                    names.Add(remotePlayer.playerData.name);
                }
            }
        }

        public RemotePlayerSyncedInputs GetRemotePlayerById(byte id)
        {
            return GetRemotePlayerByIdOrNull(id) ?? throw new InvalidOperationException($"No remote player with id {id}");
        }

        // Plain loops, since these run for every input message received and every frame
        public RemotePlayerSyncedInputs? GetRemotePlayerByIdOrNull(byte id)
        {
            for (int i = 0; i < remotePlayers.Count; i++)
            {
                if (remotePlayers[i].id == id) return remotePlayers[i];
            }
            return null;
        }

        public void DumpDebugInputs(byte playerId)
        {
            string inputs = "";
            if (playerId == localPlayer.id)
            {
                foreach (KeyValuePair<int, FrameInput> entry in localPlayer.frameToInputs)
                {
                    inputs += $"Frame {entry.Key}: {entry.Value}\n";
                }
            }
            else
            {
                var remotePlayer = remotePlayers.First(rp => rp.id == playerId);
                foreach (KeyValuePair<int, FrameInput> entry in remotePlayer.frameToInputs)
                {
                    inputs += $"Frame {entry.Key}: {entry.Value}\n";
                }
            }
            File.WriteAllText(PathConstants.debugFolderPath.AppendFile($"dump_player_{localPlayer.id}.txt").fullPath, inputs);
        }

        class DesyncStateSample
        {
            public int frameNum;
            public string gameStateHash;
            public string stateHash;

            public DesyncStateSample(int frameNum, string gameStateHash, string stateHash)
            {
                this.frameNum = frameNum;
                this.gameStateHash = gameStateHash;
                this.stateHash = stateHash;
            }
        }
    }
}
