using MapEditor;
using Shared;

namespace MapEditorTests;

// Renumbering tile ids must keep every id pointing at the same tile, since a stale id left behind crashes the editor or corrupts saved maps
[TestClass]
public class TileIdRenumberTests
{
    const string TransparentTileHash = "////AA==|0000000000000000000000000000000000000000000000000000000000000000";

    [TestMethod]
    public void Test_ShiftTileIdsCompactsIdsInOrder()
    {
        Tileset tileset = CreateTileset(0, 3, 7, 8, 20);

        Dictionary<int, int> remap = tileset.ShiftTileIds();

        CollectionAssert.AreEqual(new[] { 0, 1, 2, 3, 4 }, tileset.idToTile.Keys.Order().ToArray());
        Assert.AreEqual(0, remap[0]);
        Assert.AreEqual(1, remap[3]);
        Assert.AreEqual(2, remap[7]);
        Assert.AreEqual(3, remap[8]);
        Assert.AreEqual(4, remap[20]);
        Assert.AreEqual(4, tileset._maxId);
    }

    [TestMethod]
    public void Test_ShiftTileIdsKeepsEveryTileUnderItsNewId()
    {
        Tileset tileset = CreateTileset(0, 5, 6, 12);
        Dictionary<int, Tile> oldIdToTile = new(tileset.idToTile);

        Dictionary<int, int> remap = tileset.ShiftTileIds();

        Assert.HasCount(oldIdToTile.Count, remap);
        Assert.HasCount(remap.Count, remap.Values.Distinct().ToList());
        foreach ((int oldId, Tile tile) in oldIdToTile)
        {
            int newId = remap[oldId];
            Assert.AreSame(tile, tileset.idToTile[newId]);
            Assert.AreEqual(newId, tile.id);
        }
    }

    [TestMethod]
    public void Test_ShiftTileIdsKeepsTransparentTileAtZero()
    {
        Tileset tileset = CreateTileset(0, 4, 9);

        Dictionary<int, int> remap = tileset.ShiftTileIds();

        Assert.AreEqual(Tile.TransparentTileId, remap[Tile.TransparentTileId]);
        Assert.AreEqual(TransparentTileHash, tileset.idToTile[Tile.TransparentTileId].hash);
    }

    [TestMethod]
    public void Test_ShiftTileIdsOnCompactIdsChangesNothing()
    {
        Tileset tileset = CreateTileset(0, 1, 2, 3);

        Dictionary<int, int> remap = tileset.ShiftTileIds();

        Assert.IsTrue(remap.All(kvp => kvp.Key == kvp.Value));
    }

    static Tileset CreateTileset(params int[] ids)
    {
        return new Tileset(ids.Select(id => new Tile
        {
            id = id,
            hash = id == Tile.TransparentTileId ? TransparentTileHash : "////AA==|" + id.ToString().PadLeft(64, '1'),
        }).ToList());
    }
}
