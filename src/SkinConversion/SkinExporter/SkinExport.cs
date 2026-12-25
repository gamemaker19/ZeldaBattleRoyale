using System.Diagnostics;
using System.Security.Cryptography;
using System.Text.Json;
using AudioFileAdjuster;
using SFML.Audio;
using Shared;
using SkinConversion;
using Image = SFML.Graphics.Image;

namespace SkinExporter;

// Exports the skin workspace into assets/skins, the game's own skins: every skin in skins/ except rejected ones, with its voices from
// skin_voices and its conversion (generated.bin) made ahead of time, so neither devs nor players wait on converting hundreds of skins.
// A .zspr is exported as a skin.png, which players can edit in any paint program.
// Only skins whose files changed are copied, and only stale conversions are redone. Skins no longer exported are removed
public class SkinExport
{
    const string exportKind = "skins";
    const string voicesFolderName = "voices";
    public const string EncodeVoiceArg = "--encode-voice";
    // Not .json, so it doesn't look like a skin's file. Records what each encoded voice was made from
    const string voiceManifestFileName = ".voice_export_manifest";
    // Bump when a voice encoding change should encode every voice again
    const int voiceExportVersion = 1;
    // Vorbis VBR quality, like oggenc's -q divided by 10. 6 and up is generally considered indistinguishable from the source, but
    // OggVorbisEncoder comes out far too quiet at 0.6 and 0.7 for 32 kHz and up
    const float voiceQuality = 0.8f;

    public static readonly FolderPath workspaceFolder = PathConstants.FromAppFolder("../../../../../../asset_workspaces/skin_workspace");
    static readonly FolderPath assetsFolder = PathConstants.FromAppFolder("../../../../../../assets");
    static readonly FolderPath exportFolder = assetsFolder.AppendFolder("skins");
    static readonly FolderPath skinsFolder = workspaceFolder.AppendFolder("skins");
    static readonly FolderPath skinVoicesFolder = workspaceFolder.AppendFolder("skin_voices");
    static readonly FilePath rejectedSkinsFilePath = workspaceFolder.AppendFile("rejected_skins.json");

    int exportedCount;
    int updatedCount;
    int convertedCount;
    int removedCount;
    int encodedVoiceCount;
    public List<string> errors = [];
    Lock errorsLock = new();
    // SFML isn't relied on to decode images from several threads at once
    Lock pngDecodeLock = new();

    public bool Run()
    {
        if (!skinsFolder.Exists())
        {
            errors.Add($"The skin workspace's skins weren't found at {skinsFolder.fullPath}");
            return false;
        }
        // Only the skins folder is ever created, so a wrong path can't make a stray assets folder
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
        if (!TryGetPreviewRects(out List<PreviewRect> previewRects)) return false;

        HashSet<string> rejectedNames = rejectedSkinsFilePath.Exists() ? [.. rejectedSkinsFilePath.DeserializeJson<List<string>>()] : [];
        List<FolderPath> skinFolders = skinsFolder.GetFolders().Where(folder => !rejectedNames.Contains(folder.folderName)).ToList();
        foreach (FolderPath voicesSkinFolder in skinVoicesFolder.Exists() ? skinVoicesFolder.GetFolders() : [])
        {
            if (!skinsFolder.AppendFolder(voicesSkinFolder.folderName).Exists())
            {
                Console.WriteLine($"Warning: skin_voices folder '{voicesSkinFolder.folderName}' doesn't match any skin (renamed or misspelled?)");
            }
        }
        if (!CheckVoicesFiles(skinFolders)) return false;

        // Only missing or empty here, so this just creates it with its sentinel
        if (!ExportFolder.GetSentinelFilePath(exportFolder).Exists()) ExportFolder.Clear(exportFolder, exportKind, workspaceFolder);

        SkinConverter converter = SkinData.CreateConverter(out string dataHash);
        var exportedNames = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        Lock exportedNamesLock = new();
        Parallel.ForEach(skinFolders, skinFolder =>
        {
            try
            {
                ExportSkin(skinFolder, converter, dataHash, previewRects);
                lock (exportedNamesLock) exportedNames.Add(skinFolder.folderName);
            }
            catch (Exception e)
            {
                lock (errorsLock) errors.Add($"{skinFolder.folderName}: {e.Message}");
            }
        });

        // Removed or rejected skins, and failed ones, so a stale version never ships
        foreach (FolderPath folder in exportFolder.GetFolders())
        {
            if (exportedNames.Contains(folder.folderName)) continue;
            folder.Delete();
            removedCount++;
            Console.WriteLine($"  {folder.folderName}: removed");
        }
        foreach (FilePath file in exportFolder.GetFiles(false))
        {
            if (!file.fileNameWithExt.Equals(ExportFolder.SentinelFileName, StringComparison.OrdinalIgnoreCase)) file.Delete();
        }

        Console.WriteLine($"Skin export: {exportedCount} skins, {updatedCount} with changed files, {convertedCount} converted, {removedCount} removed, {encodedVoiceCount} voices encoded");
        return errors.Count == 0;
    }

