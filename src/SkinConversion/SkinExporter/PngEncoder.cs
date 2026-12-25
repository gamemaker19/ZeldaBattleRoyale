using System.Buffers.Binary;
using System.IO.Compression;
using System.Text;
using SkinConversion;

namespace SkinExporter;

// SFML's own PNG encoder compresses skins to over twice the size
public static class PngEncoder
{
    static readonly byte[] signature = [0x89, (byte)'P', (byte)'N', (byte)'G', 0x0D, 0x0A, 0x1A, 0x0A];

    public static byte[] Encode(RgbaImage image)
    {
        byte[] header = new byte[13];
        BinaryPrimitives.WriteInt32BigEndian(header.AsSpan(0), image.width);
        BinaryPrimitives.WriteInt32BigEndian(header.AsSpan(4), image.height);
        header[8] = 8; // Bits per channel
        header[9] = 6; // RGBA

        using MemoryStream data = new();
        using (ZLibStream zlibStream = new(data, CompressionLevel.SmallestSize, leaveOpen: true))
        {
            int rowSize = image.width * 4;
            for (int y = 0; y < image.height; y++)
            {
                zlibStream.WriteByte(0); // No filter
                zlibStream.Write(image.pixels, y * rowSize, rowSize);
            }
        }

        using MemoryStream png = new();
        png.Write(signature);
        WriteChunk(png, "IHDR", header);
        WriteChunk(png, "IDAT", data.ToArray());
        WriteChunk(png, "IEND", []);
        return png.ToArray();
    }

    static void WriteChunk(MemoryStream png, string type, byte[] data)
    {
        byte[] typeAndData = [.. Encoding.ASCII.GetBytes(type), .. data];
        Span<byte> number = stackalloc byte[4];
        BinaryPrimitives.WriteInt32BigEndian(number, data.Length);
        png.Write(number);
        png.Write(typeAndData);
        BinaryPrimitives.WriteUInt32BigEndian(number, GetCrc32(typeAndData));
        png.Write(number);
    }

    static uint GetCrc32(byte[] bytes)
    {
        uint crc = 0xFFFFFFFF;
        foreach (byte b in bytes)
        {
            crc ^= b;
            for (int i = 0; i < 8; i++) crc = (crc & 1) != 0 ? (crc >> 1) ^ 0xEDB88320 : crc >> 1;
        }
        return ~crc;
    }
}
