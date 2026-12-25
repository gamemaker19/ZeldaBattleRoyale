using OggVorbisEncoder;
using SFML.Audio;

namespace AudioFileAdjuster;

// Vorbis encoding with OggVorbisEncoder, shared by the music export and the skin export (which compiles this file in). The encoder
// changes its static setup templates while encoding, so a second encode in the same process can crash or come out wrong: encode one
// file per process
public static class VorbisEncoding
{
    const int encodeChunkFrames = 4096;

    // Encodes the first frameCount frames as Vorbis, checking the output decodes to the same length and, with checkLag, lines up with
    // the source. The lag check is for music: on short or pitched clips like voices it finds false matches. On failure, error says why
    public static bool TryEncodeAligned(short[] samples, int channels, int sampleRate, int frameCount, float gain, float quality, bool checkLag, out byte[] encoded, out string error)
    {
        error = "";
        // The encoder drops a half block from the start when decoded, which would shift the audio (and loop points). Measured with a
        // short probe since it depends on the block size, then made up for with that much silence in front
        int probeFrames = Math.Min(frameCount, sampleRate);
        int droppedFrames = probeFrames - DecodeFrameCount(Encode(samples, channels, sampleRate, 0, probeFrames, gain, quality), channels);
        encoded = Encode(samples, channels, sampleRate, droppedFrames, frameCount, gain, quality);
        using var decoded = new SoundBuffer(encoded);
        int decodedFrames = decoded.Samples.Length / channels;
        if (decodedFrames != frameCount)
        {
            error = $"the encoded file has {decodedFrames} sample frames instead of {frameCount}, which would shift the audio";
            return false;
        }
        // OggVorbisEncoder breaks at some qualities and sample rates, i.e. 0.6 at 32 kHz and up comes out at about half amplitude
        double sourceRms = GetRms(samples.AsSpan(0, frameCount * channels)) * gain;
        double decodedRms = GetRms(decoded.Samples);
        if (sourceRms > 0 && Math.Abs(decodedRms / sourceRms - 1) > 0.1)
        {
            error = $"the encoded audio is {decodedRms / sourceRms * 100:0}% as loud as the source, an encoder bug at quality {quality} and {sampleRate} Hz";
            return false;
        }
        int lag = checkLag ? FindLag(samples, decoded.Samples, channels, frameCount, sampleRate, gain) : 0;
        if (lag != 0)
        {
            error = $"the encoded audio is {lag} sample frames off from the source";
            return false;
        }
        return true;
    }

    // The frames of decoded that best line up with the source near the middle, 0 when aligned. Uses the first channel
    static int FindLag(short[] source, short[] decoded, int channels, int frameCount, int sampleRate, float gain)
    {
        const int maxLag = 4096;
        int windowFrames = sampleRate / 4;
        int start = frameCount / 2 - windowFrames / 2;
        if (start < maxLag || start + windowFrames + maxLag > frameCount) return 0;

        int bestLag = 0;
        double bestError = double.MaxValue;
        for (int lag = -maxLag; lag <= maxLag; lag++)
        {
            double error = 0;
            for (int frame = start; frame < start + windowFrames; frame++)
            {
                double difference = decoded[frame * channels] - source[(frame + lag) * channels] * gain;
                error += difference * difference;
            }
            if (error < bestError)
            {
                bestError = error;
                bestLag = lag;
            }
        }
        return bestLag;
    }

    static double GetRms(ReadOnlySpan<short> samples)
    {
        double squares = 0;
        foreach (short sample in samples)
        {
            squares += (double)sample * sample;
        }
        return samples.Length > 0 ? Math.Sqrt(squares / samples.Length) : 0;
    }

    static int DecodeFrameCount(byte[] encoded, int channels)
    {
        using var decoded = new SoundBuffer(encoded);
        return decoded.Samples.Length / channels;
    }

    // Encodes the first frameCount frames, after leadingSilenceFrames of silence
    static byte[] Encode(short[] samples, int channels, int sampleRate, int leadingSilenceFrames, int frameCount, float gain, float quality)
    {
        using var output = new MemoryStream();
        var info = VorbisInfo.InitVariableBitRate(channels, sampleRate, quality);
        // A fixed serial number, so the same input always gives the same bytes
        var oggStream = new OggStream(1);
        oggStream.PacketIn(HeaderPacketBuilder.BuildInfoPacket(info));
        oggStream.PacketIn(HeaderPacketBuilder.BuildCommentsPacket(new Comments()));
        oggStream.PacketIn(HeaderPacketBuilder.BuildBooksPacket(info));
        FlushPages(oggStream, output, true);

        var processingState = ProcessingState.Create(info);
        float scale = gain / 32768f;
        var chunk = new float[channels][];
        for (int channel = 0; channel < channels; channel++)
        {
            chunk[channel] = new float[Math.Max(encodeChunkFrames, leadingSilenceFrames)];
        }
        if (leadingSilenceFrames > 0)
        {
            processingState.WriteData(chunk, leadingSilenceFrames, 0);
            WritePackets(processingState, oggStream, output);
        }
        for (int start = 0; start < frameCount; start += encodeChunkFrames)
        {
            int length = Math.Min(encodeChunkFrames, frameCount - start);
            for (int frame = 0; frame < length; frame++)
            {
                for (int channel = 0; channel < channels; channel++)
                {
                    chunk[channel][frame] = samples[(start + frame) * channels + channel] * scale;
                }
            }
            processingState.WriteData(chunk, length, 0);
            WritePackets(processingState, oggStream, output);
        }
        processingState.WriteEndOfStream();
        WritePackets(processingState, oggStream, output);
        FlushPages(oggStream, output, true);
        return output.ToArray();
    }

    static void WritePackets(ProcessingState processingState, OggStream oggStream, Stream output)
    {
        while (!oggStream.Finished && processingState.PacketOut(out OggPacket packet))
        {
            oggStream.PacketIn(packet);
            FlushPages(oggStream, output, false);
        }
    }

    static void FlushPages(OggStream oggStream, Stream output, bool force)
    {
        while (oggStream.PageOut(out OggPage page, force))
        {
            output.Write(page.Header);
            output.Write(page.Body);
        }
    }
}
