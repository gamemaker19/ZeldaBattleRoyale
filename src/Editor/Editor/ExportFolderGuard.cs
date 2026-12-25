using Shared;
using System.IO;
using System.Windows;

namespace Editor;

// Checks up front, before an export writes anything, that every folder it will wipe is safe to wipe (see ExportFolder)
public static class ExportFolderGuard
{
    static readonly string[] WorkspaceOnlyEntries = [WorkspacePreferences.FileName, "workspace_config.json", MapWorkspace.ScratchSectionFolderName];

    // Where exports go until one is remembered for the workspace. Players have no such folder, so they pick one
#if DEBUG
    public static string defaultAssetsPath => Path.GetFullPath(PathConstants.FromAppFolder("../../../../../../assets").fullPath);
#else
    public static string defaultAssetsPath => "";
#endif

    // Map exports, and the sprite exports of a map's own sprite workspace, go to a folder named after the map workspace,
    // i.e. workspace "oot_workspace" exports to a folder named "oot"
    public static string GetMapExportFolderName(string mapWorkspacePath)
    {
        string name = GetFolderName(mapWorkspacePath);
        if (name.EndsWith("_workspace")) name = name[..^"_workspace".Length];
        return name;
    }

    // The map's own folder, given the folder that holds the maps. "assets" and "custom_assets" hold theirs in "maps"
    public static string GetMapExportPath(string location, string mapName)
    {
        bool isAssetsFolder = GetFolderName(location).ToLowerInvariant() is "assets" or "custom_assets";
        return Path.GetFullPath(isAssetsFolder ? Path.Combine(location, "maps", mapName) : Path.Combine(location, mapName));
    }

    // If path is a map's own folder (one in a "maps" folder, or holding a map export), splits it into the folder that holds it and the map's name
    public static bool TrySplitMapExportPath(string path, out string location, out string mapName)
    {
        location = "";
        mapName = "";
        if (GetNotFullPathError(path) != null) return false;

        string? parentPath = Path.GetDirectoryName(Path.TrimEndingDirectorySeparator(Path.GetFullPath(path)));
        if (parentPath == null) return false;

        bool isMapFolder = GetFolderName(parentPath).Equals("maps", StringComparison.OrdinalIgnoreCase) ||
            ExportFolder.GetSentinelFilePath(FolderPath.New(path).AppendFolder(MapWorkspace.MapSectionFolderName)).Exists();
        if (!isMapFolder) return false;

        location = parentPath;
        mapName = GetFolderName(path);
        return true;
    }

    // The game would load a map exported straight into a folder that holds maps as several broken ones
    public static string? GetMapNameError(string mapName)
    {
        if (string.IsNullOrWhiteSpace(mapName)) return "Enter a map name.";
        if (mapName.IndexOfAny(Path.GetInvalidFileNameChars()) >= 0 || mapName != mapName.Trim() || mapName.EndsWith('.'))
        {
            return $"\"{mapName}\" can't be used as a folder name.";
        }
        return mapName.ToLowerInvariant() is "maps" or "assets" or "custom_assets" ? $"A map can't be named \"{mapName}\", since that's a folder that holds maps." : null;
    }

    // A typed relative path would resolve against the working directory, which depends on how the editor was launched
    public static string? GetNotFullPathError(string folderPath)
    {
        return Path.IsPathFullyQualified(folderPath) ? null : $"Use a full export folder path (i.e. starting with a drive letter), not a relative one:\n{folderPath}";
    }

    public static string GetFolderName(string folderPath)
    {
        return Path.GetFileName(Path.TrimEndingDirectorySeparator(Path.GetFullPath(folderPath)));
    }

    // foldersToClear maps each folder the export wipes to its export kind.
    // workspaceDataFolders are the workspace's own folders, which no wiped folder may overlap
    public static bool CanClear(FolderPath exportFolder, FolderPath workspaceFolder, List<FolderPath> workspaceDataFolders, Dictionary<FolderPath, string> foldersToClear)
    {
        string? error = GetError(exportFolder, workspaceFolder, workspaceDataFolders, foldersToClear);
        if (error != null)
        {
            Prompt.ShowError($"Export to\n{exportFolder.fullPath}\nwas stopped before deleting anything.\n\n{error}");
            return false;
        }

        List<string> otherSources = foldersToClear.Keys
            .Select(ExportFolder.GetSourceWorkspace)
            .OfType<FolderPath>()
            .Where(source => !source.IsSameFolder(workspaceFolder))
            // One that's gone may have been moved or renamed, but it could also be a map someone else shared
            .Select(source => source.Exists() ? source.fullPath : $"{source.fullPath} (no longer exists here)")
            .Distinct(StringComparer.OrdinalIgnoreCase)
            .ToList();
        if (otherSources.Count > 0)
        {
            MessageBoxResult result = Prompt.ShowYesNoQuestion(
                $"This export folder was last exported from a different workspace:\n{string.Join("\n", otherSources)}\n\n" +
                $"You're exporting from:\n{workspaceFolder.fullPath}\n\nReplace it?", "Different workspace", MessageBoxResult.No);
            if (result != MessageBoxResult.Yes) return false;
        }

        return true;
    }

    // Null if every folder can be cleared. Read-only, and public for tests: exports must call CanClear instead, which also asks
    // before replacing another workspace's export
    public static string? GetError(FolderPath exportFolder, FolderPath workspaceFolder, List<FolderPath> workspaceDataFolders, Dictionary<FolderPath, string> foldersToClear)
    {
        string? locationError = GetLocationError(exportFolder, workspaceFolder, workspaceDataFolders, foldersToClear);
        if (locationError != null) return locationError;

        foreach ((FolderPath folderToClear, string kind) in foldersToClear)
        {
            string? error = ExportFolder.GetClearError(folderToClear, kind);
            if (error != null)
            {
                return error + "\n\nIf it really is an old export, empty it yourself and export again.";
            }
        }

        return null;
    }

    // Backstops in case a sentinel ends up somewhere it shouldn't, i.e. an export folder copied somewhere else
    static string? GetLocationError(FolderPath exportFolder, FolderPath workspaceFolder, List<FolderPath> workspaceDataFolders, Dictionary<FolderPath, string> foldersToClear)
    {
        if (exportFolder.IsDriveRoot())
        {
            return "The export folder is a drive root.";
        }

        foreach (Environment.SpecialFolder specialFolder in Enum.GetValues<Environment.SpecialFolder>())
        {
            string specialPath = Environment.GetFolderPath(specialFolder);
            if (specialPath != "" && exportFolder.ContainsOrEquals(FolderPath.New(specialPath)))
            {
                return $"The export folder is or contains the system folder {specialPath}.";
            }
        }

        foreach (string entry in WorkspaceOnlyEntries)
        {
            if (Path.Exists(exportFolder.fullPath + "/" + entry))
            {
                return $"The export folder looks like a workspace, since it has {entry}.";
            }
        }

        foreach (FolderPath folderToClear in foldersToClear.Keys)
        {
            if (folderToClear.ContainsOrEquals(workspaceFolder) || workspaceDataFolders.Any(folderToClear.Overlaps))
            {
                return $"It would delete files in your workspace\n{workspaceFolder.fullPath}";
            }
        }

        return null;
    }
}
