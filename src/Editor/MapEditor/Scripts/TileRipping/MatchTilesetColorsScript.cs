// Rebuilds an unscaled emulator screenshot (i.e. an SNES LTTP capture) out of existing tileset tiles, tile for tile, so importing the result
// as a map section reuses existing tiles instead of creating near-duplicates. The source image is never modified.
//
// Modes:
//   mtc       Jigsaw: matched tiles are drawn with the tileset tile's exact pixels, unmatched tiles are left transparent. For judging/debugging
//             the matching before importing. Saves <name>_jigsaw.png.
//   mtc full  Full fill: same matched tiles, but unmatched tiles (content genuinely missing from the tileset) are filled with the screenshot's
//             own pixels, color corrected and snapped to the tileset's palette, so they import as new tiles in tileset colors. Saves <name>_filled.png.
//
// Steps:
//   1. Grid offset: captures are usually scrolled off the tile grid. Every offset is tried, and the one where the most multi-color tiles have
//      a pattern (which pixels share a color, ignoring the colors themselves) that exists in the tileset wins. Output is cropped to that grid.
//   2. Color calibration: emulator colors differ from the tileset's. Tiles whose pattern exactly matches a tileset tile with roughly similar
//      colors teach per-channel (R, G, B) correction curves.
//   3. Matching: each tile is compared against every tileset tile pixel by pixel after color correction. A pixel is "off" if any channel
//      differs by more than MaxChannelDiffForPixelMatch. Fewest off pixels wins (ties by total color difference), and only if at most
//      MaxPixelMismatchFraction of the tile is off, which tolerates small edits or sprite overlap.
//      This runs with no correction, with the learned curves, and with curves re-learned from that pass's matches. The pass with the
//      most fully matched tiles is kept.
//
// Tuning: raising MaxPixelMismatchFraction / MaxChannelDiffForPixelMatch fills more of the jigsaw but risks wrong pieces. Check jigsaw
// mode output before running full fill.
using Editor;
using Shared;
using System.Drawing;

namespace MapEditor;

public partial class State
{
    const int MaxMeanChannelDiffForPatternMatch = 48;
    const int MaxChannelDiffForPixelMatch = 24;
    const float MaxPixelMismatchFraction = 0.1f;

