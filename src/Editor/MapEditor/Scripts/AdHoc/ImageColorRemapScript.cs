// Image color remap, independent of tiles/map data. Reads a.png and b.png from the debug folder (the desktop) and produces output.png there.
// a and b must be the same size. They're overlaid pixel by pixel; wherever both a and b are non-transparent (alpha > 0), a's color is
// recorded as mapping to b's color. Then every pixel in a with a mapped color is replaced with b's color, including pixels where b is
// transparent, so the result is a whole-image palette remap learned from the overlapping area.
// Errors (no output written): missing files, size mismatch, no overlapping opaque pixels, or one a color mapping to multiple b colors.
// a.png itself is never modified.
using Editor;
using Shared;
using System.Drawing;

namespace MapEditor;

public partial class State
{
    [Script("icr", "Image color remap: a.png colors -> b.png colors, saves output.png (desktop)", "Import/Export")]
    public void ImageColorRemap(string[] args)
    {
        FilePath aPath = PathConstants.debugFolderPath.AppendFile("a.png");
        FilePath bPath = PathConstants.debugFolderPath.AppendFile("b.png");
        FilePath outputPath = PathConstants.debugFolderPath.AppendFile("output.png");

        foreach (FilePath path in new[] { aPath, bPath })
        {
            if (!path.Exists())
            {
                Prompt.ShowError($"File not found: {path.fullPath}");
                return;
            }
        }

        using BitmapDrawer a = new(aPath);
        using BitmapDrawer b = new(bPath);

        if (a.width != b.width || a.height != b.height)
        {
            Prompt.ShowError($"Image sizes differ: a.png is {a.width}x{a.height}, b.png is {b.width}x{b.height}.");
            return;
        }

        Dictionary<Color, Color> map = [];
        Dictionary<Color, HashSet<Color>> conflicts = [];
        for (int y = 0; y < a.height; y++)
        {
            for (int x = 0; x < a.width; x++)
            {
                Color ca = a.GetPixel(x, y);
                Color cb = b.GetPixel(x, y);
                if (ca.A == 0 || cb.A == 0) continue;

                if (!map.TryGetValue(ca, out Color existing))
                {
                    map[ca] = cb;
                }
                else if (existing != cb)
                {
                    if (!conflicts.TryGetValue(ca, out HashSet<Color>? targets))
                    {
                        targets = [existing];
                        conflicts[ca] = targets;
                    }
                    targets.Add(cb);
                }
            }
        }

        if (map.Count == 0)
        {
            Prompt.ShowError("No pixels where both a.png and b.png are non-transparent.");
            return;
        }

        if (conflicts.Count > 0)
        {
            const int maxShown = 20;
            IEnumerable<string> lines = conflicts.Take(maxShown).Select(kvp =>
                $"{Helpers.ColorToHexString(kvp.Key)} -> {string.Join(", ", kvp.Value.Select(Helpers.ColorToHexString))}");
            string more = conflicts.Count > maxShown ? $"\n...and {conflicts.Count - maxShown} more" : "";
            Prompt.ShowError($"{conflicts.Count} color(s) in a.png map to multiple colors in b.png:\n{string.Join("\n", lines)}{more}");
            return;
        }

        int changed = 0;
        for (int y = 0; y < a.height; y++)
        {
            for (int x = 0; x < a.width; x++)
            {
                Color current = a.GetPixel(x, y);
                if (map.TryGetValue(current, out Color newColor) && newColor != current)
                {
                    a.SetPixel(x, y, newColor);
                    changed++;
                }
            }
        }

        a.SaveBitmapToDisk(outputPath);
        Prompt.ShowMessage($"Mapped {map.Count} color(s), changed {changed} pixel(s). Saved {outputPath.fullPath}");
    }
}
