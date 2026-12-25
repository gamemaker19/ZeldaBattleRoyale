using Editor;
using Shared;

namespace MapEditorTests;

// Exports wipe the folders they own, so these pin down the rules that stop them wiping the wrong one.
// Every test works in its own new folder under the system temp folder, never anything that could hold user files
[TestClass]
[TestCategory("Integration")]
public class ExportFolderSafetyTests
{
    const string Kind = "map_sections";

    static readonly FolderPath testsFolder = FolderPath.New(Path.GetTempPath()).AppendFolder("Royale2DEditorTests");

    FolderPath testRoot = null!;
    bool createdTestRoot;
    FolderPath workspace = null!;
    FolderPath exportFolder = null!;
    FolderPath ownedFolder = null!;

    [TestInitialize]
    public void Setup()
    {
        testRoot = testsFolder.AppendFolder(Guid.NewGuid().ToString("N"));
        Assert.IsFalse(testRoot.Exists());
        testRoot.CreateIfNotExists();
        createdTestRoot = true;

        workspace = testRoot.AppendFolder("test_workspace");
        workspace.AppendFolder(MapWorkspace.MapSectionFolderName).CreateIfNotExists();
        exportFolder = testRoot.AppendFolder("test");
        exportFolder.CreateIfNotExists();
        ownedFolder = exportFolder.AppendFolder(Kind);
    }

    [TestCleanup]
    public void Cleanup()
    {
        // Only ever delete the folder this test made, which sits directly in the tests folder under temp
        if (createdTestRoot && FolderPath.New(Path.GetDirectoryName(testRoot.fullPath)!).IsSameFolder(testsFolder))
        {
            testRoot.Delete();
        }
    }

    [TestMethod]
    public void Test_MissingOrEmptyFolderCanBeCleared()
    {
        Assert.IsNull(ExportFolder.GetClearError(ownedFolder, Kind));

        ownedFolder.CreateIfNotExists();
        Assert.IsNull(ExportFolder.GetClearError(ownedFolder, Kind));
    }

    [TestMethod]
    public void Test_FolderWithFilesButNoSentinelIsRefused()
    {
        ownedFolder.CreateIfNotExists();
        FilePath userFile = ownedFolder.AppendFile("my_notes.txt");
        userFile.WriteAllText("keep me");

        Assert.IsNotNull(ExportFolder.GetClearError(ownedFolder, Kind));
        Assert.ThrowsExactly<InvalidOperationException>(() => ExportFolder.Clear(ownedFolder, Kind, workspace));
        Assert.IsTrue(userFile.Exists());
    }

    [TestMethod]
    public void Test_SentinelOfAnotherKindIsRefused()
    {
        ExportFolder.Clear(ownedFolder, "sprites", workspace);
        FilePath exportedFile = ownedFolder.AppendFile("sprite.json");
        exportedFile.WriteAllText("{}");

        Assert.IsNotNull(ExportFolder.GetClearError(ownedFolder, Kind));
        Assert.ThrowsExactly<InvalidOperationException>(() => ExportFolder.Clear(ownedFolder, Kind, workspace));
        Assert.IsTrue(exportedFile.Exists());
    }

    [TestMethod]
    public void Test_UnreadableSentinelIsRefused()
    {
        ownedFolder.CreateIfNotExists();
        ExportFolder.GetSentinelFilePath(ownedFolder).WriteAllText("not json");
        ownedFolder.AppendFile("section.json").WriteAllText("{}");

        Assert.IsNotNull(ExportFolder.GetClearError(ownedFolder, Kind));
    }

    [TestMethod]
    public void Test_FileInPlaceOfFolderIsRefused()
    {
        FilePath.New(ownedFolder.fullPath).WriteAllText("a file, not a folder");

        Assert.IsNotNull(ExportFolder.GetClearError(ownedFolder, Kind));
    }

    [TestMethod]
    public void Test_ClearWipesOwnExportAndRestampsSentinel()
    {
        ExportFolder.Clear(ownedFolder, Kind, workspace);
        ownedFolder.AppendFile("old_section.json").WriteAllText("{}");
        ownedFolder.AppendFolder("cave").CreateIfNotExists();

        ExportFolder.Clear(ownedFolder, Kind, workspace);

        List<FilePath> files = ownedFolder.GetFiles();
        Assert.HasCount(1, files);
        Assert.AreEqual(ExportFolder.SentinelFileName, files[0].fileNameWithExt);
        Assert.IsEmpty(ownedFolder.GetFolders());
        Assert.IsNull(ExportFolder.GetClearError(ownedFolder, Kind));
        Assert.IsTrue(ExportFolder.GetSourceWorkspace(ownedFolder)!.IsSameFolder(workspace));
    }