    [Script("mtc", "Rebuild an emulator screenshot from matching tileset tiles (unmatched left transparent; \"mtc full\" fills them in for import)", "Import/Export")]
    public void MatchTilesetColors(string[] args)
    {
        bool fullFill = args.Any(arg => arg.Equals("full", StringComparison.OrdinalIgnoreCase));

        string selectedPath = Prompt.SelectFile("Select screenshot to match", "", "png");
        if (!selectedPath.IsSet()) return;
        FilePath sourcePath = FilePath.New(selectedPath);

        FilePath? outputPath = GetMatchTilesetColorsOutputPath(sourcePath, fullFill ? "_filled" : "_jigsaw");
        if (outputPath == null)
        {
            Prompt.ShowError($"Too many existing matched copies of {sourcePath.fullPath}. Delete some first.");
            return;
        }

        int TS = tileset.TS;
        int tilePixelCount = TS * TS;
        int maxMismatches = (int)(tilePixelCount * MaxPixelMismatchFraction);

        Color[,] sourcePixels;
        using (BitmapDrawer image = new(sourcePath))
        {
            if (image.width < TS * 2 || image.height < TS * 2)
            {
                Prompt.ShowError($"Image is {image.width}x{image.height}, too small to match tiles of size {TS}.");
                return;
            }
            sourcePixels = new Color[image.height, image.width];
            for (int y = 0; y < image.height; y++)
            {
                for (int x = 0; x < image.width; x++)
                {
                    Color color = image.GetPixel(x, y);
                    sourcePixels[y, x] = color.A == 0 ? Color.Transparent : color;
                }
            }
        }

        List<Color[]> tilesetTiles = [];
        HashSet<Color> tilesetColors = [];
        Dictionary<string, List<Color[]>> patternToTilesetPools = [];
        foreach (Tile tile in tileset.GetAllTiles())
        {
            if (tile.id == Tile.TransparentTileId) continue;
            Color[,] grid = tileset.GetColorsFromTileHash(tile.hash, false);
            Color[] colors = new Color[tilePixelCount];
            for (int y = 0; y < TS; y++)
            {
                for (int x = 0; x < TS; x++)
                {
                    colors[y * TS + x] = grid[y, x];
                    if (grid[y, x].A != 0) tilesetColors.Add(grid[y, x]);
                }
            }
            tilesetTiles.Add(colors);

            (string pattern, Color[] pool, _) = GetTilePattern(grid, 0, 0, TS);
            if (pool.Length < 2) continue;
            if (!patternToTilesetPools.TryGetValue(pattern, out List<Color[]>? pools))
            {
                pools = [];
                patternToTilesetPools[pattern] = pools;
            }
            pools.Add(pool);
        }

        (int offsetX, int offsetY) = GetBestGridOffset(sourcePixels, patternToTilesetPools, TS);
        int width = (sourcePixels.GetLength(1) - offsetX) / TS * TS;
        int height = (sourcePixels.GetLength(0) - offsetY) / TS * TS;
        Color[,] pixels = new Color[height, width];
        for (int y = 0; y < height; y++)
        {
            for (int x = 0; x < width; x++)
            {
                pixels[y, x] = sourcePixels[offsetY + y, offsetX + x];
            }
        }

        List<(int x, int y, Color[] colors)> imageTiles = [];
        for (int ty = 0; ty < height; ty += TS)
        {
            for (int tx = 0; tx < width; tx += TS)
            {
                Color[] colors = new Color[tilePixelCount];
                bool anyOpaque = false;
                for (int y = 0; y < TS; y++)
                {
                    for (int x = 0; x < TS; x++)
                    {
                        colors[y * TS + x] = pixels[ty + y, tx + x];
                        anyOpaque |= pixels[ty + y, tx + x].A != 0;
                    }
                }
                if (anyOpaque) imageTiles.Add((tx, ty, colors));
            }
        }

        List<(Color from, Color to, int weight)> calibrationPairs = GetPatternMatchCalibrationPairs(pixels, imageTiles, patternToTilesetPools, TS);
        int patternCalibrationColorCount = calibrationPairs.Select(p => p.from).Distinct().Count();

        // Calibration can hurt when the screenshot's colors were already close, so uncalibrated matching competes too
        var uncalibratedCurves = FitColorCurves([]);
        var calibratedCurves = FitColorCurves(calibrationPairs);
        TileMatch?[] uncalibratedMatches = MatchImageTiles(imageTiles, tilesetTiles, uncalibratedCurves, maxMismatches);
        TileMatch?[] calibratedMatches = MatchImageTiles(imageTiles, tilesetTiles, calibratedCurves, maxMismatches);
        var refinedCurves = FitColorCurves(GetMatchCalibrationPairs(imageTiles, calibratedMatches));
        TileMatch?[] refinedMatches = MatchImageTiles(imageTiles, tilesetTiles, refinedCurves, maxMismatches);
        (TileMatch?[] matches, (byte[] r, byte[] g, byte[] b) curves, string colorPass) = new[]
        {
            (uncalibratedMatches, uncalibratedCurves, "uncalibrated"),
            (calibratedMatches, calibratedCurves, "calibrated"),
            (refinedMatches, refinedCurves, "calibrated + refined"),
        }.MaxBy(pass => pass.Item1.Count(match => match is TileMatch { mismatches: 0 }) * 1000 + pass.Item1.Count(match => match != null));

        int exactCount = 0;
        int fuzzyCount = 0;
        int filledCount = 0;
        Dictionary<Color, Color> fillColorCache = [];
        using BitmapDrawer output = new(width, height);
        for (int t = 0; t < imageTiles.Count; t++)
        {
            (int tx, int ty, Color[] sourceColors) = imageTiles[t];
            Color[] tileColors;
            if (matches[t] is TileMatch match)
            {
                if (match.mismatches == 0) exactCount++;
                else fuzzyCount++;
                tileColors = match.colors;
            }
            else if (fullFill)
            {
                filledCount++;
                tileColors = sourceColors.Select(color => GetFillColor(color, curves, tilesetColors, fillColorCache)).ToArray();
            }
            else continue;

            for (int k = 0; k < tilePixelCount; k++)
            {
                if (tileColors[k].A != 0) output.SetPixel(tx + k % TS, ty + k / TS, tileColors[k]);
            }
        }

        output.SaveBitmapToDisk(outputPath);
        int matchedCount = exactCount + fuzzyCount;
        Prompt.ShowMessage(
            $"Saved {outputPath.fullPath}\n\n" +
            (fullFill ? $"Unmatched tiles filled from the screenshot (will import as new tiles): {filledCount}\n" : "") +
            $"Grid offset: ({offsetX}, {offsetY}), output cropped to {width}x{height} from {sourcePixels.GetLength(1)}x{sourcePixels.GetLength(0)}\n" +
            $"Best color pass: {colorPass}\n" +
            $"Matched {matchedCount} / {imageTiles.Count} tiles ({(imageTiles.Count == 0 ? 0 : 100 * matchedCount / imageTiles.Count)}%)\n" +
            $"Every pixel within color tolerance: {exactCount}\n" +
            $"Up to {maxMismatches} pixels off: {fuzzyCount}\n" +
            $"Colors calibrated from exact pattern matches: {patternCalibrationColorCount}");
    }

