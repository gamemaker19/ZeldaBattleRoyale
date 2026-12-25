namespace Royale2D
{
    public static class NetcodeConfig
    {
        public const string NatPunchthruHailPrefix = "punch:";
        public const char HailSeparator = '|';
        public const int MaxConnections = 16;
        public const int MaxPlayerNameLength = 10;
        // Fits the default "<player name>'s Match" for the longest player name
        public const int MaxMatchNameLength = MaxPlayerNameLength + 8;
        public const int MinPrivateMatchId = 10000;
        public const int MaxPrivateMatchId = 99999;
        public const int BaseUdpPeerListenPort = 11000;
        public const int MaxUdpPacketBytes = 1200;
        // Input chunks aim for this, leaving headroom under MaxUdpPacketBytes since their sizes are estimated
        public const int UdpPacketWarningBytes = 1000;
        public const int PeerInputChunkTargetBytes = UdpPacketWarningBytes;
        public const int DesyncDetectFrameInterval = 60;
        public const int DefaultDelayFrames = 3;
        public const int DefaultMaxDelayFrames = 30;
        public const int DefaultTeamSize = 2;

        public const int DefaultConnectionTimeoutSeconds = 15;
        // Longer than direct P2P since losing the relay connection kicks you from the match, while direct P2P just falls back to the relay
        public const int DefaultRelayConnectionTimeoutSeconds = 30;
        // Lidgren only counts a connection as alive when a pong comes back for its latest ping, so more frequent pings make a timeout
        // need many more lost round trips in a row. Must stay well above round trip times though, since a pong arriving after the next ping is ignored
        public const float PingIntervalSeconds = 1;
        public const long DefaultConnectionLagTimeoutMilliseconds = 5000;
        public const float DefaultNoPlayersDisconnectSeconds = 5;

        public const int InfiniteConnectionTimeoutSeconds = 60 * 60 * 24;
        public const long InfiniteConnectionLagTimeoutMilliseconds = long.MaxValue;
        public const float InfiniteNoPlayersDisconnectSeconds = float.MaxValue;

        public static int ConnectionTimeoutSeconds => DebugInfiniteTimeouts ? InfiniteConnectionTimeoutSeconds : DefaultConnectionTimeoutSeconds;
        public static int RelayConnectionTimeoutSeconds => DebugInfiniteTimeouts ? InfiniteConnectionTimeoutSeconds : DefaultRelayConnectionTimeoutSeconds;
        public static long ConnectionLagTimeoutMilliseconds => DebugInfiniteTimeouts ? InfiniteConnectionLagTimeoutMilliseconds : DefaultConnectionLagTimeoutMilliseconds;
        public static float NoPlayersDisconnectSeconds => DebugInfiniteTimeouts ? InfiniteNoPlayersDisconnectSeconds : DefaultNoPlayersDisconnectSeconds;
        // Above the client's max UDP connect timeout, so only players whose connect already failed are given up on
        public const float DefaultUnconnectedPlayerTimeoutSeconds = 30;
        public static float UnconnectedPlayerTimeoutSeconds => DebugInfiniteTimeouts ? InfiniteNoPlayersDisconnectSeconds : DefaultUnconnectedPlayerTimeoutSeconds;

        // Local/debug settings
        public static bool DebugInfiniteTimeouts;
        public static int DefaultCpuCount;
        public static bool DefaultIsTeams;
        public static int DebugDelayFrames = DefaultDelayFrames;
        public static int DebugMaxDelayFrames = DefaultMaxDelayFrames;
        public static int DebugTeamSize = DefaultTeamSize;
        public static float SimulatedMinimumLatency;
        public static float SimulatedLoss;
        public static float SimulatedDuplicatesChance;
    }
}
