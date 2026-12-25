using Editor;
using Shared;
using System.Windows.Input;

namespace SpriteEditor;

// Moves the hitbox when resizeDir is null, otherwise resizes it. Commits once on release.
public class DragHitboxTool : CanvasTool
{
    CanvasTool prevTool;
    public Hitbox hitbox;
    public MyRect previewRect;
    MyRect origRect;
    double origMouseX;
    double origMouseY;
    ResizeDir? resizeDir;
    bool selectOnClick;
    bool moved;

    public DragHitboxTool(CanvasTool prevTool, Hitbox hitbox, double origMouseX, double origMouseY, ResizeDir? resizeDir, bool selectOnClick) : base(true)
    {
        this.prevTool = prevTool;
        this.hitbox = hitbox;
        this.origMouseX = origMouseX;
        this.origMouseY = origMouseY;
        this.resizeDir = resizeDir;
        this.selectOnClick = selectOnClick;
        origRect = hitbox.rect.ToModel();
        previewRect = origRect;
        Mouse.OverrideCursor = resizeDir?.cursor ?? Cursors.SizeAll;
    }

    public override void OnMouseMove(BaseCanvas baseCanvas)
    {
        int dx = (int)Math.Floor(baseCanvas.mouseX) - (int)Math.Floor(origMouseX);
        int dy = (int)Math.Floor(baseCanvas.mouseY) - (int)Math.Floor(origMouseY);

        MyRect newRect = resizeDir == null ? origRect.AddXY(dx, dy) : GetResizedRect(dx, dy);
        if (!newRect.Equals(previewRect))
        {
            previewRect = newRect;
            moved = true;
            baseCanvas.InvalidateImage();
        }
    }

    MyRect GetResizedRect(int dx, int dy)
    {
        int x1 = origRect.x1;
        int y1 = origRect.y1;
        int x2 = origRect.x2;
        int y2 = origRect.y2;
        if (resizeDir!.xDir < 0) x1 += dx;
        else if (resizeDir.xDir > 0) x2 += dx;
        if (resizeDir.yDir < 0) y1 += dy;
        else if (resizeDir.yDir > 0) y2 += dy;

        // Dragging an edge past the opposite one flips the rect, kept at least 1px so it stays grabbable
        int minX = Math.Min(x1, x2);
        int minY = Math.Min(y1, y2);
        int maxX = Math.Max(Math.Max(x1, x2), minX + 1);
        int maxY = Math.Max(Math.Max(y1, y2), minY + 1);
        return new MyRect(minX, minY, maxX, maxY);
    }

    public override void OnLeftMouseUp(BaseCanvas baseCanvas)
    {
        State state = (baseCanvas as SpriteCanvas)!.state;
        Exit(baseCanvas);

        if (moved && !previewRect.Equals(origRect))
        {
            state.SetHitboxRectCommit(hitbox, previewRect);
        }
        else if (!moved && selectOnClick)
        {
            state.SpriteCanvasSelectAtMouse(origMouseX, origMouseY);
        }
    }

    public override void OnMouseLeave(BaseCanvas baseCanvas)
    {
        OnLeftMouseUp(baseCanvas);
    }

    void Exit(BaseCanvas baseCanvas)
    {
        Mouse.OverrideCursor = null;
        baseCanvas.tool = prevTool;
        baseCanvas.InvalidateImage();
    }
}