    record struct TileMatch(Color[] colors, int mismatches, long colorDiff);

    static TileMatch?[] MatchImageTiles(List<(int x, int y, Color[] colors)> imageTiles, List<Color[]> tilesetTiles,
        (byte[] r, byte[] g, byte[] b) curves, int maxMismatches)
    {
        TileMatch?[] matches = new TileMatch?[imageTiles.Count];
        Parallel.For(0, imageTiles.Count, t =>
        {
            Color[] source = imageTiles[t].colors;
            int n = source.Length;
            int[] r = new int[n], g = new int[n], b = new int[n];
            bool[] opaque = new bool[n];
            for (int k = 0; k < n; k++)
            {
                opaque[k] = source[k].A != 0;
                r[k] = curves.r[source[k].R];
                g[k] = curves.g[source[k].G];
                b[k] = curves.b[source[k].B];
            }

            TileMatch? best = null;
            foreach (Color[] candidate in tilesetTiles)
            {
                int mismatchLimit = best?.mismatches ?? maxMismatches;
                int mismatches = 0;
                long colorDiff = 0;
                for (int k = 0; k < n && mismatches <= mismatchLimit; k++)
                {
                    Color c = candidate[k];
                    if (opaque[k] != (c.A != 0))
                    {
                        mismatches++;
                        continue;
                    }
                    if (!opaque[k]) continue;
                    int dr = Math.Abs(r[k] - c.R), dg = Math.Abs(g[k] - c.G), db = Math.Abs(b[k] - c.B);
                    if (dr > MaxChannelDiffForPixelMatch || dg > MaxChannelDiffForPixelMatch || db > MaxChannelDiffForPixelMatch) mismatches++;
                    else colorDiff += dr + dg + db;
                }
                if (mismatches > mismatchLimit) continue;
                if (best == null || mismatches < best.Value.mismatches || (mismatches == best.Value.mismatches && colorDiff < best.Value.colorDiff))
                {
                    best = new TileMatch(candidate, mismatches, colorDiff);
                }
            }
            matches[t] = best;
        });
        return matches;
    }

