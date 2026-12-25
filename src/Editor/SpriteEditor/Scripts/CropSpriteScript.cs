using Editor;
using Shared;

namespace SpriteEditor;

public partial class State
{
    const int CropSpriteMaxSheetSize = 1024;
    const int CropSpriteFrameDuration = 10;

    [Script("cropsprite", "Crop all images in folder to a rect (inclusive), dedupe, and make a new sprite and its own spritesheet (<spriteName>.png, max 1024x1024) from them. Usage: cropsprite <spriteName> <folderPath> <startX> <startY> <endX> <endY>")]
    public void CropSpriteScript(string[] args)
    {
        string usage = "Usage: cropsprite <spriteName> <folderPath> <startX> <startY> <endX> <endY>";
        args = args.Where(a => a.Length > 0).ToArray();
        if (args.Length < 6)
        {
            Prompt.ShowError(usage);
            return;
        }

        string spriteName = args[0];
        if (spriteName.IndexOfAny(['/', '\\']) >= 0 || spriteName.IndexOfAny(System.IO.Path.GetInvalidFileNameChars()) >= 0)
        {
            Prompt.ShowError($"Invalid sprite name \"{spriteName}\". It can't contain path separators or invalid file name characters.");
            return;
        }
        if (sprites.Any(s => s.name == spriteName))
        {
            Prompt.ShowError($"A sprite named {spriteName} already exists.");
            return;
        }
        string spritesheetName = spriteName + ".png";
        FilePath spritesheetPath = workspace.spritesheetPath.AppendFile(spritesheetName);
        if (spritesheets.Any(s => s.name == spritesheetName) || spritesheetPath.Exists())
        {
            Prompt.ShowError($"Spritesheet {spritesheetPath.fullPath} already exists.");
            return;
        }

        if (!CropDedupe.TryParseArgs(args[1..], usage, out FolderPath folder, out int startX, out int startY, out int endX, out int endY))
        {
            return;
        }
        int cropW = endX - startX + 1;
        int cropH = endY - startY + 1;
        if (cropW > CropSpriteMaxSheetSize || cropH > CropSpriteMaxSheetSize)
        {
            Prompt.ShowError($"Crop size {cropW}x{cropH} doesn't fit in a {CropSpriteMaxSheetSize}x{CropSpriteMaxSheetSize} spritesheet.");
            return;
        }

        List<BitmapDrawer> crops = CropDedupe.LoadUniqueCrops(folder, startX, startY, endX, endY, out int fileCount);
        try
        {
            int cols = Math.Min(crops.Count, CropSpriteMaxSheetSize / cropW);
            int rows = (crops.Count + cols - 1) / cols;
            int maxFrames = (CropSpriteMaxSheetSize / cropW) * (CropSpriteMaxSheetSize / cropH);
            if (rows * cropH > CropSpriteMaxSheetSize)
            {
                Prompt.ShowError($"{crops.Count} unique {cropW}x{cropH} frames don't fit in a {CropSpriteMaxSheetSize}x{CropSpriteMaxSheetSize} spritesheet (max {maxFrames}). Nothing was created.");
                return;
            }

            List<FrameModel> frames = [];
            using BitmapDrawer sheet = new(cols * cropW, rows * cropH);
            sheet.Clear(System.Drawing.Color.Transparent);
            for (int k = 0; k < crops.Count; k++)
            {
                int x = (k % cols) * cropW;
                int y = (k / cols) * cropH;
                sheet.DrawImage(crops[k], x, y, overwritePixels: true);
                frames.Add(FrameModel.New(new MyRect(x, y, x + cropW, y + cropH), CropSpriteFrameDuration, new MyPoint(0, 0)));
            }
            sheet.SaveBitmapToDisk(spritesheetPath);

            spritesheets.Add(new Spritesheet(spritesheetName, spritesheetPath));
            spritesheetNames.Add(spritesheetName);
            AddSpriteCommit(new Sprite(context, SpriteModel.New(spriteName, spritesheetName) with { frames = frames }));

            Prompt.ShowMessage($"{fileCount} image(s), {crops.Count} unique frame(s) after crop, {fileCount - crops.Count} duplicate(s) removed. Created sprite {spriteName} and spritesheet {spritesheetPath.fullPath} ({cols * cropW}x{rows * cropH}).");
        }
        finally
        {
            foreach (BitmapDrawer crop in crops) crop.Dispose();
        }
    }
}
