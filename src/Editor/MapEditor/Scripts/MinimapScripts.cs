using Editor;
using Shared;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Imaging;
using System.Windows;

namespace MapEditor;

public partial class State
{
    // On-screen sizes the engine draws the minimaps at: the big one fills the game screen, the small one is the HUD's corner map
    const int BigMinimapW = 256;
    const int BigMinimapH = 224;
    const int SmallMinimapSize = 75;

    [Script("gmm", "Generate minimap images and JSONs from the \"main\" section into the workspace's minimaps folder", "Import/Export")]
    public void GenerateMinimapsScript(string[] args)
    {
        MapSection? mainSection = mapSectionsSC.mapSections.FirstOrDefault(s => s.name == "main");
        if (mainSection == null)
        {
            Prompt.ShowError("No map section called \"main\".");
            return;
        }

        List<FilePath> outputPaths = [workspace.minimapFilePath, workspace.minimapImageFilePath, workspace.minimapSmallFilePath, workspace.minimapSmallImageFilePath];
        if (outputPaths.Any(path => path.Exists()) &&
            Prompt.ShowYesNoQuestion("Minimap files already exist in " + workspace.minimapFolderPath.fullPath + ". Overwrite them?", "Overwrite minimaps", MessageBoxResult.No) != MessageBoxResult.Yes)
        {
            return;
        }

        using Bitmap? sectionBitmap = mapSectionsSC.GetWholeSectionBitmap(mainSection);
        if (sectionBitmap == null)
        {
            Prompt.ShowError("The \"main\" section has no layers.");
            return;
        }

        workspace.minimapFolderPath.CreateIfNotExists();
        string bigSummary = WriteMinimap(sectionBitmap, BigMinimapW, BigMinimapH, workspace.minimapImageFilePath, workspace.minimapFilePath);
        string smallSummary = WriteMinimap(sectionBitmap, SmallMinimapSize, SmallMinimapSize, workspace.minimapSmallImageFilePath, workspace.minimapSmallFilePath);
        Prompt.ShowMessage($"Generated minimaps in {workspace.minimapFolderPath.fullPath}\n\nBig: {bigSummary}\nSmall: {smallSummary}");
    }

    // Fits the section into a black screenW x screenH box, centered. A section at least twice the box size is stored at 2x resolution
    // with a 0.5 overrideScale, so the engine draws it at the same on-screen size but sharper. Smaller sections aren't upscaled
    static string WriteMinimap(Bitmap sectionBitmap, int screenW, int screenH, FilePath imagePath, FilePath jsonPath)
    {
        float fitScale = MathF.Min(1, MathF.Min(screenW / (float)sectionBitmap.Width, screenH / (float)sectionBitmap.Height));
        bool hiRes = fitScale <= 0.5f;
        int resMultiplier = hiRes ? 2 : 1;
        int textureW = screenW * resMultiplier;
        int textureH = screenH * resMultiplier;
        float drawScale = fitScale * resMultiplier;

        // At 2x, sizes and offsets are kept even so they halve exactly when the engine applies the 0.5 scale
        int drawnW = RoundToMultiple(sectionBitmap.Width * drawScale, resMultiplier, textureW);
        int drawnH = RoundToMultiple(sectionBitmap.Height * drawScale, resMultiplier, textureH);
        int offsetX = (textureW - drawnW) / 2 / resMultiplier * resMultiplier;
        int offsetY = (textureH - drawnH) / 2 / resMultiplier * resMultiplier;

        using (Bitmap minimapBitmap = new Bitmap(textureW, textureH, PixelFormat.Format32bppArgb))
        {
            using Graphics g = Graphics.FromImage(minimapBitmap);
            g.Clear(Color.Black);
            g.CompositingMode = CompositingMode.SourceOver;
            // Keeps the pixel art crisp. Smooth scaling makes the minimap look blurry
            g.InterpolationMode = InterpolationMode.NearestNeighbor;
            g.PixelOffsetMode = PixelOffsetMode.HighQuality;
            g.DrawImage(sectionBitmap, new Rectangle(offsetX, offsetY, drawnW, drawnH), 0, 0, sectionBitmap.Width, sectionBitmap.Height, GraphicsUnit.Pixel);
            BitmapHelpers.SaveBitmapToDisk(minimapBitmap, imagePath);
        }

        float overrideScale = 1f / resMultiplier;
        JsonHelpers.SerializeToJsonFile(jsonPath, new MinimapModel
        {
            overrideScaleX = overrideScale,
            overrideScaleY = overrideScale,
            topLeftX = offsetX,
            topLeftY = offsetY,
            bottomRightX = offsetX + drawnW,
            bottomRightY = offsetY + drawnH,
        });

        return $"{textureW}x{textureH} image at {overrideScale}x scale, map area {drawnW}x{drawnH} at ({offsetX}, {offsetY})";
    }

    static int RoundToMultiple(float value, int multiple, int max)
    {
        int rounded = (int)MathF.Round(value / multiple) * multiple;
        return Math.Clamp(rounded, multiple, max);
    }
}
