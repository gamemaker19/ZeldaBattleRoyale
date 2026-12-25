using Shared;
using System.Text.Json.Nodes;

namespace MapEditorTests;

// Loading a workspace file and saving it again must give back the same file, or a save could silently drop data.
// Reads the repo's own workspaces and never writes to them
[TestClass]
[TestCategory("Integration")]
public class WorkspaceRoundTripTests
{
    static readonly FolderPath workspacesFolder = FindWorkspacesFolder();
    static readonly FolderPath mapWorkspacesFolder = workspacesFolder.AppendFolder("map_workspaces");

    [TestMethod]
    public void Test_MapSectionsRoundTrip()
    {
        AssertRoundTrips(GetMapWorkspaces().SelectMany(w => w.mapSectionFolderPath.GetFiles(true, "json").Concat(w.scratchSectionFolderPath.GetFiles(true, "json"))),
            json => JsonHelpers.SerializeToJson(JsonHelpers.DeserializeJson<MapSectionModel>(json)));
    }

    [TestMethod]
    public void Test_TilesetsRoundTrip()
    {
        AssertRoundTrips(GetMapWorkspaces().Select(w => w.tilesetFilePath),
            json => JsonHelpers.SerializeToJson(JsonHelpers.DeserializeJson<Dictionary<int, Tile>>(json)));
    }

    [TestMethod]
    public void Test_TileAnimationsAndClumpsRoundTrip()
    {
        AssertRoundTrips(GetMapWorkspaces().Select(w => w.tileAnimationFilePath),
            json => JsonHelpers.SerializeToJson(JsonHelpers.DeserializeJson<List<TileAnimationModel>>(json)));
        AssertRoundTrips(GetMapWorkspaces().Select(w => w.tileClumpFilePath),
            json => JsonHelpers.SerializeToJson(JsonHelpers.DeserializeJson<List<TileClumpModel>>(json)));
    }

    [TestMethod]
    public void Test_SpritesRoundTrip()
    {
        // Map workspaces can hold their own sprite workspace, i.e. oot_workspace/sprite_workspace
        List<FilePath> spriteFiles = workspacesFolder.GetFolders()
            .Concat(mapWorkspacesFolder.GetFolders().SelectMany(folder => folder.GetFolders()))
            .Select(folder => folder.AppendFolder(SpriteWorkspace.SpriteFolderName))
            .Where(folder => folder.Exists())
            .SelectMany(folder => folder.GetFiles(true, "json"))
            .ToList();

        AssertRoundTrips(spriteFiles, json => JsonHelpers.SerializeToJson(JsonHelpers.DeserializeJson<SpriteModel>(json)));
    }

    static void AssertRoundTrips(IEnumerable<FilePath> filePaths, Func<string, string> roundTrip)
    {
        List<FilePath> files = filePaths.Where(f => f.Exists()).ToList();
        Assert.IsNotEmpty(files);

        List<string> changedFiles = [];
        HashSet<string> changedProperties = [];
        foreach (FilePath filePath in files)
        {
            string original = Normalize(filePath.ReadAllText());
            string saved = Normalize(roundTrip(original));
            if (saved != original)
            {
                changedFiles.Add(filePath.fullPath);
                CollectChangedProperties(JsonNode.Parse(original), JsonNode.Parse(saved), "", changedProperties);
            }
        }

        Assert.IsEmpty(changedFiles, $"{changedFiles.Count} of {files.Count} files change when loaded and saved again.\n" +
            $"Changed properties: {string.Join(", ", changedProperties.Order())}\n{string.Join("\n", changedFiles.Take(10))}");
    }

    // Records each differing property by name (array indexes dropped), i.e. "frames[].zIndex", or the whole value if formatting alone differs
    static void CollectChangedProperties(JsonNode? original, JsonNode? saved, string path, HashSet<string> changedProperties)
    {
        if (original is JsonObject originalObject && saved is JsonObject savedObject)
        {
            foreach (string key in originalObject.Select(p => p.Key).Union(savedObject.Select(p => p.Key)))
            {
                string childPath = path == "" ? key : path + "." + key;
                if (!originalObject.ContainsKey(key)) changedProperties.Add(childPath + " (added on save)");
                else if (!savedObject.ContainsKey(key)) changedProperties.Add(childPath + " (dropped on save)");
                else CollectChangedProperties(originalObject[key], savedObject[key], childPath, changedProperties);
            }
        }
        else if (original is JsonArray originalArray && saved is JsonArray savedArray && originalArray.Count == savedArray.Count)
        {
            for (int i = 0; i < originalArray.Count; i++)
            {
                CollectChangedProperties(originalArray[i], savedArray[i], path + "[]", changedProperties);
            }
        }
        else if (!JsonNode.DeepEquals(original, saved))
        {
            changedProperties.Add((path == "" ? "(file)" : path) + " (value changed)");
        }
    }

    static string Normalize(string json) => json.TrimStart('﻿').Replace("\r\n", "\n").TrimEnd();

    static List<MapWorkspace> GetMapWorkspaces()
    {
        List<MapWorkspace> workspaces = mapWorkspacesFolder.GetFolders()
            .Select(folder => new MapWorkspace(folder.fullPath))
            .ToList();
        Assert.IsNotEmpty(workspaces);
        return workspaces;
    }

    // Walks up from the test binaries to the repo root, rather than trusting the working directory
    static FolderPath FindWorkspacesFolder()
    {
        DirectoryInfo? dir = new(PathConstants.appFolderPath.fullPath);
        while (dir != null)
        {
            if (File.Exists(Path.Combine(dir.FullName, "AGENTS.md")) && Directory.Exists(Path.Combine(dir.FullName, "asset_workspaces")))
            {
                return FolderPath.New(Path.Combine(dir.FullName, "asset_workspaces"));
            }
            dir = dir.Parent;
        }
        throw new InvalidOperationException("Could not find the repo's asset_workspaces folder above " + PathConstants.appFolderPath.fullPath);
    }
}
