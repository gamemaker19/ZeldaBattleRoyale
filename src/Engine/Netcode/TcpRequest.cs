namespace Royale2D
{
    // Every TCP request must implement this and return the assigned TcpMessageId.
    public interface ITcpRequest
    {
        public char tcpMessageId { get; }
    }

    public class TcpMessageId
    {
        public const char Create = '0';
        public const char Join = '1';
        public const char Start = '2';
        public const char ChangeAlliance = '3';
        public const char ChangeMatchSettings = '4';
        public const char SetRestarting = '6';
        public const char GetOpenMatches = '7';
        public const char Ping = '8';
        public const char SetSpawnItems = '9';
    }
}
