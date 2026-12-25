using System.Globalization;
using System.Text.RegularExpressions;

namespace Shared;

// Audio settings are stored as dot separated pieces in file names, i.e. "dungeon.32,545.73,223.v50.ogg" loops from 32.545s
// to 73.223s and plays at 50%. Set with the AudioFileAdjuster tool, which parses them the same way
public static class AudioFileName
{
    // Jingles that play through once and stop. All other music loops, between its loop points if it has them, else the whole track
    public static HashSet<string> playOnceMusicNames = ["victory", "master_sword", "warning", "triforce"];

    static Regex volumePieceRegex = new Regex(@"^v(\d+)$");

    // A volume piece can be anywhere after the name, i.e. "jump.v50.wav" plays at 50%. Stripped before any other dot pieces
    // (loop points, sound variants) are parsed. "dungeon.32,545.73,223.v50" -> "dungeon.32,545.73,223" with volume 0.5.
    // Multiple volume pieces multiply
    public static string StripVolume(string fileNameNoExt, out float volume)
    {
        volume = 1;
        string[] pieces = fileNameNoExt.Split('.');
        List<string> keptPieces = [pieces[0]];
        for (int i = 1; i < pieces.Length; i++)
        {
            var match = volumePieceRegex.Match(pieces[i]);
            if (match.Success) volume *= int.Parse(match.Groups[1].Value) / 100f;
            else keptPieces.Add(pieces[i]);
        }
        return string.Join('.', keptPieces);
    }

    // Loop points are the two numeric pieces right after the name, with comma decimals. Takes a name with its volume stripped
    public static bool TryGetMusicLoopPoints(string fileNameNoVolume, out float startSeconds, out float endSeconds)
    {
        startSeconds = 0;
        endSeconds = 0;
        string[] pieces = fileNameNoVolume.Split('.');
        if (pieces.Length < 3 || !TryParseSeconds(pieces[1], out float start) || !TryParseSeconds(pieces[2], out float end) || end == 0)
        {
            return false;
        }
        startSeconds = start;
        endSeconds = end;
        return true;
    }

    // A name with only a loop start, i.e. "dungeon.32,359", loops back to it at the file's end. The music export makes these
    public static bool TryGetMusicLoopStart(string fileNameNoVolume, out float startSeconds)
    {
        startSeconds = 0;
        string[] pieces = fileNameNoVolume.Split('.');
        return pieces.Length == 2 && TryParseSeconds(pieces[1], out startSeconds);
    }

    static bool TryParseSeconds(string piece, out float seconds)
    {
        return float.TryParse(piece.Replace(',', '.'), NumberStyles.Any, CultureInfo.InvariantCulture, out seconds);
    }
}
