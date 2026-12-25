using Editor;
using System.Windows.Input;

namespace MapEditor;

public class DragNavMeshNodeTool : CanvasTool
{
    CanvasTool prevTool;
    NavMeshNode node;
    bool moved;

    public DragNavMeshNodeTool(CanvasTool prevTool, NavMeshNode node) : base(true)
    {
        this.prevTool = prevTool;
        this.node = node;
        cursor = Cursors.SizeAll;
    }

    public override void OnMouseGridCoordsChange(BaseCanvas baseCanvas)
    {
        if (!baseCanvas.GetMouseGridCoords().Equals(node.coords))
        {
            moved = true;
        }
        baseCanvas.InvalidateImage();
    }

    public override void OnRedraw(BaseCanvas baseCanvas, Drawer drawer)
    {
        if (!moved) return;

        SectionsSC sectionsSC = (baseCanvas as MapCanvas)!.sectionsSC;
        sectionsSC.DrawNavMeshNodeDragPreview(drawer, node, baseCanvas.GetMouseGridCoords());
    }

    public override void OnLeftMouseUp(BaseCanvas baseCanvas)
    {
        SectionsSC sectionsSC = (baseCanvas as MapCanvas)!.sectionsSC;
        Exit(baseCanvas);

        sectionsSC.SetSelectionText(baseCanvas.mouseXInt, baseCanvas.mouseYInt);
        if (moved)
        {
            sectionsSC.MoveNavMeshNodeCommit(node, baseCanvas.GetMouseGridCoords());
        }
        else
        {
            sectionsSC.SelectTilesCommit(node.coords.i, node.coords.j);
        }
    }

    public override void OnMouseLeave(BaseCanvas baseCanvas)
    {
        Exit(baseCanvas);
    }

    void Exit(BaseCanvas baseCanvas)
    {
        baseCanvas.tool = prevTool;
        baseCanvas.InvalidateImage();
    }
}
