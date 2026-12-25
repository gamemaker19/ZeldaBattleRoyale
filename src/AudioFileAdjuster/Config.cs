using System.Diagnostics;
using System.Text;
using Shared;

namespace AudioFileAdjuster;

// Loaded on launch from an INI-like file: "#" or "//" comments, "key = value" scalars, then [list] sections holding one item per line.
// A missing or empty file, a key or section left out of it, or an empty section uses the defaults here
public class Config
{
    public static readonly FilePath filePath = PathConstants.devConfigFolderPath.AppendFile("audio_file_adjuster_config.ini");

    // false = volume normalization (sound grid), true = loop point finder (music list)
    public bool loopFinderMode = false;

    // Skips detecting and trimming silence at the start and end of files on startup. Only done in loop finder mode
    public bool skipAutoTrim = false;

    public List<string> soundFolders = [MusicExport.assetsFolder.AppendFolder("sounds").fullPath, MusicExport.assetsFolder.AppendFolder("voices").fullPath];
    public List<string> loopMusicFolders = [MusicExport.workspaceFolder.fullPath];

    // Problems are reported rather than thrown, so a bad config can still be opened and fixed from the app
    public static Config Load(List<string> problems)
    {
        Config config = new();
        List<string>? currentList = null;
        bool inUnknownSection = false;
        string[] lines = filePath.ReadAllText().Split('\n');
        for (int i = 0; i < lines.Length; i++)
        {
            string line = lines[i].Trim();
            if (line == "" || line.StartsWith('#') || line.StartsWith("//")) continue;

            string lineDesc = $"line {i + 1} of {filePath.fileNameWithExt}";
            if (line.StartsWith('[') && line.EndsWith(']'))
            {
                string section = line[1..^1].Trim();
                currentList = section switch
                {
                    nameof(soundFolders) => config.soundFolders = [],
                    nameof(loopMusicFolders) => config.loopMusicFolders = [],
                    _ => null,
                };
                inUnknownSection = currentList == null;
                if (inUnknownSection) problems.Add($"Ignored unknown section [{section}] on {lineDesc}");
            }
            else if (currentList != null)
            {
                currentList.Add(line);
            }
            else if (!inUnknownSection)
            {
                ParseScalar(config, line, lineDesc, problems);
            }
        }

        Config defaults = new();
        config.soundFolders = GetValidFolders(config.soundFolders, defaults.soundFolders, problems);
        config.loopMusicFolders = GetValidFolders(config.loopMusicFolders, defaults.loopMusicFolders, problems);
        return config;
    }

    static void ParseScalar(Config config, string line, string lineDesc, List<string> problems)
    {
        int equalsIndex = line.IndexOf('=');
        if (equalsIndex < 0)
        {
            problems.Add($"Ignored {lineDesc}, expected key = value: {line}");
            return;
        }

        string key = line[..equalsIndex].Trim();
        string value = line[(equalsIndex + 1)..].Trim();
        if (key != nameof(loopFinderMode) && key != nameof(skipAutoTrim))
        {
            problems.Add($"Ignored unknown key {key} on {lineDesc}");
        }
        else if (!bool.TryParse(value, out bool boolValue))
        {
            problems.Add($"Ignored {key} on {lineDesc}, expected true or false: {value}");
        }
        else if (key == nameof(loopFinderMode)) config.loopFinderMode = boolValue;
        else config.skipAutoTrim = boolValue;
    }

    static List<string> GetValidFolders(List<string> folders, List<string> defaultFolders, List<string> problems)
    {
        if (folders.Count == 0) folders = defaultFolders;
        var validFolders = new List<string>();
        foreach (string folder in folders)
        {
            if (!Path.IsPathFullyQualified(folder)) problems.Add($"Skipped a folder that isn't a full path: {folder}");
            else if (!Directory.Exists(folder)) problems.Add($"Skipped a folder that wasn't found: {folder}");
            else validFolders.Add(folder);
        }
        return validFolders;
    }

    static string GetDefaultFileText()
    {
        Config defaults = new();
        var sb = new StringBuilder();
        sb.AppendLine($"{nameof(loopFinderMode)} = {defaults.loopFinderMode.ToString().ToLowerInvariant()}");
        sb.AppendLine($"{nameof(skipAutoTrim)} = {defaults.skipAutoTrim.ToString().ToLowerInvariant()}");
        sb.AppendLine();
        sb.AppendLine($"[{nameof(soundFolders)}]");
        defaults.soundFolders.ForEach(folder => sb.AppendLine(folder));
        sb.AppendLine();
        sb.AppendLine($"[{nameof(loopMusicFolders)}]");
        defaults.loopMusicFolders.ForEach(folder => sb.AppendLine(folder));
        return sb.ToString();
    }

    public static void OpenInTextEditor()
    {
        if (!filePath.Exists() || new FileInfo(filePath.fullPath).Length == 0)
        {
            filePath.WriteAllText(GetDefaultFileText());
        }

        try
        {
            Process.Start(new ProcessStartInfo { FileName = filePath.fullPath, UseShellExecute = true });
        }
        catch (System.ComponentModel.Win32Exception)
        {
            // No app is associated with .ini
            Process.Start(new ProcessStartInfo { FileName = "notepad.exe", ArgumentList = { filePath.fullPath }, UseShellExecute = false });
        }
    }
}
