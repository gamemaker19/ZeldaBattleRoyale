using MapEditor;
using Shared;

namespace MapEditorTests;

[TestClass]
public class NavMeshTests
{
    [TestMethod]
    public void Test_ToModelPreservesBlockingTileClumpsByLink()
    {
        NavMesh navMesh = new(CreateNavMeshModelWithBlockingTileClump());

        NavMeshModel model = navMesh.ToModel();

        Assert.IsNotNull(model.blockingTileClumpsByLink);
        List<NavMeshLinkBlockingTileClumpModel> blockingTileClumps = model.blockingTileClumpsByLink[NavMeshModel.GetLinkKey(0, 1)];
        Assert.AreEqual(1, blockingTileClumps.Count);
        Assert.AreEqual(3, blockingTileClumps[0].tileClumpId);
        Assert.AreEqual("Bush", blockingTileClumps[0].tileClumpName);
        Assert.AreEqual(new GridCoords(5, 6), blockingTileClumps[0].topLeftCoords);
    }

    private static NavMeshModel CreateNavMeshModelWithBlockingTileClump()
    {
        return new NavMeshModel(
            [
                new NavMeshNodeModel(0, NavMeshNodeType.Default, new GridCoords(5, 5), [1]),
                new NavMeshNodeModel(1, NavMeshNodeType.Entrance, new GridCoords(6, 6), [], entranceName: "entrance")
            ],
            new Dictionary<int, List<NavMeshLinkBlockingTileClumpModel>>
            {
                [NavMeshModel.GetLinkKey(0, 1)] =
                [
                    new NavMeshLinkBlockingTileClumpModel(3, "Bush", new GridCoords(5, 6))
                ]
            });
    }
}
