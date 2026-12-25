using Editor;
using System.Windows.Input;

namespace SpriteEditor;

public class SelectTool : Editor.SelectTool
{
    public SelectTool() : base()
    {
    }

    public override void OnLeftMouseDown(BaseCanvas baseCanvas)
    {
        base.OnLeftMouseDown(baseCanvas);
        State state = (baseCanvas as SpriteCanvas)!.state;
        double mouseX = baseCanvas.mouseX;
        double mouseY = baseCanvas.mouseY;

        if (!state.addPOIMode && state.selection is Hitbox selectedHitbox)
        {
            ResizeDir? resizeDir = GetResizeDir(baseCanvas);
            if (resizeDir != null)
            {
                baseCanvas.tool = new DragHitboxTool(this, selectedHitbox, mouseX, mouseY, resizeDir, selectOnClick: false);
                return;
            }

            // Grabbing the already selected hitbox defers the usual click select to mouse up, so it only happens if it wasn't dragged
            if (state.IsHitboxGrabbable(selectedHitbox, mouseX, mouseY))
            {
                baseCanvas.tool = new DragHitboxTool(this, selectedHitbox, mouseX, mouseY, null, selectOnClick: true);
                return;
            }
        }

        state.SpriteCanvasLeftMouseDown(mouseX, mouseY);

        if (state.selection is Hitbox newSelectedHitbox && state.IsHitboxGrabbable(newSelectedHitbox, mouseX, mouseY))
        {
            baseCanvas.tool = new DragHitboxTool(this, newSelectedHitbox, mouseX, mouseY, null, selectOnClick: false);
        }
    }

    public override void OnMouseMove(BaseCanvas baseCanvas)
    {
        base.OnMouseMove(baseCanvas);
        if (baseCanvas.isLeftMouseDown)
        {
            Mouse.OverrideCursor = null;
            return;
        }

        State state = (baseCanvas as SpriteCanvas)!.state;
        ResizeDir? resizeDir = GetResizeDir(baseCanvas);
        if (resizeDir != null)
        {
            Mouse.OverrideCursor = resizeDir.cursor;
        }
        else if (!state.addPOIMode && state.GetVisibleHitboxes().Any(hitbox => state.IsHitboxGrabbable(hitbox, baseCanvas.mouseX, baseCanvas.mouseY)))
        {
            Mouse.OverrideCursor = Cursors.SizeAll;
        }
        else
        {
            Mouse.OverrideCursor = state.addPOIMode ? Cursors.Pen : null;
        }
    }

    public ResizeDir? GetResizeDir(BaseCanvas baseCanvas)
    {
        State state = (baseCanvas as SpriteCanvas)!.state;
        if (state.addPOIMode || state.selection is not Hitbox hitbox || !state.IsHitboxInteractable(hitbox)) return null;

        return GetResizeDirFromRect(baseCanvas, state.GetHitboxCanvasRect(hitbox));
    }
}