    // The game refuses to launch with a voices.txt that's malformed or names a skin it doesn't have (or one that borrows its own voices),
    // so an export that would ship one fails instead, i.e. after the skin it names is rejected or renamed
    bool CheckVoicesFiles(List<FolderPath> skinFolders)
    {
        HashSet<string> exportedNames = skinFolders.Select(folder => folder.folderName).ToHashSet();
        foreach (string skinName in exportedNames)
        {
            string? voicesSkinName = ReadVoicesSkinName(skinName, out string error);
            if (voicesSkinName == null) errors.Add(error);
            if (voicesSkinName == null || voicesSkinName == "") continue;
            if (!exportedNames.Contains(voicesSkinName))
            {
                errors.Add($"Skin '{skinName}' takes its voices from skin '{voicesSkinName}' (in its voices.txt), which isn't exported (missing, renamed or rejected)");
            }
            // A malformed voices.txt here is reported in its own skin's turn
            else if (ReadVoicesSkinName(voicesSkinName, out _) is string chainedName && chainedName != "")
            {
                errors.Add($"Skin '{skinName}' takes its voices from skin '{voicesSkinName}' (in its voices.txt), which takes its own from skin '{chainedName}'. Point it straight at a skin with its own voices");
            }
        }
        return errors.Count == 0;
    }

    // "" without a voices.txt, null (with error set) for a malformed one
    static string? ReadVoicesSkinName(string skinName, out string error)
    {
        return SkinVoicesFile.Read(skinVoicesFolder.AppendFolder(skinName), out error)?.skinName;
    }

