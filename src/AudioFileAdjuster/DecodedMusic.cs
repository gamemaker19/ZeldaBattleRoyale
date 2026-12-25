using SFML.Audio;

namespace AudioFileAdjuster;

// What loop finder mode needs from a track's decoded audio. Each track is decoded once on startup, in parallel, and its
// samples dropped right after, since holding every decoded track at once would take gigabytes
public class DecodedMusic
{
    public string path;
    public uint sampleRate;
    public int silenceStartFrames;
    public int silenceEndFrames;
    public float[] waveformPeaks;

    DecodedMusic(string path)
    {
        this.path = path;
        using var buffer = new SoundBuffer(path);
        sampleRate = buffer.SampleRate;
        short[] samples = buffer.Samples;
        (silenceStartFrames, silenceEndFrames) = AudioHelpers.FindSilence(samples, buffer.ChannelCount, sampleRate);
        waveformPeaks = MusicEntry.ComputePeaks(samples);
    }

    public static List<DecodedMusic> DecodeAll(List<string> paths)
    {
        var decoded = new DecodedMusic[paths.Count];
        Parallel.For(0, paths.Count, i => decoded[i] = new DecodedMusic(paths[i]));
        return decoded.ToList();
    }
}
