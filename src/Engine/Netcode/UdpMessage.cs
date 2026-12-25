using Lidgren.Network;

namespace Royale2D
{
    public interface IUdpMessage
    {
        public NetDeliveryMethod netDeliveryMethod { get; }
        public byte id { get; }
    }

    public class UdpMessageId
    {
        // If you add a new message, must also add it to UdpHelper.Get method
        public const byte MatchSync = 1;
        public const byte PeerToPeerInput = 2;
        public const byte ClientToServerDcFrames = 3;
        public const byte ServerToClientDcFrames = 4;
        public const byte ClientToServerDesyncDetect = 5;
        public const byte ClientToServerTextMessage = 6;
        public const byte ServerToClientTextMessage = 7;
        public const byte ClientToServerSetPaused = 8;
        public const byte ClientToServerMapMarker = 9;
        public const byte ServerToClientMapMarker = 10;
        public const byte ClientToServerHostCommand = 11;
    }
}
