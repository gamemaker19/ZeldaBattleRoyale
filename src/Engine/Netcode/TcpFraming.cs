using System.Buffers.Binary;
using System.Text;

namespace Royale2D
{
    // Wire format for relay server TCP messages: a 4-byte big-endian payload length, then the UTF-8 payload
    public static class TcpFraming
    {
        public const int MaxPayloadBytes = 1024 * 1024;

        public static void Write(Stream stream, string message)
        {
            int payloadLength = Encoding.UTF8.GetByteCount(message);
            if (!IsValidPayloadLength(payloadLength))
            {
                throw new InvalidDataException("Invalid TCP payload length: " + payloadLength);
            }

            byte[] frame = new byte[4 + payloadLength];
            BinaryPrimitives.WriteInt32BigEndian(frame, payloadLength);
            Encoding.UTF8.GetBytes(message, 0, message.Length, frame, 4);
            stream.Write(frame);
        }

        // Throws EndOfStreamException if the connection closes mid-message, and InvalidDataException if the length prefix
        // is invalid, which means the sender isn't speaking this protocol
        public static string Read(Stream stream)
        {
            Span<byte> header = stackalloc byte[4];
            stream.ReadExactly(header);
            int payloadLength = BinaryPrimitives.ReadInt32BigEndian(header);
            if (!IsValidPayloadLength(payloadLength))
            {
                throw new InvalidDataException("Invalid TCP payload length: " + payloadLength);
            }

            byte[] payload = new byte[payloadLength];
            stream.ReadExactly(payload);
            return Encoding.UTF8.GetString(payload);
        }

        static bool IsValidPayloadLength(int payloadLength)
        {
            return payloadLength > 0 && payloadLength <= MaxPayloadBytes;
        }
    }
}