    // Screen captures are usually scrolled off the 8px grid. The right offset is the one where the most multi-color tiles have a pattern
    // that exists in the tileset
    static (int x, int y) GetBestGridOffset(Color[,] pixels, Dictionary<string, List<Color[]>> patternToTilesetPools, int TS)
    {
        int width = pixels.GetLength(1);
        int height = pixels.GetLength(0);
        int[] matchCounts = new int[TS * TS];
        Parallel.For(0, TS * TS, offset =>
        {
            int ox = offset % TS, oy = offset / TS;
            for (int ty = oy; ty + TS <= height; ty += TS)
            {
                for (int tx = ox; tx + TS <= width; tx += TS)
                {
                    (string pattern, Color[] pool, _) = GetTilePattern(pixels, tx, ty, TS);
                    if (pool.Length >= 2 && patternToTilesetPools.ContainsKey(pattern)) matchCounts[offset]++;
                }
            }
        });
        int best = Array.IndexOf(matchCounts, matchCounts.Max());
        return (best % TS, best / TS);
    }

    // Pairs from tiles whose pattern exactly matches a tileset tile with roughly similar colors, weighted by pixel count
    static List<(Color from, Color to, int weight)> GetPatternMatchCalibrationPairs(Color[,] pixels, List<(int x, int y, Color[] colors)> imageTiles,
        Dictionary<string, List<Color[]>> patternToTilesetPools, int TS)
    {
        List<(Color from, Color to, int weight)> pairs = [];
        foreach ((int tx, int ty, Color[] _) in imageTiles)
        {
            (string pattern, Color[] pool, int[] poolCounts) = GetTilePattern(pixels, tx, ty, TS);
            if (pool.Length < 2 || !patternToTilesetPools.TryGetValue(pattern, out List<Color[]>? candidates)) continue;

            Color[]? best = candidates.MinBy(candidate => GetWeightedPoolDiff(pool, poolCounts, candidate));
            if (best == null || GetWeightedPoolDiff(pool, poolCounts, best) > (long)MaxMeanChannelDiffForPatternMatch * 3 * TS * TS) continue;

            for (int k = 0; k < pool.Length; k++)
            {
                if (pool[k].A != 0) pairs.Add((pool[k], best[k], poolCounts[k]));
            }
        }
        return pairs;
    }

    static List<(Color from, Color to, int weight)> GetMatchCalibrationPairs(List<(int x, int y, Color[] colors)> imageTiles, TileMatch?[] matches)
    {
        List<(Color from, Color to, int weight)> pairs = [];
        for (int t = 0; t < imageTiles.Count; t++)
        {
            if (matches[t] is not TileMatch match) continue;
            Color[] source = imageTiles[t].colors;
            for (int k = 0; k < source.Length; k++)
            {
                if (source[k].A != 0 && match.colors[k].A != 0) pairs.Add((source[k], match.colors[k], 1));
            }
        }
        return pairs;
    }

    static (byte[] r, byte[] g, byte[] b) FitColorCurves(List<(Color from, Color to, int weight)> pairs)
    {
        return (
            FitChannelCurve(pairs.Select(p => (p.from.R, p.to.R, p.weight))),
            FitChannelCurve(pairs.Select(p => (p.from.G, p.to.G, p.weight))),
            FitChannelCurve(pairs.Select(p => (p.from.B, p.to.B, p.weight))));
    }

    // Color corrects with the winning pass's curves, then snaps to the nearest tileset color so new tiles share the tileset's palette.
    // Colors with no tileset color nearby (i.e. content unique to this screen) keep the corrected color
    static Color GetFillColor(Color color, (byte[] r, byte[] g, byte[] b) curves, HashSet<Color> tilesetColors, Dictionary<Color, Color> cache)
    {
        if (color.A == 0) return color;
        if (cache.TryGetValue(color, out Color cached)) return cached;

        Color corrected = Color.FromArgb(color.A, curves.r[color.R], curves.g[color.G], curves.b[color.B]);
        Color? best = null;
        int bestDist = int.MaxValue;
        foreach (Color candidate in tilesetColors)
        {
            int dr = Math.Abs(corrected.R - candidate.R), dg = Math.Abs(corrected.G - candidate.G), db = Math.Abs(corrected.B - candidate.B);
            if (dr > MaxChannelDiffForPixelMatch || dg > MaxChannelDiffForPixelMatch || db > MaxChannelDiffForPixelMatch) continue;
            int dist = dr * dr + dg * dg + db * db;
            if (dist < bestDist)
            {
                bestDist = dist;
                best = candidate;
            }
        }

        cache[color] = best ?? corrected;
        return cache[color];
    }

