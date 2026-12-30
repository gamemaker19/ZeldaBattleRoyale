using ProtoBuf;
using System.IO.Compression;
using Shared;
using System.Text;

namespace Royale2D
{
    public enum ReplaySort { Date, Name }

    public static class ReplayFiles
    {
        const string ReplayFolderName = "replays";
        const string ReplayFileExtension = "bin";
        const string LastReplayName = "lastreplay";

        static FolderPath ReplayFolder => PathConstants.gameOutputFolderPath.AppendFolder(ReplayFolderName);

        public static List<FilePath> GetReplayFiles(ReplaySort sort)
        {
            List<FilePath> replayFiles;
            try
            {
                replayFiles = ReplayFolder.GetFiles(false, ReplayFileExtension);
            }
            catch (Exception ex)
            {
                Logger.LogRelease("Failed to list replay files: " + ex.Message);
                return [];
            }

            SortReplayFiles(replayFiles, sort);
            return replayFiles;
        }

        // Date is newest first. Name keeps the auto saved replay on top, then goes A to Z ignoring case, with numbers in number order
        public static void SortReplayFiles(List<FilePath> replayFiles, ReplaySort sort)
        {
            if (sort == ReplaySort.Date)
            {
                var lastWriteTimes = new Dictionary<FilePath, DateTime>();
                foreach (FilePath replayFile in replayFiles)
                {
                    try { lastWriteTimes[replayFile] = replayFile.GetLastWriteTimeUtc(); }
                    catch { lastWriteTimes[replayFile] = DateTime.MinValue; }
                }
                replayFiles.Sort((a, b) =>
                {
                    int comparison = lastWriteTimes[b].CompareTo(lastWriteTimes[a]);
                    return comparison != 0 ? comparison : CompareReplayNames(a.fileNameNoExt, b.fileNameNoExt);
                });
                return;
            }

            replayFiles.Sort((a, b) =>
            {
                bool aIsLast = IsLastReplayName(a.fileNameNoExt);
                bool bIsLast = IsLastReplayName(b.fileNameNoExt);
                if (aIsLast != bIsLast) return aIsLast ? -1 : 1;
                return CompareReplayNames(a.fileNameNoExt, b.fileNameNoExt);
            });
        }

        static bool IsLastReplayName(string name)
        {
            return string.Equals(name, LastReplayName, StringComparison.OrdinalIgnoreCase);
        }

        // Digit runs compare by value of any length (i.e. replay2 before replay10), everything else ignores case
        static int CompareReplayNames(string a, string b)
        {
            int i = 0, j = 0;
            while (i < a.Length && j < b.Length)
            {
                if (char.IsAsciiDigit(a[i]) && char.IsAsciiDigit(b[j]))
                {
                    int aStart = i, bStart = j;
                    while (i < a.Length && char.IsAsciiDigit(a[i])) i++;
                    while (j < b.Length && char.IsAsciiDigit(b[j])) j++;
                    ReadOnlySpan<char> aDigits = a.AsSpan(aStart, i - aStart).TrimStart('0');
                    ReadOnlySpan<char> bDigits = b.AsSpan(bStart, j - bStart).TrimStart('0');
                    if (aDigits.Length != bDigits.Length) return aDigits.Length.CompareTo(bDigits.Length);
                    int digitComparison = aDigits.SequenceCompareTo(bDigits);
                    if (digitComparison != 0) return digitComparison;
                    continue;
                }

                int charComparison = char.ToLowerInvariant(a[i]).CompareTo(char.ToLowerInvariant(b[j]));
                if (charComparison != 0) return charComparison;
                i++;
                j++;
            }

            int lengthComparison = (a.Length - i).CompareTo(b.Length - j);
            return lengthComparison != 0 ? lengthComparison : string.CompareOrdinal(a, b);
        }