    void ExportSkin(FolderPath skinFolder, SkinConverter converter, string dataHash, List<PreviewRect> previewRects)
    {
        FilePath sourceFilePath = SkinCache.GetSourceFilePath(skinFolder)
            ?? throw new Exception($"has neither {SkinCache.ZsprFileName} nor {SkinCache.PngFileName}");
        FolderPath outputFolder = exportFolder.AppendFolder(skinFolder.folderName);
        outputFolder.CreateIfNotExists();

        byte[] sourceBytes = sourceFilePath.ReadAllBytes();
        byte[] pngBytes = sourceFilePath.ext == "zspr" ? PngEncoder.Encode(new ZSprite(sourceBytes).ToAlttprPng()) : sourceBytes;

        var files = new Dictionary<string, byte[]>(StringComparer.OrdinalIgnoreCase);
        foreach (FilePath file in skinFolder.GetFiles(false))
        {
            if (file.fileNameWithExt.Equals(SkinCache.ZsprFileName, StringComparison.OrdinalIgnoreCase)) continue;
            // Left by debug builds loading a skin from the workspace
            if (file.fileNameWithExt.Equals(SkinCache.GeneratedFileName, StringComparison.OrdinalIgnoreCase)) continue;
            files[file.fileNameWithExt] = file.ReadAllBytes();
        }
        files[SkinCache.PngFileName] = pngBytes;
        bool changed = SyncFiles(files, outputFolder, keepFileName: SkinCache.GeneratedFileName);
        FolderPath sourceVoicesFolder = skinVoicesFolder.AppendFolder(skinFolder.folderName);
        FolderPath outputVoicesFolder = outputFolder.AppendFolder(voicesFolderName);
        if (sourceVoicesFolder.Exists())
        {
            outputVoicesFolder.CreateIfNotExists();
            changed |= SyncVoices(sourceVoicesFolder, outputVoicesFolder);
        }
        else if (outputVoicesFolder.Exists())
        {
            outputVoicesFolder.Delete();
            changed = true;
        }
        // voices/ is the only subfolder exported, so any other is left over from an older export, and would otherwise ship
        foreach (FolderPath folder in outputFolder.GetFolders())
        {
            if (folder.folderName.Equals(voicesFolderName, StringComparison.OrdinalIgnoreCase)) continue;
            folder.Delete();
            changed = true;
        }
        // Keyed to the exported PNG, since that's what the game sees
        string cacheKey = SkinCache.GetCacheKey(dataHash, previewRects, outputFolder.AppendFile(SkinCache.PngFileName), pngBytes);
        SkinCache.TryReadGenerated(outputFolder, cacheKey, false, out RgbaImage? cachedPreview, out _);
        if (cachedPreview == null)
        {
            RgbaImage spritesheet = converter.Convert(DecodePng(pngBytes));
            SkinCache.TryWriteGenerated(outputFolder, cacheKey, SkinCache.CreatePreview(spritesheet, previewRects), spritesheet);
            SkinCache.TryReadGenerated(outputFolder, cacheKey, false, out cachedPreview, out _);
            if (cachedPreview == null) throw new Exception($"its {SkinCache.GeneratedFileName} couldn't be written");
            Interlocked.Increment(ref convertedCount);
        }

        Interlocked.Increment(ref exportedCount);
        if (changed) Interlocked.Increment(ref updatedCount);
    }

    // Like SyncFiles, but each WAV is encoded as an OGG of the same name, a fraction of the size. The manifest records what each WAV's
    // output was made from, so only new or changed WAVs are encoded. True if anything changed
    bool SyncVoices(FolderPath sourceFolder, FolderPath outputFolder)
    {
        FilePath manifestFilePath = outputFolder.AppendFile(voiceManifestFileName);
        VoiceExportManifest oldManifest = ReadVoiceManifest(manifestFilePath);
        var entries = new List<VoiceExportEntry>();
        var outputNames = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        bool changed = false;
        foreach (FilePath sourceFile in sourceFolder.GetFiles(false))
        {
            byte[] bytes = sourceFile.ReadAllBytes();
            string outputName = sourceFile.fileNameWithExt;
            if (sourceFile.ext == "wav")
            {
                string sourceHash = Convert.ToHexString(SHA256.HashData(bytes));
                VoiceExportEntry? entry = oldManifest.entries.Find(entry => entry.sourceName == sourceFile.fileNameWithExt && entry.sourceHash == sourceHash);
                if (entry != null && outputFolder.AppendFile(entry.outputName).Exists())
                {
                    entries.Add(entry);
                    outputName = entry.outputName;
                }
                else
                {
                    outputName = ExportVoice(sourceFile, bytes, outputFolder, out bool failed);
                    // A failed encode is tried again on the next export
                    if (!failed) entries.Add(new VoiceExportEntry { sourceName = sourceFile.fileNameWithExt, sourceHash = sourceHash, outputName = outputName });
                    changed = true;
                }
            }
            else
            {
                FilePath outputFile = outputFolder.AppendFile(outputName);
                if (!outputFile.Exists() || !outputFile.ReadAllBytes().AsSpan().SequenceEqual(bytes))
                {
                    outputFile.WriteAllBytes(bytes);
                    changed = true;
                }
            }
            if (!outputNames.Add(outputName)) throw new Exception($"has two voice files that export as '{outputName}' (i.e. a .wav and .ogg of the same name)");
        }

        if (entries.Count > 0) outputNames.Add(voiceManifestFileName);
        foreach (FilePath outputFile in outputFolder.GetFiles(false))
        {
            if (outputNames.Contains(outputFile.fileNameWithExt)) continue;
            outputFile.Delete();
            changed = true;
        }
        if (entries.Count > 0 && (changed || !manifestFilePath.Exists()))
        {
            JsonHelpers.SerializeToJsonFile(manifestFilePath, new VoiceExportManifest { version = voiceExportVersion, entries = entries });
        }
        return changed;
    }

