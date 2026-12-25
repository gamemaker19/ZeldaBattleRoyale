using Editor;

namespace MapEditor;

public class FillTileTool : CanvasTool
{
    int[,] fillPattern;
    public FillTileTool(int[,] fillPattern) : base(true)
    {
        this.fillPattern = fillPattern;
        cursor = Resources.BucketCursor;
    }

    public override void OnLeftMouseDown(BaseCanvas baseCanvas)
    {
        base.OnLeftMouseDown(baseCanvas);
        SectionsSC sectionsSC = (baseCanvas as MapCanvas)!.sectionsSC;

        sectionsSC.FillTilesCommit(baseCanvas.mouseI, baseCanvas.mouseJ, fillPattern);
    }
}