        // A null name saves under a generated, unused name. A given name should already have passed ValidateReplayName
        public static string SaveCurrentMatchReplay(Match? match, string? replayName, out string savedFilePath)
        {
            savedFilePath = "";
            if (match == null)
            {
                return "No active match.";
            }

            if (!match.started || match.world == null)
            {
                return "Match has not started.";
            }

            if (match.settings.isTraining)
            {
                return "Training can't be saved as a replay.";
            }

            try
            {
                ReplayFolder.CreateIfNotExists();
                FilePath filePath = replayName == null
                    ? GetUnusedReplayFilePath(match)
                    : ReplayFolder.AppendFile(replayName.Trim(), ReplayFileExtension);

                if (replayName == null || !TryRenameFinalLastReplay(match, filePath))
                {
                    SaveToFile(filePath, BuildReplay(match));
                }
                savedFilePath = filePath.fullPath;
                WriteBotStories(SnapshotBotStories(match), filePath);
                return "";
            }
            catch (Exception ex)
            {
                Logger.LogRelease("Failed to save replay: " + ex.Message);
                return ex.Message;
            }
        }

        // Saved without asking when the local player dies, then again once the match is over so it has the whole match
        public static void AutoSaveLastReplay(Match? match, bool leaving)
        {
            World? world = match?.world;
            if (match == null || world == null || !match.CanSaveReplay() || Debug.main?.isRunningTests == true)
            {
                return;
            }

            if (world.gameMode.ShowOverLeave() || (leaving && world.gameMode.IsOver()))
            {
                match.lastReplayFinalSaveTask ??= SaveLastReplayInBackground(match);
            }
            else if (!match.autoSavedLastReplayOnDeath && world.mainCharacter?.IsAlive() == false)
            {
                match.autoSavedLastReplayOnDeath = true;
                SaveLastReplayInBackground(match);
            }
        }

        // Every lastreplay.bin write is chained onto this, so they finish in order and a manual save can wait on the latest
        static Task<bool> lastReplaySaveTask = Task.FromResult(false);

        static FilePath LastReplayFilePath => ReplayFolder.AppendFile(LastReplayName, ReplayFileExtension);

        // The replay is built here since it reads live match state. Only serializing and writing happen in the background
        static Task<bool> SaveLastReplayInBackground(Match match)
        {
            ReplayData replay;
            try
            {
                replay = BuildReplay(match);
            }
            catch (Exception ex)
            {
                Logger.LogRelease("Failed to build last replay: " + ex.Message);
                return Task.FromResult(false);
            }

            List<(string fileName, string text)>? botStories = SnapshotBotStories(match);
            FilePath filePath = match.autoSaveReplayFilePath ??= Options.main.saveAllReplays ? GetUnusedReplayFilePath(match) : LastReplayFilePath;
            // Not a .bin, so the replays menu never lists a half-written file
            FilePath tempFilePath = ReplayFolder.AppendFile(LastReplayName, "tmp");
            lastReplaySaveTask = lastReplaySaveTask.ContinueWith(_ =>
            {
                try
                {
                    SaveToFile(tempFilePath, replay);
                    tempFilePath.MoveTo(filePath, overwrite: true);
                }
                catch (Exception ex)
                {
                    Logger.LogRelease("Failed to auto save last replay: " + ex.Message);
                    return false;
                }
                WriteBotStories(botStories, filePath);
                return true;
            }, TaskScheduler.Default);
            return lastReplaySaveTask;
        }

        // Debug builds with bot stories on. Main thread only, since stories are read live
        static List<(string fileName, string text)>? SnapshotBotStories(Match match)
        {
            if (!BotStory.IsEnabled() || match is ReplayMatch || match.world == null) return null;

            var stories = new List<(string fileName, string text)>();
            foreach (Character character in match.world.characters)
            {
                stories.Add((character.bot.story.fileName, character.bot.story.GetText()));
            }
            return stories;
        }

        public static FolderPath GetBotStoriesFolder(string replayFilePath)
        {
            return ReplayFolder.AppendFolder(Path.GetFileNameWithoutExtension(replayFilePath) + "_botstories");
        }

