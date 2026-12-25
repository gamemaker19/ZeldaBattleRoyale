using EngineGridRect = Royale2D.GridRect;
using SharedGridRect = Shared.GridRect;

namespace Tests;

[TestClass]
public class GridRectTests
{
    [TestMethod]
    public void EngineGridRectPreservesSharedGridRectFieldOrder()
    {
        SharedGridRect sharedGridRect = new(i1: 1, j1: 2, i2: 3, j2: 4);

        EngineGridRect engineGridRect = new(sharedGridRect);

        Assert.AreEqual(1, engineGridRect.i1);
        Assert.AreEqual(2, engineGridRect.j1);
        Assert.AreEqual(3, engineGridRect.i2);
        Assert.AreEqual(4, engineGridRect.j2);
    }
}
