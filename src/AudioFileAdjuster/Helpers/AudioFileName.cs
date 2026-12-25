using System.Globalization;

namespace AudioFileAdjuster;

// Builds file names for renames. Parses them with Shared.AudioFileName, like the engine:
// "dungeon.32,545.73,223.v50.ogg" = loop from 32.545s to 73.223s, played at 50% volume
public class AudioFileName
{
    // Every piece except volume ones, so other pieces (i.e. a skin's ".2" sound variants) survive a rename untouched
    public List<string> pieces;
    public int volumePercent = 100;
    public string extension;

    public AudioFileName(string fileName)
    {
        extension = Path.GetExtension(fileName);
        string fileNameNoVolume = Shared.AudioFileName.StripVolume(Path.GetFileNameWithoutExtension(fileName), out float volume);
        pieces = [.. fileNameNoVolume.Split('.')];
        volumePercent = (int)MathF.Round(volume * 100);
    }

    public string Build()
    {
        string volumePiece = volumePercent != 100 ? $".v{volumePercent}" : "";
        return string.Join('.', pieces) + volumePiece + extension;
    }

    public bool TryGetLoopPoints(out float startSeconds, out float endSeconds)
    {
        return Shared.AudioFileName.TryGetMusicLoopPoints(string.Join('.', pieces), out startSeconds, out endSeconds);
    }

    public void SetLoopPoints(float startSeconds, float endSeconds)
    {
        if (TryGetLoopPoints(out _, out _)) pieces.RemoveRange(1, 2);
        pieces.InsertRange(1, [FormatSeconds(startSeconds), FormatSeconds(endSeconds)]);
    }

    static string FormatSeconds(float seconds)
    {
        if (seconds == 0) return "0";
        return seconds.ToString("0.000", CultureInfo.InvariantCulture).Replace('.', ',');
    }
}