    [TestMethod]
    public void Test_ClearLeavesFilesOutsideOwnedFolderAlone()
    {
        FilePath siblingFile = exportFolder.AppendFile("readme.txt");
        siblingFile.WriteAllText("not owned by the export");
        ExportFolder.Clear(ownedFolder, Kind, workspace);
        ownedFolder.AppendFile("section.json").WriteAllText("{}");

        ExportFolder.Clear(ownedFolder, Kind, workspace, recreate: false);

        Assert.IsFalse(ownedFolder.Exists());
        Assert.IsTrue(siblingFile.Exists());
    }

    [TestMethod]
    public void Test_GuardAllowsNormalExport()
    {
        Assert.IsNull(GetGuardError(exportFolder));
    }

    // This and the next test point the guard at real system folders, which is only safe because GetError never writes or deletes.
    // Never call ExportFolder.Clear on them
    [TestMethod]
    public void Test_GuardRefusesDriveRoot()
    {
        FolderPath driveRoot = FolderPath.New(Path.GetPathRoot(Path.GetTempPath())!);

        Assert.IsNotNull(ExportFolderGuard.GetError(driveRoot, workspace, [], []));
    }

    [TestMethod]
    public void Test_GuardRefusesFolderContainingSystemFolder()
    {
        FolderPath userProfile = FolderPath.New(Environment.GetFolderPath(Environment.SpecialFolder.UserProfile));

        Assert.IsNotNull(ExportFolderGuard.GetError(userProfile, workspace, [], []));
    }

    [TestMethod]
    [DataRow(WorkspacePreferences.FileName)]
    [DataRow("workspace_config.json")]
    [DataRow(MapWorkspace.ScratchSectionFolderName)]
    public void Test_GuardRefusesFolderThatLooksLikeWorkspace(string workspaceOnlyEntry)
    {
        if (workspaceOnlyEntry.EndsWith(".json"))
        {
            exportFolder.AppendFile(workspaceOnlyEntry).WriteAllText("{}");
        }
        else
        {
            exportFolder.AppendFolder(workspaceOnlyEntry).CreateIfNotExists();
        }

        Assert.IsNotNull(GetGuardError(exportFolder));
    }

    [TestMethod]
    public void Test_GuardRefusesClearingWorkspaceOrItsDataFolders()
    {
        FolderPath sectionsFolder = workspace.AppendFolder(MapWorkspace.MapSectionFolderName);

        Assert.IsNotNull(ExportFolderGuard.GetError(exportFolder, workspace, [sectionsFolder], new() { [testRoot] = Kind }));
        Assert.IsNotNull(ExportFolderGuard.GetError(exportFolder, workspace, [sectionsFolder], new() { [sectionsFolder] = Kind }));
    }

    [TestMethod]
    public void Test_GuardAllowsExportFolderNestedInWorkspace()
    {
        FolderPath nestedExport = workspace.AppendFolder("test");
        nestedExport.CreateIfNotExists();
        FolderPath sectionsFolder = workspace.AppendFolder(MapWorkspace.MapSectionFolderName);

        Assert.IsNull(ExportFolderGuard.GetError(nestedExport, workspace, [sectionsFolder], new() { [nestedExport.AppendFolder(Kind)] = Kind }));
    }

    [TestMethod]
    public void Test_GuardRefusesOwnedFolderWithoutSentinel()
    {
        ownedFolder.CreateIfNotExists();
        ownedFolder.AppendFile("my_notes.txt").WriteAllText("keep me");

        Assert.IsNotNull(GetGuardError(exportFolder));
    }

    [TestMethod]
    [DataRow("oot_workspace", "oot")]
    [DataRow("lightworld_workspace", "lightworld")]
    [DataRow("my_maps", "my_maps")]
    public void Test_MapExportFolderName(string workspaceName, string expectedExportName)
    {
        Assert.AreEqual(expectedExportName, ExportFolderGuard.GetMapExportFolderName(testRoot.AppendFolder(workspaceName).fullPath));
    }

    [TestMethod]
    public void Test_RelativeExportPathIsRefused()
    {
        Assert.IsNotNull(ExportFolderGuard.GetNotFullPathError("../../assets"));
        Assert.IsNotNull(ExportFolderGuard.GetNotFullPathError("assets"));
        Assert.IsNotNull(ExportFolderGuard.GetNotFullPathError("/assets"));
        Assert.IsNull(ExportFolderGuard.GetNotFullPathError(exportFolder.fullPath));
    }

    string? GetGuardError(FolderPath export)
    {
        FolderPath sectionsFolder = workspace.AppendFolder(MapWorkspace.MapSectionFolderName);
        return ExportFolderGuard.GetError(export, workspace, [sectionsFolder], new() { [export.AppendFolder(Kind)] = Kind });
    }
}
