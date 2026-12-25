namespace AudioFileAdjuster;

public static class FileHelpers
{
    public static List<SoundEntry> LoadSounds(List<string> folders)
    {
        return GetAudioFiles(folders).Select(file => new SoundEntry(file)).ToList();
    }

    // Returns null if the user declined auto-trim, in which case the program should quit
    public static List<MusicEntry>? LoadMusic(List<string> folders, bool autoTrim)
    {
        List<DecodedMusic> tracks = DecodedMusic.DecodeAll(GetAudioFiles(folders));
        if (autoTrim && !AutoTrim.Run(tracks)) return null;
        return tracks.Select(track => new MusicEntry(track.path, track.waveformPeaks)).ToList();
    }

    public static List<string> GetAudioFiles(List<string> folders)
    {
        var files = new List<string>();
        foreach (string folder in folders)
        {
            if (!Directory.Exists(folder))
            {
                throw new DirectoryNotFoundException($"Configured audio folder not found: {folder}");
            }

            files.AddRange(Directory.EnumerateFiles(folder)
                .Where(IsAudioFile)
                .Order(StringComparer.OrdinalIgnoreCase));
        }
        return files;
    }

    static bool IsAudioFile(string path)
    {
        string ext = Path.GetExtension(path);
        return ext.Equals(".ogg", StringComparison.OrdinalIgnoreCase) || ext.Equals(".wav", StringComparison.OrdinalIgnoreCase);
    }
}