        // Into a folder named after the replay file with _botstories at the end. Any thread
        static void WriteBotStories(List<(string fileName, string text)>? stories, FilePath replayFilePath)
        {
            if (stories == null) return;

            FolderPath folder = GetBotStoriesFolder(replayFilePath.fullPath);
            try
            {
                // Only story files, so a resave (i.e. lastreplay from a match with fewer bots) doesn't leave stale ones behind
                foreach (FilePath oldFile in folder.GetFiles(false, ".txt"))
                {
                    if (oldFile.fileNameWithExt.StartsWith(BotStory.FilePrefix, StringComparison.Ordinal)) oldFile.Delete();
                }
            }
            catch (Exception ex)
            {
                Logger.Log("Failed to clear old bot stories: " + ex.Message);
            }

            foreach ((string fileName, string text) in stories)
            {
                try
                {
                    folder.AppendFile(SanitizeFileNamePart(fileName)).WriteAllText(text);
                }
                catch (Exception ex)
                {
                    Logger.Log($"Failed to save bot story {fileName}: {ex.Message}");
                }
            }
        }

        // Only lastreplay.bin from this match's final save is renamed. A save from when the player died is missing the rest of the match
        static bool TryRenameFinalLastReplay(Match match, FilePath newFilePath)
        {
            Task<bool>? finalSaveTask = match.lastReplayFinalSaveTask;
            if (finalSaveTask == null || finalSaveTask != lastReplaySaveTask)
            {
                return false;
            }

            // Blocks until the background write is done
            if (!finalSaveTask.Result)
            {
                return false;
            }

            try
            {
                match.autoSaveReplayFilePath!.MoveTo(newFilePath);
                lastReplaySaveTask = Task.FromResult(false);
                return true;
            }
            catch (Exception ex)
            {
                Logger.Log("Failed to rename last replay: " + ex.Message);
                return false;
            }
        }

        public static string LoadFirstReplay(out ReplayData? replay, out string loadedFilePath)
        {
            replay = null;
            loadedFilePath = "";

            try
            {
                List<FilePath> replayFiles = GetReplayFiles(ReplaySort.Date);
                if (replayFiles.Count == 0)
                {
                    return "No replay files found.";
                }

                FilePath filePath = replayFiles[0];
                string errorMessage = LoadFromFile(filePath, out replay);
                if (errorMessage.IsSet())
                {
                    return errorMessage;
                }

                loadedFilePath = filePath.fullPath;
                return "";
            }
            catch (Exception ex)
            {
                return ex.Message;
            }
        }

        public static string LoadReplayForPlayback(string? replayFileName, out ReplayData? replay, out string loadedFilePath)
        {
            string errorMessage = replayFileName.Unset()
                ? LoadFirstReplay(out replay, out loadedFilePath)
                : LoadReplayByFileName(replayFileName!, out replay, out loadedFilePath);
            if (errorMessage.IsSet() || replay == null)
            {
                return errorMessage;
            }

            return ValidateReplayForPlayback(replay);
        }

        public static string LoadReplayByFileName(string replayFileName, out ReplayData? replay, out string loadedFilePath)
        {
            replay = null;
            FilePath filePath = GetReplayFilePath(replayFileName);
            loadedFilePath = filePath.fullPath;
            return LoadFromFile(filePath, out replay);
        }

        public static void SaveToFile<T>(FilePath filePath, T value)
        {
            string? directory = Path.GetDirectoryName(filePath.fullPath);
            if (directory.IsSet())
            {
                Directory.CreateDirectory(directory);
            }

            // Compressed, since inputs repeat a lot frame to frame (held directions, idle players). Replays come out 30-50x smaller
            using FileStream stream = File.Create(filePath.fullPath);
            using DeflateStream deflateStream = new(stream, CompressionLevel.Optimal);
            Serializer.Serialize(deflateStream, value);
        }

        public static string LoadFromFile<T>(FilePath filePath, out T? value) where T : class
        {
            value = null;
            if (!filePath.Exists())
            {
                return "Replay file not found.";
            }

            try
            {
                using FileStream stream = File.OpenRead(filePath.fullPath);
                using DeflateStream deflateStream = new(stream, CompressionMode.Decompress);
                value = Serializer.Deserialize<T>(deflateStream);
                return "";
            }
            catch (Exception ex)
            {
                return "Failed to deserialize replay: " + ex.Message;
            }
        }

