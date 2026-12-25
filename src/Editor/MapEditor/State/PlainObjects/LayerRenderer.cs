using Editor;
using System.Drawing;

namespace MapEditor;

public class LayerRenderer
{
    public BitmapDrawer? layerContainerDrawer;

    public void Redraw(RedrawFlag redrawFlag, SectionsSC sectionsSC)
    {
        int TS = sectionsSC.TS;
        Tileset tileset = sectionsSC.tileset;

        int width = sectionsSC.selectedMapSection.firstLayer.tileGrid.GetLength(1) * TS;
        int height = sectionsSC.selectedMapSection.firstLayer.tileGrid.GetLength(0) * TS;

        if (layerContainerDrawer == null)
        {
            layerContainerDrawer = new BitmapDrawer(width, height);
            redrawFlag = RedrawFlag.All;
        }
        else if (layerContainerDrawer.width != width || layerContainerDrawer.height != height)
        {
            layerContainerDrawer.Resize(width, height);
            redrawFlag = RedrawFlag.All;
        }

        bool didRedraw = false;
        foreach (MapSectionLayer layer in sectionsSC.selectedMapSection.layers)
        {
            // If the layer bitmap is null (we lazy load), redraw it no matter the flag
            if (layer.drawer == null)
            {
                layer.drawer = tileset.CreateDrawerAndDrawTileGrid(layer.tileGrid);
                didRedraw = true;
                continue;
            }
            
            if (layer.drawer.width != width || layer.drawer.height != height)
            {
                layer.drawer.Resize(width, height);
                didRedraw = true;
            }
            
            if (redrawFlag == RedrawFlag.All)
            {
                tileset.RedrawEntireTileBitmap(layer.drawer, layer.tileGrid);
                didRedraw = true;
            }
            else
            {
                // Any flag flushes pending diffs, since commits elsewhere (e.g. other sections) can leave them behind
                didRedraw = layer.RedrawTileBitmapDiff(sectionsSC) || didRedraw;
            }
        }

        if (didRedraw || redrawFlag == RedrawFlag.Container)
        {
            layerContainerDrawer.Clear(sectionsSC.magentaBgColor ? Color.Magenta : sectionsSC.canvas.backgroundColor);

            if (sectionsSC.unselectedLayersBelowSelected)
            {
                // Translucent unselected layers first, then selected layers on top of all of them
                foreach (MapSectionLayer layer in sectionsSC.selectedMapSection.layers)
                {
                    if (!layer.isSelected && sectionsSC.showUnselectedLayers)
                    {
                        layerContainerDrawer.DrawImage(layer.GetDrawer(tileset), 0, 0, alpha: 0.5f);
                    }
                }
                foreach (MapSectionLayer layer in sectionsSC.selectedMapSection.layers)
                {
                    if (layer.isSelected)
                    {
                        layerContainerDrawer.DrawImage(layer.GetDrawer(tileset), 0, 0);
                    }
                }
            }
            else
            {
                // Draw in layer order so upper layers stay on top; unselected layers are translucent
                foreach (MapSectionLayer layer in sectionsSC.selectedMapSection.layers)
                {
                    if (layer.isSelected)
                    {
                        layerContainerDrawer.DrawImage(layer.GetDrawer(tileset), 0, 0);
                    }
                    else if (sectionsSC.showUnselectedLayers)
                    {
                        layerContainerDrawer.DrawImage(layer.GetDrawer(tileset), 0, 0, alpha: 0.5f);
                    }
                }
            }
        }
    }
}
