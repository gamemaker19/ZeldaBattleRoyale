using System.IO;

namespace Shared;

public record ExportSentinel
{
    public string kind = "";
    // Relative to the folder holding the sentinel, so it still matches after the repo moves or is cloned
    public string sourceWorkspace = "";
}

// Folders an editor export wipes and rewrites. Each holds a sentinel file marking it as safe to wipe. The editors only ever
// wipe a folder that has a sentinel of the right kind, or one that's empty or missing
public static class ExportFolder
{
    // Not .json, since the engine and workspaces load files by extension and must not pick this up
    public const string SentinelFileName = ".editor_export";

    public static FilePath GetSentinelFilePath(FolderPath folder) => folder.AppendFile(SentinelFileName);

    // Null if the folder can be wiped as this kind
    public static string? GetClearError(FolderPath folder, string kind)
    {
        if (File.Exists(folder.fullPath)) return $"{folder.fullPath} should be an export folder, but it's a file.";
        if (!folder.Exists() || folder.IsEmpty()) return null;
        if (!TryReadSentinel(folder, out ExportSentinel? sentinel))
        {
            return $"{folder.fullPath} would be deleted, but it has no readable {SentinelFileName} file marking it as an editor export.";
        }
        if (sentinel.kind != kind)
        {
            return $"{folder.fullPath} would be deleted as a {kind} export, but its {SentinelFileName} says it's a {sentinel.kind} export.";
        }
        return null;
    }

    // The workspace a folder was exported from, or null if unknown
    public static FolderPath? GetSourceWorkspace(FolderPath folder)
    {
        if (!TryReadSentinel(folder, out ExportSentinel? sentinel) || sentinel.sourceWorkspace == "") return null;
        return FolderPath.New(Path.GetFullPath(Path.Combine(folder.fullPath, sentinel.sourceWorkspace)));
    }

    // Wipes the folder, then recreates it with a fresh sentinel unless recreate is false. Throws without deleting anything if
    // the folder isn't safe to wipe. The sentinel is written before any export files so a crashed export is still recognized
    public static void Clear(FolderPath folder, string kind, FolderPath sourceWorkspace, bool recreate = true)
    {
        string? error = GetClearError(folder, kind);
        if (error != null) throw new InvalidOperationException(error);

        // The sentinel goes last, so if a locked file stops this partway the folder is still recognized as an export next time
        if (folder.Exists())
        {
            foreach (FolderPath subfolder in folder.GetFolders())
            {
                subfolder.Delete();
            }
            foreach (FilePath file in folder.GetFiles())
            {
                if (!file.fileNameWithExt.Equals(SentinelFileName, StringComparison.OrdinalIgnoreCase)) file.Delete();
            }
        }

        if (recreate)
        {
            folder.CreateIfNotExists();
            Stamp(folder, kind, sourceWorkspace);
        }
        else
        {
            folder.Delete();
        }
    }

    static void Stamp(FolderPath folder, string kind, FolderPath sourceWorkspace)
    {
        string relativeSource = Path.GetRelativePath(Path.GetFullPath(folder.fullPath), Path.GetFullPath(sourceWorkspace.fullPath)).Replace('\\', '/');
        JsonHelpers.SerializeToJsonFile(GetSentinelFilePath(folder), new ExportSentinel { kind = kind, sourceWorkspace = relativeSource });
    }

    static bool TryReadSentinel(FolderPath folder, [System.Diagnostics.CodeAnalysis.NotNullWhen(true)] out ExportSentinel? sentinel)
    {
        sentinel = null;
        FilePath sentinelFilePath = GetSentinelFilePath(folder);
        if (!sentinelFilePath.Exists()) return false;
        try
        {
            sentinel = JsonHelpers.DeserializeJsonFile<ExportSentinel>(sentinelFilePath);
            return sentinel != null;
        }
        catch
        {
            return false;
        }
    }
}
