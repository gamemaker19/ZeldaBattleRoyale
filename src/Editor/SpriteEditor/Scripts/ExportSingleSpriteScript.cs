using Editor;
using Shared;
using System.IO;

namespace SpriteEditor;

public partial class State
{
    // Drawboxes are dropped. Hitboxes/POIs/offsets are sprite-local so only frame rects need remapping
    [Script("exs", "Export selected sprite to desktop as a standalone sprite json + compact spritesheet png (drawboxes dropped)")]
    public void ExportSingleSpriteScript(string[] args)
    {
        const int padding = 2;

        SpriteModel sprite = selectedSprite.ToModel();
        string fileName = Path.GetFileName(sprite.name);
        BitmapDrawer sourceDrawer = selectedSprite.GetSpritesheet(this).drawer;

        List<MyRect> uniqueRects = sprite.frames.Select(f => f.rect).Where(r => r.w > 0 && r.h > 0).Distinct().ToList();
        if (uniqueRects.Count == 0)
        {
            Prompt.ShowError("Selected sprite has no frames with non-empty rects");
            return;
        }

        // Single horizontal row in frame order
        Dictionary<MyRect, MyRect> oldToNewRect = new();
        int x = padding;
        foreach (MyRect rect in uniqueRects)
        {
            oldToNewRect[rect] = MyRect.CreateWH(x, padding, rect.w, rect.h);
            x += rect.w + padding;
        }
        int sheetWidth = x;
        int sheetHeight = uniqueRects.Max(r => r.h) + padding * 2;

        using BitmapDrawer outputDrawer = new(sheetWidth, sheetHeight);
        foreach ((MyRect oldRect, MyRect newRect) in oldToNewRect)
        {
            outputDrawer.DrawImage(sourceDrawer, newRect.x1, newRect.y1, oldRect.x1, oldRect.y1, oldRect.w, oldRect.h, overwritePixels: true);
        }

        List<FrameModel> newFrames = sprite.frames.SelectList(f => f with
        {
            rect = oldToNewRect.GetValueOrDefault(f.rect, f.rect),
            drawboxes = []
        });

        string pngFileName = fileName + ".png";
        SpriteModel exportedSprite = sprite with { name = "", spritesheetName = pngFileName, frames = newFrames };

        FilePath pngPath = PathConstants.debugFolderPath.AppendFile(pngFileName);
        FilePath jsonPath = PathConstants.debugFolderPath.AppendFile(fileName + ".json");
        outputDrawer.SaveBitmapToDisk(pngPath);
        JsonHelpers.SerializeToJsonFile(jsonPath, exportedSprite);

        Prompt.ShowMessage($"Exported {sheetWidth}x{sheetHeight} sheet to:\n{pngPath.fullPath}\n{jsonPath.fullPath}");
    }
}
