using System.Buffers;
using ProtoBuf;

namespace Royale2D
{
    // Serialize with the concrete message type where possible: protobuf-net resolves an interface or base type by reflection on every call
    public static class NetcodeSerialization
    {
        // Reused so serializing only allocates the returned array. Per thread, since the main thread, the in-process relay server's
        // thread and connect tasks all serialize
        [ThreadStatic] static ArrayBufferWriter<byte>? serializeBuffer;
        const int MaxKeptSerializeBufferBytes = 64 * 1024;

        public static T Deserialize<T>(byte[] bytes)
        {
            return Deserialize<T>(new ReadOnlySpan<byte>(bytes));
        }

        public static T Deserialize<T>(ReadOnlySpan<byte> bytes)
        {
            return Serializer.Deserialize<T>(bytes);
        }

        public static byte[] Serialize<T>(T obj)
        {
            ArrayBufferWriter<byte> buffer = serializeBuffer ??= new ArrayBufferWriter<byte>();
            buffer.ResetWrittenCount();
            Serializer.Serialize(buffer, obj);
            byte[] bytes = buffer.WrittenSpan.ToArray();
            // Rare big messages (i.e. TCP requests with match settings) shouldn't pin a big buffer to the thread
            if (buffer.Capacity > MaxKeptSerializeBufferBytes) serializeBuffer = null;
            return bytes;
        }

        public static T DeserializeBase64<T>(string encodedObj)
        {
            return Deserialize<T>(Convert.FromBase64String(encodedObj));
        }

        public static string SerializeBase64<T>(T obj)
        {
            return Convert.ToBase64String(Serialize(obj));
        }
    }
}