        static ReplayData BuildReplay(Match match)
        {
            var replay = new ReplayData
            {
                replayVersion = Versions.BackCompatId,
                mapName = match.settings.mapName,
                mapChecksum = Assets.GetMapChecksum(match.settings.mapName),
                spritesChecksum = Assets.GetSpritesChecksum(),
                rngSeed = match.settings.rngSeed,
                isTeams = match.settings.isTeams,
                chatMode = match.settings.chatMode,
                gameModeSettings = match.settings.gameModeSettings
            };

            if (match is OnlineMatch { desyncDetected: true, desyncFrameNum: >= 0 } desyncedMatch)
            {
                replay.desyncFrameNum = desyncedMatch.desyncFrameNum;
            }

            AddPlayers(replay, match);
            match.replayDebugRecorder?.AddTo(replay);
            AddChatEntries(replay, match);
            AddStateHashes(replay, match);
            if (match.world?.gameMode.showOverLeaveFrameNum is int showOverLeaveFrameNum)
            {
                // Never before a desync, which is kept for debugging
                TrimToFrameCount(replay, Math.Max(showOverLeaveFrameNum + 1, replay.desyncFrameNum ?? 0));
            }
            return replay;
        }

        static void AddPlayers(ReplayData replay, Match match)
        {
            for (int i = 0; i < match.players.Count; i++)
            {
                SyncedPlayerData player = match.players[i];
                if (player.IsSpectator())
                {
                    continue;
                }

                var replayPlayer = new ReplayPlayerData
                {
                    name = player.name,
                    id = player.id,
                    skin = match.world?.monoSkinName ?? player.skin,
                    isBot = player.isBot,
                    alliance = player.alliance,
                    spawnItems = player.spawnItems,
                    swapItemsWhenFull = player.swapItemsWhenFull
                };

                AddFrameInputBits(replayPlayer.frameInputBits, match, player);
                replay.players.Add(replayPlayer);
            }
        }

        static void AddFrameInputBits(List<int> frameInputBits, Match match, SyncedPlayerData player)
        {
            if (match is OfflineMatch offlineMatch)
            {
                AddOfflineFrameInputBits(frameInputBits, offlineMatch, player.id);
                return;
            }

            if (match is OnlineMatch onlineMatch)
            {
                AddOnlineFrameInputBits(frameInputBits, onlineMatch, player);
            }
        }

        static void AddOfflineFrameInputBits(List<int> frameInputBits, OfflineMatch match, byte playerId)
        {
            OfflineReplayInputBuffer? inputBuffer = match.GetReplayInputBuffer(playerId);
            if (inputBuffer == null)
            {
                return;
            }

            inputBuffer.CopyTo(frameInputBits);
        }

        static void AddOnlineFrameInputBits(List<int> frameInputBits, OnlineMatch match, SyncedPlayerData player)
        {
            InputSyncer? inputSyncer = match.onlineWorldHost?.inputSyncer;
            if (inputSyncer == null)
            {
                return;
            }

            int frameCount = Math.Max(0, inputSyncer.frameNum);
            if (player.isBot)
            {
                AddOnlineBotFrameInputBits(frameInputBits, match, player, frameCount);
                return;
            }

            Dictionary<int, FrameInput>? frameToInputs = GetOnlineHumanFrameToInputs(inputSyncer, player.id);
            AddFrameInputBitsFromDictionary(frameInputBits, frameToInputs, frameCount);
        }

        static void AddOnlineBotFrameInputBits(List<int> frameInputBits, OnlineMatch match, SyncedPlayerData player, int frameCount)
        {
            InputSyncer? inputSyncer = match.onlineWorldHost?.inputSyncer;
            if (inputSyncer == null || match.botInputOwnerPlayerId == null)
            {
                AddZeroFrameInputBits(frameInputBits, frameCount);
                return;
            }

            Dictionary<int, FrameInput>? botOwnerFrameToInputs = GetOnlineHumanFrameToInputs(inputSyncer, match.botInputOwnerPlayerId.Value);
            if (botOwnerFrameToInputs == null)
            {
                AddZeroFrameInputBits(frameInputBits, frameCount);
                return;
            }

            int botIndex = GetOnlineBotIndex(match, player.id);
            for (int frame = 0; frame < frameCount; frame++)
            {
                int bits = 0;
                if (botIndex >= 0 &&
                    botOwnerFrameToInputs.TryGetValue(frame, out FrameInput ownerInput) &&
                    ownerInput.hostBotInputs != null &&
                    botIndex < ownerInput.hostBotInputs.Count)
                {
                    bits = ownerInput.GetHostBotBits(botIndex);
                }

                frameInputBits.Add(bits);
            }
        }

