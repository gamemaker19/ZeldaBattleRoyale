using Editor;
using Shared;
namespace MapEditor;

public class PlaceTileTool : PlaceTool
{
    SelectedTileIdGrids tileIdsToPlace;
    int heldDownCount;
    GridCoords? lastPlaceCoords;
    MapSection? lastPlaceMapSection;
    // Which tile of the brush sits under the mouse. Aligning bottom-right lets the brush clip past the map's top/left edges.
    int anchorI;
    int anchorJ;

    public PlaceTileTool(Drawer mouseImageDrawer, SelectedTileIdGrids tileIdsToPlace) : base(mouseImageDrawer, true)
    {
        this.tileIdsToPlace = tileIdsToPlace;
    }

    // vertical/horizontal: -1 = top/left, 0 = center, 1 = bottom/right
    public void SetAlignment(int vertical, int horizontal, BaseCanvas baseCanvas)
    {
        anchorI = (vertical + 1) * (tileIdsToPlace.rows - 1) / 2;
        anchorJ = (horizontal + 1) * (tileIdsToPlace.cols - 1) / 2;
        baseCanvas.InvalidateImage();
    }

    GridCoords GetPlaceCoords(BaseCanvas baseCanvas)
    {
        return new GridCoords(baseCanvas.mouseI - anchorI, baseCanvas.mouseJ - anchorJ);
    }

    public override MyPoint GetPlacePos(BaseCanvas baseCanvas)
    {
        GridCoords placeCoords = GetPlaceCoords(baseCanvas);
        return new MyPoint(placeCoords.j * baseCanvas.tileSize, placeCoords.i * baseCanvas.tileSize);
    }

    public override void OnLeftMouseDown(BaseCanvas baseCanvas)
    {
        base.OnLeftMouseDown(baseCanvas);
        SectionsSC sectionsSC = (baseCanvas as MapCanvas)!.sectionsSC;
        GridCoords placeCoords = GetPlaceCoords(baseCanvas);

        if (Helpers.ShiftHeld() && lastPlaceCoords != null && lastPlaceMapSection == sectionsSC.selectedMapSection)
        {
            sectionsSC.BoxPlaceTilesCommit(lastPlaceCoords.Value, placeCoords, tileIdsToPlace);
        }
        else
        {
            sectionsSC.PlaceTilesCommit(placeCoords.i, placeCoords.j, tileIdsToPlace, false);
        }

        lastPlaceCoords = placeCoords;
        lastPlaceMapSection = sectionsSC.selectedMapSection;
    }

    public override void OnLeftMouseUp(BaseCanvas baseCanvas)
    {
        base.OnLeftMouseUp(baseCanvas);
        SectionsSC sectionsSC = (baseCanvas as MapCanvas)!.sectionsSC;

        if (heldDownCount > 0)
        {
            sectionsSC.undoManager?.MergeLastNUndoGroups(heldDownCount + 1);
            heldDownCount = 0;
        }
    }

    public override void OnMouseGridCoordsChange(BaseCanvas baseCanvas)
    {
        base.OnMouseGridCoordsChange(baseCanvas);

        // Drag-painting would re-box from every tile the mouse passes over, so box placing is click-only
        if (baseCanvas.isLeftMouseDown && !Helpers.ShiftHeld())
        {
            OnLeftMouseDown(baseCanvas);
            heldDownCount++;
        }
    }

    public override void OnMouseLeave(BaseCanvas baseCanvas)
    {
        base.OnMouseLeave(baseCanvas);
        OnLeftMouseUp(baseCanvas);
    }
}