    // An unreadable or outdated manifest just means every voice is encoded again
    static VoiceExportManifest ReadVoiceManifest(FilePath manifestFilePath)
    {
        if (!manifestFilePath.Exists()) return new();
        try
        {
            VoiceExportManifest? manifest = JsonHelpers.DeserializeJsonFile<VoiceExportManifest>(manifestFilePath);
            if (manifest != null && manifest.version == voiceExportVersion) return manifest;
        }
        catch
        {
        }
        return new();
    }

    // Writes the WAV's OGG, encoded in its own process (see VorbisEncoding), and returns its name. A WAV that fails to encode, or whose
    // OGG wouldn't be smaller, is copied as is
    string ExportVoice(FilePath wav, byte[] wavBytes, FolderPath outputFolder, out bool failed)
    {
        failed = false;
        FilePath ogg = outputFolder.AppendFile(wav.fileNameNoExt + ".ogg");
        string processPath = Environment.ProcessPath!;
        var startInfo = new ProcessStartInfo(processPath) { RedirectStandardOutput = true, RedirectStandardError = true, CreateNoWindow = true };
        // Run as "dotnet SkinExporter.dll", the process is dotnet itself
        if (Path.GetFileNameWithoutExtension(processPath) == "dotnet") startInfo.ArgumentList.Add(typeof(SkinExport).Assembly.Location);
        startInfo.ArgumentList.Add(EncodeVoiceArg);
        startInfo.ArgumentList.Add(wav.fullPath);
        startInfo.ArgumentList.Add(ogg.fullPath);

        using var process = Process.Start(startInfo)!;
        Task<string> errorTask = process.StandardError.ReadToEndAsync();
        string result = process.StandardOutput.ReadToEnd().Trim();
        process.WaitForExit();
        if (process.ExitCode == 0 && result == "encoded")
        {
            Interlocked.Increment(ref encodedVoiceCount);
            return ogg.fileNameWithExt;
        }
        if (process.ExitCode != 0)
        {
            failed = true;
            string error = errorTask.Result.Trim();
            Console.WriteLine($"Warning: voice '{wav.fullPath}' couldn't be encoded, so it's copied as a WAV: {(error.Length > 0 ? error.Split('\n')[0].Trim() : $"exit code {process.ExitCode}")}");
        }
        outputFolder.AppendFile(wav.fileNameWithExt).WriteAllBytes(wavBytes);
        return wav.fileNameWithExt;
    }

    // Run in a child process by ExportVoice. Prints "encoded" if it wrote the OGG, or "not smaller" if the WAV should be copied instead
    public static int EncodeVoice(string wavPath, string oggPath)
    {
        FilePath oggFilePath = new FilePath(oggPath);
        if (!oggFilePath.fullPath.StartsWith(exportFolder.fullPath + "/"))
        {
            Console.Error.WriteLine($"'{oggPath}' isn't in {exportFolder.fullPath}");
            return 1;
        }
        byte[] wavBytes = new FilePath(wavPath).ReadAllBytes();
        using var buffer = new SoundBuffer(wavBytes);
        int channels = (int)buffer.ChannelCount;
        if (!VorbisEncoding.TryEncodeAligned(buffer.Samples, channels, (int)buffer.SampleRate, buffer.Samples.Length / channels, 1, voiceQuality, false, out byte[] encoded, out string error))
        {
            Console.Error.WriteLine(error);
            return 1;
        }
        if (encoded.Length >= wavBytes.Length)
        {
            Console.WriteLine("not smaller");
            return 0;
        }
        oggFilePath.WriteAllBytes(encoded);
        Console.WriteLine("encoded");
        return 0;
    }