        static int GetOnlineBotIndex(OnlineMatch match, byte playerId)
        {
            int botIndex = 0;
            for (int i = 0; i < match.players.Count; i++)
            {
                SyncedPlayerData player = match.players[i];
                if (!player.isBot)
                {
                    continue;
                }

                if (player.id == playerId)
                {
                    return botIndex;
                }

                botIndex++;
            }

            return -1;
        }

        static Dictionary<int, FrameInput>? GetOnlineHumanFrameToInputs(InputSyncer inputSyncer, byte playerId)
        {
            if (inputSyncer.localPlayer.id == playerId)
            {
                return inputSyncer.localPlayer.frameToInputs;
            }

            RemotePlayerSyncedInputs? remotePlayer = inputSyncer.GetRemotePlayerByIdOrNull(playerId);
            return remotePlayer?.frameToInputs;
        }

        static void AddFrameInputBitsFromDictionary(List<int> frameInputBits, Dictionary<int, FrameInput>? frameToInputs, int frameCount)
        {
            for (int frame = 0; frame < frameCount; frame++)
            {
                int bits = frameToInputs != null && frameToInputs.TryGetValue(frame, out FrameInput frameInput)
                    ? frameInput.bits
                    : 0;
                frameInputBits.Add(bits);
            }
        }

        static void AddZeroFrameInputBits(List<int> frameInputBits, int frameCount)
        {
            for (int frame = 0; frame < frameCount; frame++)
            {
                frameInputBits.Add(0);
            }
        }

        static void AddChatEntries(ReplayData replay, Match match)
        {
            for (int i = 0; i < match.chatLog.Count; i++)
            {
                ChatFeedEntry chatEntry = match.chatLog[i];
                // Sent before the sender's world existed, i.e. lobby chat, which isn't part of the match
                if (chatEntry.frameNumber < 0 || (chatEntry.isEvent && !chatEntry.isExternalEvent)) continue;
                replay.chatEntries.Add(new ReplayChatEntry
                {
                    frameNumber = chatEntry.frameNumber,
                    message = chatEntry.text,
                    isEvent = chatEntry.isEvent
                });
            }
        }

        static void AddStateHashes(ReplayData replay, Match match)
        {
            if (match is OfflineMatch offlineMatch)
            {
                replay.stateHashes.AddRange(offlineMatch.replayStateHashes);
            }
            else if (match is OnlineMatch { onlineWorldHost: not null } onlineMatch)
            {
                replay.stateHashes.AddRange(onlineMatch.onlineWorldHost.inputSyncer.replayStateHashes);
            }
        }

        static void TrimToFrameCount(ReplayData replay, int frameCount)
        {
            replay.chatEntries.RemoveAll(chatEntry => chatEntry.frameNumber >= frameCount);
            for (int i = 0; i < replay.players.Count; i++)
            {
                List<int> frameInputBits = replay.players[i].frameInputBits;
                if (frameInputBits.Count > frameCount)
                {
                    frameInputBits.RemoveRange(frameCount, frameInputBits.Count - frameCount);
                }
            }
        }

        public static string ValidateReplayForPlayback(ReplayData replay)
        {
            if (replay.replayVersion != Versions.BackCompatId)
            {
                return $"Replay version {replay.replayVersion} is not supported. Current replay version is {Versions.BackCompatId}.";
            }

            if (!Assets.maps.ContainsKey(replay.mapName))
            {
                return "Replay map not found: " + replay.mapName;
            }

            try
            {
                if (replay.mapChecksum != Assets.GetMapChecksum(replay.mapName))
                {
                    return "The replay's map files don't match your current map files.";
                }

                if (replay.spritesChecksum != Assets.GetSpritesChecksum())
                {
                    return "The replay's sprite files don't match your current sprite files.";
                }
            }
            catch (Exception ex)
            {
                Logger.Log($"Failed to checksum files for replay map {replay.mapName}: {ex.Message}");
                return "Failed to read map or sprite files: " + ex.Message;
            }

            if (replay.players.Count == 0)
            {
                return "Replay has no players.";
            }

            var usedPlayerIds = new HashSet<byte>();
            for (int i = 0; i < replay.players.Count; i++)
            {
                if (!usedPlayerIds.Add(replay.players[i].id))
                {
                    return "Replay contains duplicate player id " + replay.players[i].id + ".";
                }
            }

            if (!TryGetUnusedPlayerId(replay, out _))
            {
                return "Replay has no available player id for the replay viewer.";
            }

            return "";
        }

