// Usage: <scriptName> <folderPath> <startX> <startY> <endX> <endY>
// Loads every .png in the folder (must all be the same size), crops each to the pixel rect from (startX, startY) to (endX, endY)
// inclusive, then drops exact duplicates (tolerance 0), keeping the earliest file in ordinal filename order. The remaining crops are
// appended left to right into one image saved to the desktop as cropdedupe_output.png. Source files are never modified or deleted.
// The folder path may contain spaces; the last 4 args are always taken as the coordinates.
using Shared;

namespace Editor;

public static class CropDedupe
{
    public static void Run(string[] args, string scriptName, bool requireMultipleOf8)
    {
        if (!TryParseArgs(args, $"Usage: {scriptName} <folderPath> <startX> <startY> <endX> <endY>", out FolderPath folder, out int startX, out int startY, out int endX, out int endY))
        {
            return;
        }
        int cropW = endX - startX + 1;
        int cropH = endY - startY + 1;
        if (requireMultipleOf8 && (cropW % 8 != 0 || cropH % 8 != 0))
        {
            throw new Exception($"Crop size {cropW}x{cropH} must be a multiple of 8 in both dimensions.");
        }

        List<BitmapDrawer> kept = LoadUniqueCrops(folder, startX, startY, endX, endY, out int fileCount);
        try
        {
            using BitmapDrawer output = new(cropW * kept.Count, cropH);
            output.Clear(System.Drawing.Color.Transparent);
            for (int k = 0; k < kept.Count; k++)
            {
                output.DrawImage(kept[k], k * cropW, 0, overwritePixels: true);
            }

            FilePath outputPath = PathConstants.debugFolderPath.AppendFile("cropdedupe_output.png");
            output.SaveBitmapToDisk(outputPath);
            Prompt.ShowMessage($"{fileCount} image(s), {kept.Count} unique after crop, {fileCount - kept.Count} duplicate(s) removed. Saved {outputPath.fullPath}");
        }
        finally
        {
            foreach (BitmapDrawer drawer in kept) drawer.Dispose();
        }
    }

    // Takes the last 4 args as the coordinates and everything before them as the folder path. Shows an error and returns false if invalid
    public static bool TryParseArgs(string[] args, string usage, out FolderPath folder, out int startX, out int startY, out int endX, out int endY)
    {
        folder = null!;
        startX = startY = endX = endY = 0;
        args = args.Where(a => a.Length > 0).ToArray();
        if (args.Length < 5 ||
            !int.TryParse(args[^4], out startX) || !int.TryParse(args[^3], out startY) ||
            !int.TryParse(args[^2], out endX) || !int.TryParse(args[^1], out endY))
        {
            Prompt.ShowError(usage);
            return false;
        }

        folder = FolderPath.New(string.Join(" ", args[..^4]).Trim('"'));
        if (!folder.Exists())
        {
            Prompt.ShowError($"Folder not found: {folder.fullPath}");
            return false;
        }
        if (!folder.GetFiles(false, ".png").Any())
        {
            Prompt.ShowError($"No .png files in {folder.fullPath}");
            return false;
        }
        if (endX < startX || endY < startY)
        {
            Prompt.ShowError($"End ({endX}, {endY}) must be >= start ({startX}, {startY}).");
            return false;
        }
        return true;
    }

    // The caller owns and must dispose the returned crops
    public static List<BitmapDrawer> LoadUniqueCrops(FolderPath folder, int startX, int startY, int endX, int endY, out int fileCount)
    {
        List<FilePath> files = folder.GetFiles(false, ".png").OrderBy(f => f.fileNameWithExt, StringComparer.Ordinal).ToList();
        fileCount = files.Count;
        int cropW = endX - startX + 1;
        int cropH = endY - startY + 1;

        List<BitmapDrawer> kept = [];
        HashSet<string> seenHashes = [];
        int? width = null, height = null;
        try
        {
            foreach (FilePath file in files)
            {
                using BitmapDrawer image = new(file);
                if (width == null)
                {
                    width = image.width;
                    height = image.height;
                    if (startX < 0 || startY < 0 || endX >= width || endY >= height)
                    {
                        throw new Exception($"Crop rect ({startX}, {startY}) to ({endX}, {endY}) is outside the {width}x{height} image bounds.");
                    }
                }
                else if (image.width != width || image.height != height)
                {
                    throw new Exception($"{file.fileNameWithExt} is {image.width}x{image.height}, expected {width}x{height} (from {files[0].fileNameWithExt}).");
                }

                BitmapDrawer cropped = new(cropW, cropH);
                cropped.Clear(System.Drawing.Color.Transparent);
                cropped.DrawImage(image, 0, 0, startX, startY, cropW, cropH, overwritePixels: true);

                if (seenHashes.Add(cropped.GetHash()))
                {
                    kept.Add(cropped);
                }
                else
                {
                    cropped.Dispose();
                }
            }
        }
        catch
        {
            foreach (BitmapDrawer drawer in kept) drawer.Dispose();
            throw;
        }
        return kept;
    }
}
