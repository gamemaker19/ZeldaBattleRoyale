using System.Drawing;
using System.IO;
using System.Windows.Media.Imaging;
using System.Windows;
using Shared;
using System.Drawing.Imaging;
using System.Runtime.InteropServices;

namespace Editor;

public class BitmapHelpers
{
    // Use this instead of new Bitmap everywhere. Has important converison code
    public static Bitmap CreateBitmapFromFile(FilePath filePath)
    {
        var bitmap = new Bitmap(filePath.fullPath);
        if (IsIndexed(bitmap.PixelFormat))
        {
            return ConvertToRgb(bitmap);
        }
        else
        {
            return bitmap;
        }
    }

    public static void SaveBitmapToDisk(Bitmap bitmap, FilePath filePath)
    {
        using (MemoryStream memoryStream = new MemoryStream())
        {
            bitmap.Save(memoryStream, ImageFormat.Png);
            filePath.WriteAllBytes(memoryStream.ToArray());
        }
    }

    // Check if the image is in an indexed format
    static bool IsIndexed(PixelFormat format)
    {
        return format == PixelFormat.Format1bppIndexed ||
               format == PixelFormat.Format4bppIndexed ||
               format == PixelFormat.Format8bppIndexed;
    }

    // Convert an indexed bitmap to RGB format
    static Bitmap ConvertToRgb(Bitmap indexedBitmap)
    {
        // Create a new RGB Bitmap with the same dimensions
        Bitmap rgbBitmap = new Bitmap(indexedBitmap.Width, indexedBitmap.Height, PixelFormat.Format32bppArgb);

        // Copy the original DPI to avoid unintended scaling
        rgbBitmap.SetResolution(indexedBitmap.HorizontalResolution, indexedBitmap.VerticalResolution);

        using (Graphics g = Graphics.FromImage(rgbBitmap))
        {
            g.DrawImage(indexedBitmap, 0, 0);
        }

        return rgbBitmap;
    }

    const string ClipboardPngFormat = "PNG";

    // Tagged per process so a copy from another editor instance isn't mistaken for this one's
    static string ClipboardSourceTag => "MapEditor " + Environment.ProcessId;

    public static Bitmap? GetBitmapFromClipboard(out bool isCopiedFromThisProcess)
    {
        IDataObject? clipboardData = Clipboard.GetDataObject();
        isCopiedFromThisProcess = clipboardData?.GetData("Source") as string == ClipboardSourceTag;

        // The standard clipboard bitmap formats lose alpha, so prefer the PNG that apps like Aseprite also write
        if (clipboardData?.GetData(ClipboardPngFormat) is MemoryStream pngStream)
        {
            using (pngStream)
            {
                try
                {
                    using var pngBitmap = new Bitmap(pngStream);
                    return CopyToArgb32(pngBitmap);
                }
                catch (ArgumentException)
                {
                    // Not a decodable PNG, fall back to the standard bitmap formats
                }
            }
        }

        if (!Clipboard.ContainsImage()) return null;
        BitmapSource? bitmapSource = Clipboard.GetImage();
        if (bitmapSource == null) return null;

        using var memoryStream = new MemoryStream();
        var encoder = new PngBitmapEncoder();
        encoder.Frames.Add(BitmapFrame.Create(bitmapSource));
        encoder.Save(memoryStream);
        memoryStream.Seek(0, SeekOrigin.Begin);
        using var decodedBitmap = new Bitmap(memoryStream);
        Bitmap bitmap = CopyToArgb32(decodedBitmap);
        MakeOpaqueIfAllTransparent(bitmap);
        return bitmap;
    }

    // Copies raw bytes, since new Bitmap(image) draws through premultiplied alpha, which shifts semi transparent pixels and blacks out alpha 0 ones.
    // Also detaches the copy from the stream the source was decoded from
    static Bitmap CopyToArgb32(Bitmap source)
    {
        var rect = new Rectangle(0, 0, source.Width, source.Height);
        var copy = new Bitmap(source.Width, source.Height, PixelFormat.Format32bppArgb);
        BitmapData sourceData = source.LockBits(rect, ImageLockMode.ReadOnly, PixelFormat.Format32bppArgb);
        BitmapData copyData = copy.LockBits(rect, ImageLockMode.WriteOnly, PixelFormat.Format32bppArgb);
        try
        {
            var bytes = new byte[sourceData.Stride * source.Height];
            Marshal.Copy(sourceData.Scan0, bytes, 0, bytes.Length);
            Marshal.Copy(bytes, 0, copyData.Scan0, bytes.Length);
        }
        finally
        {
            source.UnlockBits(sourceData);
            copy.UnlockBits(copyData);
        }
        return copy;
    }

    // 24bpp clipboard images, and 32bpp ones that leave the alpha byte at 0, come through with every pixel at alpha 0
    static void MakeOpaqueIfAllTransparent(Bitmap bitmap)
    {
        var rect = new Rectangle(0, 0, bitmap.Width, bitmap.Height);
        BitmapData bitmapData = bitmap.LockBits(rect, ImageLockMode.ReadWrite, PixelFormat.Format32bppArgb);
        try
        {
            var bytes = new byte[bitmapData.Stride * bitmap.Height];
            Marshal.Copy(bitmapData.Scan0, bytes, 0, bytes.Length);

            for (int y = 0; y < bitmap.Height; y++)
            {
                for (int x = 0; x < bitmap.Width; x++)
                {
                    if (bytes[y * bitmapData.Stride + x * 4 + 3] != 0) return;
                }
            }

            for (int y = 0; y < bitmap.Height; y++)
            {
                for (int x = 0; x < bitmap.Width; x++)
                {
                    bytes[y * bitmapData.Stride + x * 4 + 3] = 255;
                }
            }
            Marshal.Copy(bytes, 0, bitmapData.Scan0, bytes.Length);
        }
        finally
        {
            bitmap.UnlockBits(bitmapData);
        }
    }

    // Apps that read the PNG keep transparency. Ones that only read the standard bitmap format get transparent pixels filled with nonPngBgColor
    public static void SetBitmapToClipboard(Bitmap bitmap, Color nonPngBgColor)
    {
        using var pngStream = new MemoryStream();
        bitmap.Save(pngStream, ImageFormat.Png);

        using var filledBitmap = new Bitmap(bitmap.Width, bitmap.Height, PixelFormat.Format32bppArgb);
        using (Graphics g = Graphics.FromImage(filledBitmap))
        {
            g.Clear(nonPngBgColor);
            g.DrawImage(bitmap, 0, 0, bitmap.Width, bitmap.Height);
        }

        var rect = new Rectangle(0, 0, filledBitmap.Width, filledBitmap.Height);
        BitmapData bitmapData = filledBitmap.LockBits(rect, ImageLockMode.ReadOnly, PixelFormat.Format32bppArgb);
        try
        {
            BitmapSource bitmapSource = BitmapSource.Create(
                filledBitmap.Width,
                filledBitmap.Height,
                96,
                96,
                System.Windows.Media.PixelFormats.Bgra32,
                null,
                bitmapData.Scan0,
                bitmapData.Stride * filledBitmap.Height,
                bitmapData.Stride);

            var dataObject = new DataObject();
            dataObject.SetImage(bitmapSource);
            dataObject.SetData(ClipboardPngFormat, new MemoryStream(pngStream.ToArray()));
            dataObject.SetData("Source", ClipboardSourceTag);
            Clipboard.SetDataObject(dataObject, true);
        }
        finally
        {
            filledBitmap.UnlockBits(bitmapData);
        }
    }
}
