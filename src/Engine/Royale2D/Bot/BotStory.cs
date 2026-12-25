using Pathfinding;
using Shared;
using System.Runtime.CompilerServices;
using System.Text;

namespace Royale2D
{
    public enum BotStoryPathfinding
    {
        // A summary line plus the first visited nodes of each query
        Full,
        // Just the summary line of each query
        Summary,
        None,
    }

    // A character's bot history: log lines and every pathfinding query, in frame order. Kept in memory only and
    // saved to disk only alongside saved replays (see ReplayFiles)
    public class BotStory
    {
        const int MaxChars = 512 * 1024;

        readonly Character character;
        // Main thread only
        readonly StringBuilder sb = new();
        int entryStart;

        // Pathfinding queries finish on worker threads, so they're queued here and appended on the main thread
        readonly object pendingLock = new();
        readonly List<PathfinderLog> pendingPathfinderLogs = [];
        readonly Stack<PathfinderLog> pathfinderLogPool = new();
        readonly List<PathfinderLog> drainScratch = [];

        public BotStory(Character character)
        {
            this.character = character;
        }

        public static bool IsEnabled()
        {
#if DEBUG
            return Debug.main?.logBotStories == true;
#else
            return false;
#endif
        }

        public static BotStoryPathfinding GetPathfindingDetail()
        {
            return IsEnabled() ? Debug.main!.botStoryPathfinding : BotStoryPathfinding.None;
        }

        // Main thread only. Only formats when the story is enabled
        [InterpolatedStringHandler]
        public ref struct Message
        {
            StringBuilder.AppendInterpolatedStringHandler handler;
            public readonly bool enabled;

            public Message(int literalLength, int formattedCount, Bot bot, out bool shouldAppend)
            {
                enabled = IsEnabled();
                shouldAppend = enabled;
                if (!enabled)
                {
                    handler = default;
                    return;
                }

                StringBuilder storySb = bot.story.BeginEntry();
                handler = new StringBuilder.AppendInterpolatedStringHandler(literalLength, formattedCount, storySb);
            }

            public void AppendLiteral(string value) => handler.AppendLiteral(value);
            public void AppendFormatted<T>(T value) => handler.AppendFormatted(value);
            public void AppendFormatted<T>(T value, string? format) => handler.AppendFormatted(value, format);
        }

        StringBuilder BeginEntry()
        {
            DrainPendingPathfinderLogs();
            entryStart = sb.Length;
            return sb.Append("[Frame ").Append(character.world.frameNum).Append("] ");
        }

        public void EndEntry()
        {
            sb.AppendLine();
            EchoToConsoleIfSolo(entryStart);
            Trim();
        }

        // With only one character on the map, there's no ambiguity about whose story it is, so mirror it live
        void EchoToConsoleIfSolo(int start)
        {
            if (character.world.characters.Count != 1) return;
            Console.Write(sb.ToString(start, sb.Length - start));
        }

        // Any thread
        public PathfinderLog RentPathfinderLog(string debugIdentifier, string mapSectionName, BotStoryPathfinding detail)
        {
            PathfinderLog log;
            lock (pendingLock)
            {
                log = pathfinderLogPool.Count > 0 ? pathfinderLogPool.Pop() : new PathfinderLog();
            }

            log.debugIdentifier = debugIdentifier;
            log.mapSectionName = mapSectionName;
            log.frameNum = character.world.frameNum;
            log.maxRecordedVisits = detail == BotStoryPathfinding.Full ? PathfinderLog.DefaultMaxRecordedVisits : 0;
            return log;
        }

        // Any thread
        public void EndPathfind(PathfinderLog log)
        {
            lock (pendingLock)
            {
                pendingPathfinderLogs.Add(log);
            }
        }

        // Main thread only
        public void DrainPendingPathfinderLogs()
        {
            lock (pendingLock)
            {
                if (pendingPathfinderLogs.Count == 0) return;
                drainScratch.AddRange(pendingPathfinderLogs);
                pendingPathfinderLogs.Clear();
            }

            foreach (PathfinderLog log in drainScratch)
            {
                int start = sb.Length;
                sb.Append("[Frame ").Append(log.frameNum).Append("] ");
                log.AppendTo(sb);
                EchoToConsoleIfSolo(start);
                Trim();
            }

            lock (pendingLock)
            {
                foreach (PathfinderLog log in drainScratch)
                {
                    pathfinderLogPool.Push(log);
                }
            }
            drainScratch.Clear();
        }

        void Trim()
        {
            if (sb.Length <= MaxChars) return;

            // Drop the oldest half, cutting at the first line break past the midpoint
            int target = sb.Length / 2;
            int offset = 0;
            int removeCount = sb.Length;
            foreach (ReadOnlyMemory<char> chunk in sb.GetChunks())
            {
                int chunkEnd = offset + chunk.Length;
                if (chunkEnd > target)
                {
                    int start = Math.Max(0, target - offset);
                    int newlineIndex = chunk.Span.Slice(start).IndexOf('\n');
                    if (newlineIndex >= 0)
                    {
                        removeCount = offset + start + newlineIndex + 1;
                        break;
                    }
                }
                offset = chunkEnd;
            }
            sb.Remove(0, removeCount);
        }

        public const string FilePrefix = "bot_story_";
        public string fileName => FilePrefix + character.player.name + ".txt";

        // Main thread only
        public string GetText()
        {
            DrainPendingPathfinderLogs();
            return sb.ToString();
        }
    }
}