    // Never overwrites: picks the first free <name><suffix>.png, <name><suffix>_2.png, ...
    static FilePath? GetMatchTilesetColorsOutputPath(FilePath sourcePath, string baseSuffix)
    {
        for (int n = 1; n <= 100; n++)
        {
            string suffix = n == 1 ? baseSuffix : $"{baseSuffix}_{n}";
            FilePath path = FilePath.New(sourcePath.fullPathNoExt + suffix + ".png");
            if (!path.Exists()) return path;
        }
        return null;
    }

    // Pattern is each pixel's index into the pool, where the pool is the tile's colors in order of first appearance (same scheme as tile hashes)
    static (string pattern, Color[] pool, int[] poolCounts) GetTilePattern(Color[,] pixels, int x0, int y0, int TS)
    {
        List<Color> pool = [];
        List<int> poolCounts = [];
        char[] pattern = new char[TS * TS];
        for (int y = 0; y < TS; y++)
        {
            for (int x = 0; x < TS; x++)
            {
                Color color = pixels[y0 + y, x0 + x];
                if (color.A == 0) color = Color.Transparent;
                int index = pool.IndexOf(color);
                if (index < 0)
                {
                    index = pool.Count;
                    pool.Add(color);
                    poolCounts.Add(0);
                }
                poolCounts[index]++;
                pattern[y * TS + x] = (char)(index + 1);
            }
        }
        return (new string(pattern), pool.ToArray(), poolCounts.ToArray());
    }

    static long GetWeightedPoolDiff(Color[] pool, int[] poolCounts, Color[] candidate)
    {
        long total = 0;
        for (int k = 0; k < pool.Length; k++)
        {
            if ((pool[k].A == 0) != (candidate[k].A == 0)) return long.MaxValue;
            int diff = Math.Abs(pool[k].R - candidate[k].R) + Math.Abs(pool[k].G - candidate[k].G) + Math.Abs(pool[k].B - candidate[k].B);
            total += (long)diff * poolCounts[k];
        }
        return total;
    }

    // Lookup table from source channel value to target, from the weighted average target at each known source value, linearly
    // interpolated between known values and offset-extrapolated past the ends. Identity if there are no samples
    static byte[] FitChannelCurve(IEnumerable<(byte from, byte to, int weight)> samples)
    {
        Dictionary<int, (long weightedSum, long totalWeight)> sums = [];
        foreach ((byte from, byte to, int weight) in samples)
        {
            (long weightedSum, long totalWeight) = sums.GetValueOrDefault(from);
            sums[from] = (weightedSum + (long)to * weight, totalWeight + weight);
        }

        List<(int from, double to)> points = sums
            .Where(kvp => kvp.Value.totalWeight > 0)
            .Select(kvp => (kvp.Key, (double)kvp.Value.weightedSum / kvp.Value.totalWeight))
            .OrderBy(p => p.Key)
            .ToList();

        byte[] curve = new byte[256];
        for (int v = 0; v < 256; v++)
        {
            double mapped;
            if (points.Count == 0) mapped = v;
            else if (v <= points[0].from) mapped = v + (points[0].to - points[0].from);
            else if (v >= points[^1].from) mapped = v + (points[^1].to - points[^1].from);
            else
            {
                int upper = points.FindIndex(p => p.from >= v);
                (int x1, double y1) = points[upper - 1];
                (int x2, double y2) = points[upper];
                mapped = y1 + (y2 - y1) * (v - x1) / (x2 - x1);
            }
            curve[v] = (byte)Math.Clamp((int)Math.Round(mapped), 0, 255);
        }
        return curve;
    }
}
