// Usage: offsetimgs <folderPath> <offsetX> <offsetY>
// Shifts the contents of every .png in the folder by (offsetX, offsetY), keeping the original canvas size: pixels pushed past the edge
// are lost and uncovered area is transparent. Results go to a new "offset_<x>_<y>" subfolder; errors if that subfolder already exists.
// Source files are never modified. The folder path may contain spaces; the last 2 args are always taken as the offsets.
using Editor;
using Shared;

namespace MapEditor;

public partial class State
{
    [Script("offsetimgs", "Offset all images in folder, saving to a new subfolder", "Import/Export")]
    public void OffsetImages(string[] args)
    {
        args = args.Where(a => a.Length > 0).ToArray();
        if (args.Length < 3 || !int.TryParse(args[^2], out int offsetX) || !int.TryParse(args[^1], out int offsetY))
        {
            Prompt.ShowError("Usage: offsetimgs <folderPath> <offsetX> <offsetY>");
            return;
        }

        FolderPath folder = FolderPath.New(string.Join(" ", args[..^2]).Trim('"'));
        if (!folder.Exists())
        {
            Prompt.ShowError($"Folder not found: {folder.fullPath}");
            return;
        }

        List<FilePath> files = folder.GetFiles(false, ".png");
        if (files.Count == 0)
        {
            Prompt.ShowError($"No .png files in {folder.fullPath}");
            return;
        }

        FolderPath outputFolder = folder.AppendFolder($"offset_{offsetX}_{offsetY}");
        if (outputFolder.Exists())
        {
            Prompt.ShowError($"Output folder already exists: {outputFolder.fullPath}");
            return;
        }

        foreach (FilePath file in files)
        {
            using BitmapDrawer image = new(file);
            using BitmapDrawer shifted = new(image.width, image.height);
            shifted.Clear(System.Drawing.Color.Transparent);
            shifted.DrawImage(image, offsetX, offsetY, overwritePixels: true);
            shifted.SaveBitmapToDisk(file.GetPathAtFolder(outputFolder));
        }

        Prompt.ShowMessage($"Offset {files.Count} image(s) by ({offsetX}, {offsetY}). Saved to {outputFolder.fullPath}");
    }
}
