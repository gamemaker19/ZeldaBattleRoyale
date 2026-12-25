using ProtoBuf;

namespace Royale2D
{
    public static class ReplayDebugTrackNames
    {
        public const string BehaviorNode = "behaviorNode";
        public const string BotSmart = "botSmart";
        public const string BotDifficulty = "botDifficulty";
        public const string BotSuspended = "botSuspended";
        public const string BotSkipped = "botSkipped";
    }

    // A per-player value recorded alongside the inputs for debugging, i.e. a bot's behavior node. Playback never reads it to simulate
    [ProtoContract]
    public class ReplayDebugTrack
    {
        [ProtoMember(1)] public string name = "";
        // Values of a string track are indexes into ReplayData.debugStrings
        [ProtoMember(2)] public bool isString;
        // Only changes are stored: values[i] holds from world frame frames[i] until the next entry
        [ProtoMember(3, IsPacked = true)] public List<int> frames = [];
        [ProtoMember(4, IsPacked = true)] public List<int> values = [];

        public ReplayDebugTrack Clone()
        {
            return new ReplayDebugTrack { name = name, isString = isString, frames = [.. frames], values = [.. values] };
        }

        public bool TryGetValueAt(int frame, out int value)
        {
            int index = frames.BinarySearch(frame);
            if (index < 0) index = ~index - 1;
            value = index >= 0 ? values[index] : 0;
            return index >= 0;
        }
    }

    // Main thread only. Every non-replay match records, in release builds too
    public class ReplayDebugRecorder
    {
        readonly Dictionary<(byte playerId, string trackName), ReplayDebugTrack> tracks = [];
        readonly List<(byte playerId, ReplayDebugTrack track)> trackList = [];
        readonly List<string> strings = [];
        readonly Dictionary<string, int> stringToId = [];

        // Cheap to call every frame, since only changes are stored
        public void Record(byte playerId, string trackName, int frame, int value)
        {
            Record(playerId, trackName, frame, value, isString: false);
        }

        public void Record(byte playerId, string trackName, int frame, string value)
        {
            if (!stringToId.TryGetValue(value, out int id))
            {
                id = strings.Count;
                strings.Add(value);
                stringToId.Add(value, id);
            }
            Record(playerId, trackName, frame, id, isString: true);
        }

        void Record(byte playerId, string trackName, int frame, int value, bool isString)
        {
            if (!tracks.TryGetValue((playerId, trackName), out ReplayDebugTrack? track))
            {
                track = new ReplayDebugTrack { name = trackName, isString = isString };
                tracks.Add((playerId, trackName), track);
                trackList.Add((playerId, track));
            }

            int count = track.values.Count;
            if (count > 0 && track.values[count - 1] == value) return;

            // Several changes in one frame keep only the last
            if (count > 0 && track.frames[count - 1] == frame)
            {
                track.values[count - 1] = value;
                return;
            }

            track.frames.Add(frame);
            track.values.Add(value);
        }

        // Copies, since the replay may be serialized on another thread while this keeps recording
        public void AddTo(ReplayData replay)
        {
            replay.debugStrings.AddRange(strings);
            for (int i = 0; i < replay.players.Count; i++)
            {
                ReplayPlayerData player = replay.players[i];
                foreach ((byte playerId, ReplayDebugTrack track) in trackList)
                {
                    if (playerId == player.id)
                    {
                        player.debugTracks.Add(track.Clone());
                    }
                }
            }
        }
    }

    public class ReplayDebugReader
    {
        readonly ReplayData replay;
        readonly Dictionary<(byte playerId, string trackName), ReplayDebugTrack> tracks = [];

        public ReplayDebugReader(ReplayData replay)
        {
            this.replay = replay;
            foreach (ReplayPlayerData player in replay.players)
            {
                foreach (ReplayDebugTrack track in player.debugTracks)
                {
                    tracks[(player.id, track.name)] = track;
                }
            }
        }

        public bool TryGetValue(byte playerId, string trackName, int frame, out int value)
        {
            value = 0;
            return tracks.TryGetValue((playerId, trackName), out ReplayDebugTrack? track) && !track.isString && track.TryGetValueAt(frame, out value);
        }

        public string? GetString(byte playerId, string trackName, int frame)
        {
            if (!tracks.TryGetValue((playerId, trackName), out ReplayDebugTrack? track) || !track.isString || !track.TryGetValueAt(frame, out int id))
            {
                return null;
            }
            return id >= 0 && id < replay.debugStrings.Count ? replay.debugStrings[id] : null;
        }
    }
}
