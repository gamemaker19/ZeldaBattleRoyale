using Editor;
using Shared;
using System.Windows.Input;

namespace SpriteEditor;

public class SpriteCanvas : BaseCanvas
{
    public State state;
    public SpriteCanvas(CanvasControl canvasControl, int canvasWidth, int canvasHeight, State state) 
        : base(canvasControl, canvasWidth, canvasHeight, isFixed: true, zoom: 5, mouseWheelScroll: false, tileSize: 8)
    {
        this.state = state;
        AnchorScroll();
    }

    public override MyPoint GetAnchorPoint()
    {
        // The sprite is drawn at the center of the current canvas size, which can be smaller than the total size
        return new MyPoint(canvasWidth / 2, canvasHeight / 2);
    }

    public override void OnKeyDown(Key key)
    {
        state.SpriteCanvasKeyDown(key);
    }

    public override CanvasTool GetDefaultTool()
    {
        return new SelectTool();
    }

    public override void DrawToCanvas(Drawer canvasDrawer)
    {
        state.SpriteCanvasRepaint(canvasDrawer);
    }
}
