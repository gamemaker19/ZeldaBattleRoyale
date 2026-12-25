namespace SkinConversion;

using System.IO;
using System.IO.Compression;
using System.Security.Cryptography;
using Shared;

public record struct PreviewRect(int x1, int y1, int x2, int y2)
{
    public int w => x2 - x1;
    public int h => y2 - y1;
}

// A skin folder's conversion is cached as generated.bin in the folder, keyed by SkinConverter.Version, the link frame data, the preview
// rects and the skin's source file, so changing any of them redoes the conversion. Shared by the game, which converts skins on load, and
// the skin export, which converts the game's own skins ahead of time so players don't have to
public static class SkinCache
{
    public const string ZsprFileName = "skin.zspr";
    public const string PngFileName = "skin.png";
    public const string GeneratedFileName = "generated.bin";
    const int MaxCachedSize = 4096;

    // Menus draw skins with these sprites' first frames, which are kept in the preview along with the palette swatch, so they never
    // need the full spritesheet
    public static readonly string[] PreviewSpriteNames = ["char_idle_down", "char_map_dungeon"];

    // Each preview sprite's first frame, then the palette swatch in the bottom right corner of the spritesheet
    public static List<PreviewRect> GetPreviewRects(Func<string, PreviewRect> getFirstFrameRect, int spritesheetWidth, int spritesheetHeight)
    {
        List<PreviewRect> rects = PreviewSpriteNames.Select(getFirstFrameRect).ToList();
        rects.Add(GetPaletteSwatchRect(spritesheetWidth, spritesheetHeight));
        return rects;
    }

    static PreviewRect GetPaletteSwatchRect(int spritesheetWidth, int spritesheetHeight)
    {
        int size = SkinConverter.PaletteMappingSize;
        return new PreviewRect(spritesheetWidth - size, spritesheetHeight - size, spritesheetWidth, spritesheetHeight);
    }

    // skin.zspr wins if both exist. Null if the folder has neither
    public static FilePath? GetSourceFilePath(FolderPath skinFolderPath)
    {
        FilePath zsprFilePath = skinFolderPath.AppendFile(ZsprFileName);
        if (zsprFilePath.Exists()) return zsprFilePath;
        FilePath pngFilePath = skinFolderPath.AppendFile(PngFileName);
        return pngFilePath.Exists() ? pngFilePath : null;
    }

    // Everything the conversion depends on besides SkinConverter.Version, which generated.bin stores separately. dataHash comes from
    // SkinData.CreateConverter
    public static string GetCacheKey(string dataHash, List<PreviewRect> previewRects, FilePath sourceFilePath, byte[] sourceBytes)
    {
        string previewRectsKey = string.Join(";", previewRects.Select(rect => $"{rect.x1},{rect.y1},{rect.x2},{rect.y2}"));
        return $"{dataHash}_{previewRectsKey}_{sourceFilePath.ext}_{Convert.ToHexString(SHA256.HashData(sourceBytes))}";
    }

    // The rects side by side, top aligned. The swatch comes from this spritesheet's own corner, since a converted skin's spritesheet
    // isn't the same size as the default skin's char.png the rects are laid out from
    public static RgbaImage CreatePreview(RgbaImage spritesheet, List<PreviewRect> previewRects)
    {
        RgbaImage preview = new(previewRects.Sum(rect => rect.w), previewRects.Max(rect => rect.h));
        int x = 0;
        for (int i = 0; i < previewRects.Count; i++)
        {
            PreviewRect rect = i == previewRects.Count - 1 ? GetPaletteSwatchRect(spritesheet.width, spritesheet.height) : previewRects[i];
            preview.DrawImage(spritesheet, x, 0, rect.x1, rect.y1, rect.w, rect.h, overwrite: true);
            x += rect.w;
        }
        return preview;
    }

    // SkinConverter.Version as an int, the cache key as a string, the preview's width and height as ints and its RGBA pixels, then the
    // spritesheet's width and height as ints and its RGBA pixels compressed with DeflateStream. A stale, corrupt or unreadable one just
    // means converting again
    public static void TryReadGenerated(FolderPath skinFolderPath, string cacheKey, bool readSpritesheet, out RgbaImage? preview, out RgbaImage? spritesheet)
    {
        preview = null;
        spritesheet = null;
        FilePath generatedFilePath = skinFolderPath.AppendFile(GeneratedFileName);
        if (!generatedFilePath.Exists()) return;

        try
        {
            using MemoryStream memoryStream = new(generatedFilePath.ReadAllBytes());
            using BinaryReader reader = new(memoryStream);
            if (reader.ReadInt32() != SkinConverter.Version) return;
            if (reader.ReadString() != cacheKey) return;

            if (!TryReadSize(reader, out int previewWidth, out int previewHeight)) return;
            byte[] previewPixels = new byte[previewWidth * previewHeight * 4];
            reader.BaseStream.ReadExactly(previewPixels);
            RgbaImage readPreview = new(previewWidth, previewHeight, previewPixels);
            if (!readSpritesheet)
            {
                preview = readPreview;
                return;
            }

            if (!TryReadSize(reader, out int width, out int height)) return;
            byte[] pixels = new byte[width * height * 4];
            using DeflateStream deflateStream = new(memoryStream, CompressionMode.Decompress);
            deflateStream.ReadExactly(pixels);
            preview = readPreview;
            spritesheet = new RgbaImage(width, height, pixels);
        }
        // FormatException is a corrupt string length prefix
        catch (Exception e) when (e is IOException || e is UnauthorizedAccessException || e is InvalidDataException || e is EndOfStreamException || e is FormatException || e is OverflowException)
        {
        }
    }

    static bool TryReadSize(BinaryReader reader, out int width, out int height)
    {
        width = reader.ReadInt32();
        height = reader.ReadInt32();
        return width > 0 && height > 0 && width <= MaxCachedSize && height <= MaxCachedSize;
    }

    // A skin folder that can't be written to (i.e. a read only install) just converts on every launch
    public static void TryWriteGenerated(FolderPath skinFolderPath, string cacheKey, RgbaImage preview, RgbaImage spritesheet)
    {
        try
        {
            using MemoryStream memoryStream = new();
            using (BinaryWriter writer = new(memoryStream, System.Text.Encoding.UTF8, leaveOpen: true))
            {
                writer.Write(SkinConverter.Version);
                writer.Write(cacheKey);
                writer.Write(preview.width);
                writer.Write(preview.height);
                writer.Write(preview.pixels);
                writer.Write(spritesheet.width);
                writer.Write(spritesheet.height);
            }
            using (DeflateStream deflateStream = new(memoryStream, CompressionLevel.Optimal, leaveOpen: true))
            {
                deflateStream.Write(spritesheet.pixels);
            }
            skinFolderPath.AppendFile(GeneratedFileName).WriteAllBytes(memoryStream.ToArray());
        }
        catch (Exception e) when (e is IOException || e is UnauthorizedAccessException)
        {
        }
    }
}
