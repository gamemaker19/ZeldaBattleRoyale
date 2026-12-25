using System.Diagnostics;
using System.Globalization;
using System.Security.Cryptography;
using Shared;

namespace AudioFileAdjuster;

public class MusicExportManifest
{
    public int version;
    public List<MusicExportManifestEntry> entries = [];
}

public class MusicExportManifestEntry
{
    public string sourceName = "";
    public string sourceHash = "";
    public bool reducesQuality;
    public float? qualityOverride;
    public string outputName = "";
}

// Exports the music workspace into assets/music, the game's copy, encoding each track with MusicEncoder. A manifest in the export
// records what each output was made from, so only tracks whose source or quality changed are encoded again
public class MusicExport
{
    // Bump when a MusicEncoder change should re-encode every track
    const int version = 4;
    const string exportKind = "game_music";
    // Not .json, like the export sentinel
    const string manifestFileName = ".music_export_manifest";
    const string exportArg = "--export-music";
    const string trackArg = "--export-music-track";
    const string qualityArg = "--quality";
    const string usage = $"Usage: {exportArg} [{qualityArg} <-0.1 to 1>]";

    public static readonly FolderPath workspaceFolder = PathConstants.FromAppFolder("../../../../../asset_workspaces/music_workspace");
    public static readonly FolderPath assetsFolder = PathConstants.FromAppFolder("../../../../../assets");
    public static readonly FolderPath exportFolder = assetsFolder.AppendFolder("music");

    float? qualityOverride;
    // Called from worker threads
    Action<string> log;
    int trackCount;
    int doneCount;
    int encodedCount;
    int unchangedCount;
    int removedCount;
    List<string> errors = [];
    Lock errorsLock = new();

    public MusicExport(float? qualityOverride, Action<string> log)
    {
        this.qualityOverride = qualityOverride;
        this.log = log;
    }

    public string GetProgress()
    {
        return $"{Volatile.Read(ref doneCount)}/{Volatile.Read(ref trackCount)}";
    }

    string GetSummary()
    {
        return $"Music export: {encodedCount} encoded, {unchangedCount} unchanged, {removedCount} removed";
    }

    public string GetReport()
    {
        string report = GetSummary();
        if (errors.Count > 0) report += $"\n\n{errors.Count} failed:\n" + string.Join('\n', errors);
        return report;
    }

    public bool Run()
    {
        if (!workspaceFolder.Exists())
        {
            errors.Add($"The music workspace wasn't found at {workspaceFolder.fullPath}");
            return false;
        }
        // Only the music folder is ever created, so a wrong path can't make a stray assets folder
        if (!assetsFolder.Exists())
        {
            errors.Add($"The assets folder wasn't found at {assetsFolder.fullPath}");
            return false;
        }
        string? clearError = ExportFolder.GetClearError(exportFolder, exportKind);
        if (clearError != null)
        {
            errors.Add(clearError + " Move it aside and export again.");
            return false;
        }

        MusicExportManifest oldManifest = ReadManifest();
        // Only missing or empty here, so this just creates it with its sentinel
        if (!ExportFolder.GetSentinelFilePath(exportFolder).Exists()) ExportFolder.Clear(exportFolder, exportKind, workspaceFolder);

        // Only files directly in the folder, like the engine loads them
        List<FilePath> sources = workspaceFolder.GetFiles(false);
        Volatile.Write(ref trackCount, sources.Count);
        var newEntries = new MusicExportManifestEntry?[sources.Count];
        Parallel.For(0, sources.Count, i =>
        {
            newEntries[i] = ExportTrack(sources[i], oldManifest);
            Interlocked.Increment(ref doneCount);
        });
        List<MusicExportManifestEntry> entries = newEntries.OfType<MusicExportManifestEntry>().ToList();
        JsonHelpers.SerializeToJsonFile(exportFolder.AppendFile(manifestFileName), new MusicExportManifest { version = version, entries = entries });

        // Outputs of deleted, renamed or failed tracks
        var outputNames = entries.Select(entry => entry.outputName).ToHashSet(StringComparer.OrdinalIgnoreCase);
        foreach (FilePath file in exportFolder.GetFiles(false))
        {
            string name = file.fileNameWithExt;
            if (outputNames.Contains(name) || name.Equals(manifestFileName, StringComparison.OrdinalIgnoreCase) ||
                name.Equals(ExportFolder.SentinelFileName, StringComparison.OrdinalIgnoreCase))
            {
                continue;
            }
            file.Delete();
            removedCount++;
            log($"  {name}: removed");
        }

        log(GetSummary());
        return errors.Count == 0;
    }

    // An unreadable or outdated manifest just means every track is encoded again
    static MusicExportManifest ReadManifest()
    {
        FilePath manifestFilePath = exportFolder.AppendFile(manifestFileName);
        if (!manifestFilePath.Exists()) return new();
        try
        {
            MusicExportManifest? manifest = JsonHelpers.DeserializeJsonFile<MusicExportManifest>(manifestFilePath);
            if (manifest != null && manifest.version == version) return manifest;
        }
        catch
        {
        }
        return new();
    }