    // Makes outputFolder's files match files (names to contents), leaving subfolders and keepFileName alone. True if anything changed
    static bool SyncFiles(Dictionary<string, byte[]> files, FolderPath outputFolder, string? keepFileName)
    {
        bool changed = false;
        foreach (FilePath outputFile in outputFolder.GetFiles(false))
        {
            string name = outputFile.fileNameWithExt;
            if (files.ContainsKey(name) || name.Equals(keepFileName, StringComparison.OrdinalIgnoreCase)) continue;
            outputFile.Delete();
            changed = true;
        }
        foreach ((string name, byte[] bytes) in files)
        {
            FilePath outputFile = outputFolder.AppendFile(name);
            if (outputFile.Exists() && outputFile.ReadAllBytes().AsSpan().SequenceEqual(bytes)) continue;
            outputFile.WriteAllBytes(bytes);
            changed = true;
        }
        return changed;
    }

    // Laid out from the exported char sprites and spritesheet like the game does (see Skin.GetPreviewRects), so the conversions' cache
    // keys match the game's
    bool TryGetPreviewRects(out List<PreviewRect> previewRects)
    {
        previewRects = [];
        FilePath spritesheetFilePath = assetsFolder.AppendFolder(SpriteWorkspace.SpritesheetFolderName).AppendFile("char.png");
        List<FilePath> spriteFilePaths = SkinCache.PreviewSpriteNames
            .Select(name => assetsFolder.AppendFolder(SpriteWorkspace.SpriteFolderName).AppendFile(name + ".json")).ToList();
        if (!ExportedFile.Exists(spritesheetFilePath) || spriteFilePaths.Any(filePath => !ExportedFile.Exists(filePath)))
        {
            errors.Add($"The exported char sprites weren't found in {assetsFolder.fullPath}. Export the sprite workspace first, since skins are converted to match it");
            return false;
        }

        // A PNG's width and height are big endian ints right after its 8 byte signature and the IHDR chunk's length and type
        byte[] pngBytes = ExportedFile.ReadAllBytes(spritesheetFilePath);
        int width = System.Buffers.Binary.BinaryPrimitives.ReadInt32BigEndian(pngBytes.AsSpan(16, 4));
        int height = System.Buffers.Binary.BinaryPrimitives.ReadInt32BigEndian(pngBytes.AsSpan(20, 4));
        previewRects = SkinCache.GetPreviewRects(spriteName =>
        {
            FilePath filePath = spriteFilePaths[Array.IndexOf(SkinCache.PreviewSpriteNames, spriteName)];
            using JsonDocument sprite = JsonDocument.Parse(ExportedFile.ReadAllText(filePath));
            JsonElement rect = sprite.RootElement.GetProperty("frames")[0].GetProperty("rect");
            return new PreviewRect(rect.GetProperty("x1").GetInt32(), rect.GetProperty("y1").GetInt32(), rect.GetProperty("x2").GetInt32(), rect.GetProperty("y2").GetInt32());
        }, width, height);
        return true;
    }

    RgbaImage DecodePng(byte[] pngBytes)
    {
        lock (pngDecodeLock)
        {
            using Image image = new(pngBytes);
            return new RgbaImage((int)image.Size.X, (int)image.Size.Y, image.Pixels);
        }
    }
}

public class VoiceExportManifest
{
    public int version;
    public List<VoiceExportEntry> entries = [];
}

public class VoiceExportEntry
{
    public string sourceName = "";
    public string sourceHash = "";
    public string outputName = "";
}
