namespace SkinConversion;

using Shared;

// A skin's voices folder can hold a voices.txt: lines of "key: value", with # starting a comment line.
// - "skin: Mario (Classic)" borrows any voice this skin doesn't have from that skin folder
// - "rage: pull, bombos" plays this folder's rage files (variants included) for those voices. rage can be a voice itself or any other name
// A voice's own file beats a shared one, which beats a borrowed one. Read by the game and checked by the skin export
public class SkinVoicesFile
{
    public const string FileName = "voices.txt";
    const string skinKey = "skin";

    // "" for none
    public string skinName = "";
    public Dictionary<string, string> soundNamesByVoice = [];

    // Empty without a voices.txt, or null with error set if it's malformed
    public static SkinVoicesFile? Read(FolderPath voicesFolderPath, out string error)
    {
        error = "";
        var voicesFile = new SkinVoicesFile();
        FilePath filePath = voicesFolderPath.AppendFile(FileName);
        if (!filePath.Exists()) return voicesFile;

        HashSet<string> soundNames = GetVoiceFiles(voicesFolderPath).Select(GetSoundName).ToHashSet();
        foreach (string rawLine in filePath.ReadAllText().Split('\n'))
        {
            string line = rawLine.Trim();
            if (line == "" || line.StartsWith('#')) continue;
            string? lineError = voicesFile.ReadLine(line, soundNames);
            if (lineError != null)
            {
                error = $"'{filePath.fullPath}' {lineError}: '{line}'";
                return null;
            }
        }
        return voicesFile;
    }

    string? ReadLine(string line, HashSet<string> soundNames)
    {
        int colonIndex = line.IndexOf(':');
        if (colonIndex == -1) return "has a line that isn't \"skin: <skin folder name>\" or \"<sound name>: <voice>, <voice>\"";
        string key = line[..colonIndex].Trim();
        string value = line[(colonIndex + 1)..].Trim();
        if (key == skinKey)
        {
            if (value == "") return "has a skin line with no skin folder name";
            skinName = value;
            return null;
        }

        if (!soundNames.Contains(key)) return $"shares a sound '{key}' that has no .wav or .ogg file in the same folder";
        string[] voices = value.Split(',', StringSplitOptions.TrimEntries | StringSplitOptions.RemoveEmptyEntries);
        if (voices.Length == 0) return "has a line with no voices to share the sound with";
        foreach (string voice in voices)
        {
            if (!soundNamesByVoice.TryAdd(voice, key)) return $"gives the voice '{voice}' a sound more than once";
        }
        return null;
    }

    public static List<FilePath> GetVoiceFiles(FolderPath voicesFolderPath)
    {
        return voicesFolderPath.GetFiles(false, "wav", "ogg");
    }

    // Without the volume or variant number, i.e. "hurt" for "hurt.2.v80.wav"
    public static string GetSoundName(FilePath filePath)
    {
        string name = AudioFileName.StripVolume(filePath.fileNameNoExt, out _);
        int dotIndex = name.LastIndexOf('.');
        return dotIndex != -1 && dotIndex < name.Length - 1 && name[(dotIndex + 1)..].All(char.IsDigit) ? name[..dotIndex] : name;
    }
}
