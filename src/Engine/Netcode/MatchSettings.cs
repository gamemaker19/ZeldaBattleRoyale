using ProtoBuf;
using System.Text.RegularExpressions;

namespace Royale2D
{
    public enum MatchNetworkMode
    {
        Lan,
        Internet
    }

    public enum ChatMode
    {
        Disabled,
        TeamOnly,
        Global
    }

    [ProtoContract]
    public class MatchSettings
    {
        [ProtoMember(1)] public string mapName;
        [ProtoMember(2)] public int cpuCount;
        [ProtoMember(3)] public bool isTeams;

        // Online settings

        [ProtoMember(4)] public int matchId;

        // Direct connections between players for input syncing, with the relay server as fallback. The host can turn it off in match settings
        // if it causes perf, bandwidth or other issues
        [ProtoMember(5)] public bool isP2P;

        // Technically not a setting, or at least a visible one, but it's here for convenience
        [ProtoMember(10)] public int rngSeed;

        [ProtoMember(11)] public int delayFrames;

        [ProtoMember(12)] public int maxDelayFrames;

        [ProtoMember(13)] public int botTeamCount;

        [ProtoMember(14)] public int botTeamSize;

        [ProtoMember(15)] public MatchNetworkMode networkMode;

        [ProtoMember(16)] public ChatMode chatMode;

        // The host's checksums of the gameplay data every client must share for deterministic lockstep. Clients whose own differ can't play the match
        [ProtoMember(17)] public string mapChecksum = "";
        [ProtoMember(18)] public string spritesChecksum = "";

        // The fully resolved rules, starting from the map's default preset plus the match creator's overrides
        [ProtoMember(19)] public Shared.GameModeSettings gameModeSettings;

        // Online only: the create match menu's "Bot Fill To", or null if not used. When set, the match starts with enough bots to bring the
        // non-spectators up to it, worked out from the players at the start, and cpuCount is ignored
        [ProtoMember(20)] public int? botFillTo;

        [ProtoMember(21)] public Shared.BotDifficulty botDifficulty;

        // Shown next to the match id in the match list. Only a label: joining is still by id, so names don't have to be unique
        [ProtoMember(22)] public string matchName = "";

        // Left out of the match list and given a random id, so it can only be joined by someone told the id
        [ProtoMember(23)] public bool isPrivate;

        // Offline only, on any map. Never saved as a replay, since its menu and hotkeys change the world outside synced inputs
        [ProtoMember(24)] public bool isTraining;

        public MatchSettings()
        {
            mapName = "";
            botTeamSize = NetcodeConfig.DefaultTeamSize;
            // Left null since protobuf-net deserializes into an existing instance, which would append to its lists instead of replacing them
            gameModeSettings = null!;
        }

        public MatchSettings(string mapName, Shared.GameModeSettings gameModeSettings, int matchId = 0)
        {
            this.mapName = mapName;
            this.gameModeSettings = gameModeSettings;
            this.matchId = matchId;
            rngSeed = Random.Shared.Next(1, 1000000001);
            isP2P = true;
            networkMode = MatchNetworkMode.Lan;
            cpuCount = NetcodeConfig.DefaultCpuCount;
            delayFrames = NetcodeConfig.DebugDelayFrames;
            maxDelayFrames = NetcodeConfig.DebugMaxDelayFrames;
            isTeams = NetcodeConfig.DefaultIsTeams;
            botTeamSize = NetcodeConfig.DebugTeamSize <= 0 ? NetcodeConfig.DefaultTeamSize : NetcodeConfig.DebugTeamSize;
            botTeamCount = botTeamSize <= 0 ? 0 : Math.Max(0, cpuCount / botTeamSize);
        }

        // The most frames of a disconnected player's inputs a client can report. The relay server rejects longer reports
        public int GetMaxDisconnectFrameCount() => 4 * Math.Max(maxDelayFrames, delayFrames) + 60;

        public static string SanitizeMatchName(string? name)
        {
            name = Regex.Replace((name ?? "").Trim(), @"[^ -~]+", "?");
            if (name.Length > NetcodeConfig.MaxMatchNameLength)
            {
                name = name.Substring(0, NetcodeConfig.MaxMatchNameLength).TrimEnd();
            }
            return name;
        }

        public static string GetDisplayName(int matchId, string matchName)
        {
            return matchName == "" ? $"Match {matchId}" : $"Match {matchId}: {matchName}";
        }
    }
}
