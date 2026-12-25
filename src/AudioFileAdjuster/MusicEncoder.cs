using SFML.Audio;

namespace AudioFileAdjuster;

// Makes the game's copy of one music track: trims audio past the loop end, and re-encodes it only to bake in a volume above 100%
// or to lower the quality of a track in reducedQualityMusicNames
public class MusicEncoder
{
    // Tracks to shrink the download with. Empty for now, since lowering quality was audible. The biggest ones were dark_woods,
    // kakariko, dungeon2, ranch, field, gerudo, zelda, castle, overworld, overworld2, ganon, dark_mtn, temple, dungeon and kokiri
    public static readonly HashSet<string> reducedQualityMusicNames = [];
    // Vorbis VBR quality from -0.1 to 1, like oggenc's -q divided by 10
    public const float defaultQuality = 0.1f;
    // Low sample rate sources get far fewer bits at the same quality, and the ones we have were already lossy at low bitrates,
    // so they sound noticeably worse. They're small, so a higher quality costs little
    public const float lowSampleRateQuality = 0.4f;
    // For baking a volume into a track that keeps its quality. About 160 kbps, a bit above our sources, since max quality came out
    // about 3x their size without sounding better than the lossy source
    const float bakedVolumeQuality = 0.5f;
    const int lowSampleRateMax = 32000;

    // Replaces the default qualities for every reduced quality track, i.e. to compare qualities by ear
    float? qualityOverride;

    public MusicEncoder(float? qualityOverride)
    {
        this.qualityOverride = qualityOverride;
    }

    public static bool ReducesQuality(string fileName)
    {
        return reducedQualityMusicNames.Contains(fileName.Split('.')[0]);
    }

    // On failure, summary is the error
    public bool TryEncode(string fileName, byte[] sourceBytes, out string outputName, out byte[] outputBytes, out string summary)
    {
        outputName = fileName;
        outputBytes = sourceBytes;

        string fileNameNoVolume = Shared.AudioFileName.StripVolume(Path.GetFileNameWithoutExtension(fileName), out float volume);
        string musicName = fileNameNoVolume.Split('.')[0];
        bool loops = !Shared.AudioFileName.playOnceMusicNames.Contains(musicName);
        bool hasLoopEnd = Shared.AudioFileName.TryGetMusicLoopPoints(fileNameNoVolume, out _, out float loopEndSeconds);

        using var buffer = new SoundBuffer(sourceBytes);
        short[] samples = buffer.Samples;
        int channels = (int)buffer.ChannelCount;
        int sampleRate = (int)buffer.SampleRate;
        int frameCount = samples.Length / channels;

        // Cut exactly at the loop end, which then goes from the name since the engine loops at the file's end without one
        int keptFrames = frameCount;
        string outputNameNoVolume = fileNameNoVolume;
        if (loops && hasLoopEnd)
        {
            keptFrames = (int)Math.Min(frameCount, Math.Round(loopEndSeconds * sampleRate));
            List<string> pieces = [.. fileNameNoVolume.Split('.')];
            pieces.RemoveAt(2);
            outputNameNoVolume = string.Join('.', pieces);
        }

        // The engine can't play music above 100%, so those volumes go into the samples and out of the name
        float gain = Math.Max(volume, 1);
        string volumePiece = volume < 1 ? $".v{Math.Round(volume * 100)}" : "";
        outputName = outputNameNoVolume + volumePiece + Path.GetExtension(fileName);
        if (gain > 1)
        {
            int peak = 0;
            for (int i = 0; i < keptFrames * channels; i++)
            {
                peak = Math.Max(peak, Math.Abs((int)samples[i]));
            }
            float maxGain = short.MaxValue / (float)peak;
            // Names store whole percents, so a volume set to the limit in normalization mode can round to just past it
            if (gain > maxGain + 0.01f)
            {
                summary = $"volume x{volume:0.00} would clip. The most it can go without clipping is x{maxGain:0.00}";
                return false;
            }
            gain = Math.Min(gain, maxGain);
        }

        string trimmedPiece = $"trimmed {(frameCount - keptFrames) / (float)sampleRate:0.0}s past the loop end";
        bool reducesQuality = ReducesQuality(fileName);
        byte[] lossless = sourceBytes;
        string losslessSummary = "copied as is";
        if (gain == 1)
        {
            if (keptFrames < frameCount)
            {
                if (!OggTrimmer.TryTrim(sourceBytes, frameCount, keptFrames, out lossless, out summary)) return false;
                using (var decoded = new SoundBuffer(lossless))
                {
                    if (!decoded.Samples.AsSpan().SequenceEqual(samples.AsSpan(0, keptFrames * channels)))
                    {
                        summary = "the trimmed file doesn't decode to the source's audio up to the loop end";
                        return false;
                    }
                }
                losslessSummary = trimmedPiece + ", not re-encoded";
            }
            if (!reducesQuality)
            {
                outputBytes = lossless;
                summary = losslessSummary;
                return true;
            }
        }

        float quality = reducesQuality ? qualityOverride ?? (sampleRate < lowSampleRateMax ? lowSampleRateQuality : defaultQuality) : bakedVolumeQuality;
        if (!VorbisEncoding.TryEncodeAligned(samples, channels, sampleRate, keptFrames, gain, quality, true, out byte[] encoded, out summary)) return false;

        if (gain == 1 && encoded.Length >= lossless.Length)
        {
            outputBytes = lossless;
            summary = losslessSummary + ", re-encoding wasn't smaller";
            return true;
        }

        var changes = new List<string> { $"re-encoded at quality {quality}" };
        if (gain > 1) changes.Add($"volume x{gain:0.00} baked in");
        if (keptFrames < frameCount) changes.Add(trimmedPiece);
        outputBytes = encoded;
        summary = string.Join(", ", changes);
        return true;
    }
}