    MusicExportManifestEntry? ExportTrack(FilePath source, MusicExportManifest oldManifest)
    {
        string sourceName = source.fileNameWithExt;
        byte[] sourceBytes = source.ReadAllBytes();
        string sourceHash = Convert.ToHexString(SHA256.HashData(sourceBytes));
        bool reducesQuality = MusicEncoder.ReducesQuality(sourceName);
        MusicExportManifestEntry? oldEntry = oldManifest.entries.Find(entry =>
            entry.sourceName == sourceName && entry.sourceHash == sourceHash && entry.reducesQuality == reducesQuality &&
            entry.qualityOverride == qualityOverride);
        if (oldEntry != null && exportFolder.AppendFile(oldEntry.outputName).Exists())
        {
            Interlocked.Increment(ref unchangedCount);
            return oldEntry;
        }

        string outputName = sourceName;
        string summary = "copied, not an OGG";
        if (source.ext == "ogg")
        {
            if (!TryEncodeInChildProcess(source, out outputName, out summary))
            {
                lock (errorsLock) errors.Add($"{sourceName}: {summary}");
                return null;
            }
        }
        else
        {
            exportFolder.AppendFile(outputName).WriteAllBytes(sourceBytes);
        }

        long outputLength = exportFolder.AppendFile(outputName).ReadAllBytes().Length;
        Interlocked.Increment(ref encodedCount);
        log($"  {outputName}: {FormatSize(sourceBytes.Length)} -> {FormatSize(outputLength)}, {summary}");
        return new MusicExportManifestEntry { sourceName = sourceName, sourceHash = sourceHash, reducesQuality = reducesQuality, qualityOverride = qualityOverride, outputName = outputName };
    }

    // OggVorbisEncoder changes its static setup templates while encoding, so an encode can crash (or differ) depending on the
    // tracks encoded before it in the same process. Each track gets its own process, which runs EncodeTrack
    bool TryEncodeInChildProcess(FilePath source, out string outputName, out string summary)
    {
        ProcessStartInfo startInfo = Program.GetStartSelfInfo();
        startInfo.RedirectStandardOutput = true;
        startInfo.RedirectStandardError = true;
        startInfo.CreateNoWindow = true;
        startInfo.ArgumentList.Add(trackArg);
        startInfo.ArgumentList.Add(source.fullPath);
        if (qualityOverride != null)
        {
            startInfo.ArgumentList.Add(qualityArg);
            startInfo.ArgumentList.Add(qualityOverride.Value.ToString(CultureInfo.InvariantCulture));
        }

        using var process = Process.Start(startInfo)!;
        Task<string> errorTask = process.StandardError.ReadToEndAsync();
        string result = process.StandardOutput.ReadToEnd().Trim();
        process.WaitForExit();
        string error = errorTask.Result.Trim();

        outputName = "";
        string[] resultParts = result.Split('\t', 2);
        if (process.ExitCode != 0 || resultParts.Length != 2)
        {
            summary = error.Length > 0 ? error.Split('\n')[0].Trim() : $"failed with exit code {process.ExitCode}";
            return false;
        }
        outputName = resultParts[0];
        summary = resultParts[1];
        return true;
    }

    // Prints the output name and summary for TryEncodeInChildProcess
    static bool EncodeTrack(FilePath source, float? qualityOverride)
    {
        if (!new MusicEncoder(qualityOverride).TryEncode(source.fileNameWithExt, source.ReadAllBytes(), out string outputName, out byte[] outputBytes, out string summary))
        {
            Console.Error.WriteLine(summary);
            return false;
        }
        exportFolder.AppendFile(outputName).WriteAllBytes(outputBytes);
        Console.WriteLine($"{outputName}\t{summary}");
        return true;
    }

    // A non-ok result's errors are printed. --quality replaces the default qualities for every track, i.e. to compare by ear
    public static int RunCommandLine(string[] args)
    {
        List<string> rest = args.Skip(1).ToList();
        float? qualityOverride = null;
        int qualityIndex = rest.IndexOf(qualityArg);
        if (qualityIndex != -1)
        {
            if (qualityIndex + 1 >= rest.Count || !float.TryParse(rest[qualityIndex + 1], NumberStyles.Float, CultureInfo.InvariantCulture, out float quality) ||
                quality < -0.1f || quality > 1)
            {
                Console.Error.WriteLine($"{qualityArg} needs a number from -0.1 to 1");
                return 1;
            }
            qualityOverride = quality;
            rest.RemoveRange(qualityIndex, 2);
        }

        if (args.Length > 0 && args[0] == trackArg && rest.Count == 1)
        {
            return EncodeTrack(new FilePath(rest[0]), qualityOverride) ? 0 : 1;
        }
        if (args.Length == 0 || args[0] != exportArg || rest.Count != 0)
        {
            Console.Error.WriteLine(usage);
            return 1;
        }

        var export = new MusicExport(qualityOverride, Console.WriteLine);
        bool success = export.Run();
        foreach (string error in export.errors)
        {
            Console.Error.WriteLine("Error: " + error);
        }
        return success ? 0 : 1;
    }

    static string FormatSize(long bytes)
    {
        return $"{bytes / 1024f / 1024f:0.00} MB";
    }
}
