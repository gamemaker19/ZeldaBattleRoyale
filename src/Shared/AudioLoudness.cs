namespace Shared;

// How loud a sound is, so AudioFileAdjuster shows the same number the game levels skin voices with
public static class AudioLoudness
{
    const float blockSeconds = 0.05f;
    // Blocks quieter than this RMS (about -50 dBFS) are skipped, so silence doesn't drag the average volume down
    const float gate = 0.00316f;

    // RMS of the non silent parts, from 0 to 1
    public static float GetAverageVolume(short[] samples, uint channelCount, uint sampleRate)
    {
        int blockLength = Math.Max(1, (int)(blockSeconds * sampleRate * channelCount));
        double gatedSquares = 0;
        long gatedCount = 0;
        for (int blockStart = 0; blockStart < samples.Length; blockStart += blockLength)
        {
            int blockEnd = Math.Min(samples.Length, blockStart + blockLength);
            double blockSquares = 0;
            for (int i = blockStart; i < blockEnd; i++)
            {
                double sample = samples[i] / 32768.0;
                blockSquares += sample * sample;
            }
            if (Math.Sqrt(blockSquares / (blockEnd - blockStart)) < gate) continue;
            gatedSquares += blockSquares;
            gatedCount += blockEnd - blockStart;
        }
        return gatedCount > 0 ? (float)Math.Sqrt(gatedSquares / gatedCount) : 0;
    }

    // The loudest the sound can be made without clipping
    public static float GetMaxVolume(short[] samples)
    {
        int peak = 0;
        foreach (short sample in samples)
        {
            peak = Math.Max(peak, Math.Abs((int)sample));
        }
        return peak > 0 ? 32767f / peak : 1;
    }
}
