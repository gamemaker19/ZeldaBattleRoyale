using SFML.Audio;

namespace AudioFileAdjuster;

// Trims silence off the start and end of the audio files on disk, after the user confirms
public static class AutoTrim
{
    const int maxListedFiles = 15;

    // Returns false if the user declined, in which case the program should quit
    // Trimmed tracks are replaced in the list with their trimmed versions
    public static bool Run(List<DecodedMusic> tracks)
    {
        List<int> toTrim = Enumerable.Range(0, tracks.Count)
            .Where(i => tracks[i].silenceStartFrames > 0 || tracks[i].silenceEndFrames > 0)
            .ToList();
        if (toTrim.Count == 0) return true;

        var lines = toTrim.Take(maxListedFiles)
            .Select(i => tracks[i])
            .Select(file => $"  {Path.GetFileName(file.path)}  (start {file.silenceStartFrames / (float)file.sampleRate:0.000}s, end {file.silenceEndFrames / (float)file.sampleRate:0.000}s)")
            .ToList();
        if (toTrim.Count > maxListedFiles) lines.Add($"  ...and {toTrim.Count - maxListedFiles} more");
        string message = $"{toTrim.Count} files have silence at the start or end to trim:\n\n{string.Join('\n', lines)}\n\n"
            + "Trimming overwrites them on disk now (OGGs get re-encoded). Loop points in names are shifted to match.\nDeclining quits.";
        if (Popup.Show(message, "Trim", "Quit") != 0) return false;

        List<string> trimmedPaths = toTrim.Select(i => Trim(tracks[i].path, tracks[i].silenceStartFrames, tracks[i].silenceEndFrames)).ToList();
        List<DecodedMusic> trimmedTracks = DecodedMusic.DecodeAll(trimmedPaths);
        for (int i = 0; i < toTrim.Count; i++)
        {
            tracks[toTrim[i]] = trimmedTracks[i];
        }
        return true;
    }

    // Returns the trimmed file's path, which changes when loop points in its name shift
    static string Trim(string path, int startFrames, int endFrames)
    {
        using var buffer = new SoundBuffer(path);
        int channels = (int)buffer.ChannelCount;
        short[] samples = buffer.Samples;
        int frameCount = samples.Length / channels;
        short[] trimmed = samples[(startFrames * channels)..((frameCount - endFrames) * channels)];
        AudioHelpers.OverwriteAudioFile(path, trimmed, buffer.ChannelCount, buffer.SampleRate);

        var fileName = new AudioFileName(Path.GetFileName(path));
        if (!fileName.TryGetLoopPoints(out float loopStart, out float loopEnd)) return path;
        float trimmedStartSeconds = startFrames / (float)buffer.SampleRate;
        float durationSeconds = trimmed.Length / channels / (float)buffer.SampleRate;
        fileName.SetLoopPoints(Math.Max(0, loopStart - trimmedStartSeconds), Math.Min(loopEnd - trimmedStartSeconds, durationSeconds));
        string newPath = Path.Combine(Path.GetDirectoryName(path)!, fileName.Build());
        if (newPath != path) File.Move(path, newPath);
        return newPath;
    }
}