        public static bool TryGetUnusedPlayerId(ReplayData replay, out byte playerId)
        {
            Span<bool> usedIds = stackalloc bool[byte.MaxValue + 1];
            for (int i = 0; i < replay.players.Count; i++)
            {
                usedIds[replay.players[i].id] = true;
            }

            for (int i = 0; i <= byte.MaxValue; i++)
            {
                if (!usedIds[i])
                {
                    playerId = (byte)i;
                    return true;
                }
            }

            playerId = 0;
            return false;
        }

        static FilePath GetUnusedReplayFilePath(Match match)
        {
            string mode = match is OnlineMatch ? "online" : "offline";
            string timestamp = DateTime.Now.ToString("yyyyMMdd-HHmmss");
            string baseFileName = timestamp + "-" + SanitizeFileNamePart(match.settings.mapName) + "-" + mode;
            FilePath filePath = ReplayFolder.AppendFile(baseFileName, ReplayFileExtension);
            int suffix = 2;
            while (filePath.Exists())
            {
                filePath = ReplayFolder.AppendFile(baseFileName + "-" + suffix, ReplayFileExtension);
                suffix++;
            }

            return filePath;
        }

        public static string GetDefaultReplayName()
        {
            int number = 1;
            while (ReplayFolder.AppendFile("replay" + number, ReplayFileExtension).Exists())
            {
                number++;
            }

            return "replay" + number;
        }

        // Uses Windows' rules on every OS so replays can be shared across platforms
        public static string ValidateReplayName(string replayName)
        {
            string name = replayName.Trim();
            if (name.Unset())
            {
                return "Enter a name.";
            }

            foreach (char c in name)
            {
                if (c < 32 || "<>:\"/\\|?*".Contains(c))
                {
                    return "Invalid character: " + c;
                }
            }

            if (name.EndsWith('.'))
            {
                return "Name can't end with a period.";
            }

            string nameBeforeDot = name.Split('.')[0].TrimEnd().ToUpperInvariant();
            if (nameBeforeDot is "CON" or "PRN" or "AUX" or "NUL" ||
                (nameBeforeDot.Length == 4 && (nameBeforeDot.StartsWith("COM") || nameBeforeDot.StartsWith("LPT")) && char.IsDigit(nameBeforeDot[3])))
            {
                return "Name is reserved.";
            }

            if (string.Equals(name, LastReplayName, StringComparison.OrdinalIgnoreCase))
            {
                return "Name is reserved for the auto saved replay.";
            }

            if (ReplayFolder.AppendFile(name, ReplayFileExtension).Exists())
            {
                return "Name already taken.";
            }

            return "";
        }

        public static string GetReplayDisplayPath(string replayFilePath)
        {
            return ReplayFolderName + "/" + Path.GetFileName(replayFilePath);
        }

        static FilePath GetReplayFilePath(string replayFileName)
        {
            if (Path.IsPathRooted(replayFileName))
            {
                return new FilePath(replayFileName);
            }

            return replayFileName.EndsWith("." + ReplayFileExtension, StringComparison.OrdinalIgnoreCase)
                ? ReplayFolder.AppendFile(replayFileName)
                : ReplayFolder.AppendFile(replayFileName, ReplayFileExtension);
        }

        static string SanitizeFileNamePart(string value)
        {
            if (value.Unset())
            {
                return "unknown";
            }

            char[] invalidChars = Path.GetInvalidFileNameChars();
            var sb = new StringBuilder(value.Length);
            for (int i = 0; i < value.Length; i++)
            {
                char c = value[i];
                sb.Append(invalidChars.Contains(c) ? '-' : c);
            }

            return sb.ToString();
        }
    }
}
