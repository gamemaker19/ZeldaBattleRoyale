namespace AudioFileAdjuster;

// Cuts an Ogg Vorbis file short without re-encoding: drops the pages past the cut and lowers the last kept page's granule
// position (its end sample) to the cut, which decoders take as the end of the audio
public static class OggTrimmer
{
    const int headerSize = 27;
    const int flagsOffset = 5;
    const int granuleOffset = 6;
    const int serialOffset = 14;
    const int crcOffset = 22;
    const int segmentCountOffset = 26;
    const byte endOfStreamFlag = 0x04;
    static readonly uint[] crcTable = MakeCrcTable();

    // frameCount is the source's decoded length. It can be less than its last granule position when the stream doesn't start at 0
    public static bool TryTrim(byte[] source, long frameCount, long keptFrames, out byte[] trimmed, out string error)
    {
        trimmed = [];
        var pageOffsets = new List<int>();
        int offset = 0;
        while (offset < source.Length)
        {
            if (offset + headerSize > source.Length || !source.AsSpan(offset, 4).SequenceEqual("OggS"u8) ||
                GetBodyStart(source, offset) > source.Length)
            {
                error = $"not a valid Ogg file (bad page at byte {offset})";
                return false;
            }
            if (pageOffsets.Count > 0 && BitConverter.ToUInt32(source, offset + serialOffset) != BitConverter.ToUInt32(source, serialOffset))
            {
                error = "the Ogg file has more than one stream";
                return false;
            }
            pageOffsets.Add(offset);
            offset = GetBodyStart(source, offset) + GetBodyLength(source, offset, source[offset + segmentCountOffset]);
        }
        if (offset != source.Length || pageOffsets.Count == 0)
        {
            error = "the Ogg file is cut off";
            return false;
        }

        long targetGranule = keptFrames + GetGranule(source, pageOffsets[^1]) - frameCount;
        int cutIndex = targetGranule <= 0 ? -1 : pageOffsets.FindIndex(pageOffset => GetGranule(source, pageOffset) >= targetGranule);
        if (cutIndex == -1)
        {
            error = "couldn't find the page to cut at";
            return false;
        }

        // A packet that starts on the cut page but finishes on a dropped one goes too
        int pageStart = pageOffsets[cutIndex];
        int keptSegments = source[pageStart + segmentCountOffset];
        while (keptSegments > 0 && source[pageStart + headerSize + keptSegments - 1] == 255) keptSegments--;
        int bodyLength = GetBodyLength(source, pageStart, keptSegments);

        var page = new byte[headerSize + keptSegments + bodyLength];
        Array.Copy(source, pageStart, page, 0, headerSize + keptSegments);
        Array.Copy(source, GetBodyStart(source, pageStart), page, headerSize + keptSegments, bodyLength);
        page[segmentCountOffset] = (byte)keptSegments;
        page[flagsOffset] |= endOfStreamFlag;
        BitConverter.TryWriteBytes(page.AsSpan(granuleOffset), targetGranule);
        BitConverter.TryWriteBytes(page.AsSpan(crcOffset), 0u);
        BitConverter.TryWriteBytes(page.AsSpan(crcOffset), GetCrc(page));

        trimmed = [.. source.AsSpan(0, pageStart), .. page];
        error = "";
        return true;
    }

    static long GetGranule(byte[] source, int pageOffset)
    {
        return BitConverter.ToInt64(source, pageOffset + granuleOffset);
    }

    static int GetBodyStart(byte[] source, int pageOffset)
    {
        return pageOffset + headerSize + source[pageOffset + segmentCountOffset];
    }

    static int GetBodyLength(byte[] source, int pageOffset, int segmentCount)
    {
        int length = 0;
        for (int i = 0; i < segmentCount; i++)
        {
            length += source[pageOffset + headerSize + i];
        }
        return length;
    }

    // Ogg's CRC32: polynomial 0x04c11db7, not reflected, starting at 0
    static uint GetCrc(byte[] page)
    {
        uint crc = 0;
        foreach (byte value in page)
        {
            crc = (crc << 8) ^ crcTable[(crc >> 24) ^ value];
        }
        return crc;
    }

    static uint[] MakeCrcTable()
    {
        var table = new uint[256];
        for (uint i = 0; i < 256; i++)
        {
            uint value = i << 24;
            for (int bit = 0; bit < 8; bit++)
            {
                value = (value & 0x80000000) != 0 ? (value << 1) ^ 0x04c11db7 : value << 1;
            }
            table[i] = value;
        }
        return table;
    }
}
