namespace SkinConversion;

// A plain RGBA8 pixel buffer, so skin conversion runs the same in the engine (SFML, any OS) and editor (SkiaSharp) without either library.
// Drawing matches what the editor's SkiaSharp BitmapDrawer did at integer coordinates with no scaling, so converted skins come out pixel identical
public class RgbaImage
{
    public int width;
    public int height;
    public byte[] pixels;

    public RgbaImage(int width, int height)
    {
        this.width = width;
        this.height = height;
        pixels = new byte[width * height * 4];
    }

    public RgbaImage(int width, int height, byte[] pixels)
    {
        if (pixels.Length != width * height * 4) throw new Exception($"Expected {width * height * 4} bytes of pixel data for a {width}x{height} image, got {pixels.Length}");
        this.width = width;
        this.height = height;
        this.pixels = pixels;
    }

    public byte GetAlpha(int x, int y) => pixels[((y * width) + x) * 4 + 3];

    public void SetPixel(int x, int y, byte r, byte g, byte b, byte a)
    {
        int i = ((y * width) + x) * 4;
        pixels[i] = r;
        pixels[i + 1] = g;
        pixels[i + 2] = b;
        pixels[i + 3] = a;
    }

    // Flips mirror the source rect in place, like flipping around the destination rect's center. Pixels outside this image are clipped.
    // overwrite copies source pixels as is (alpha included), otherwise they're alpha blended over existing pixels
    public void DrawImage(RgbaImage source, int dx, int dy, int sx = 0, int sy = 0, int sw = -1, int sh = -1, bool flipX = false, bool flipY = false, bool overwrite = false)
    {
        if (sw == -1) sw = source.width;
        if (sh == -1) sh = source.height;

        for (int y = 0; y < sh; y++)
        {
            int destY = dy + y;
            int srcY = sy + (flipY ? sh - 1 - y : y);
            if (destY < 0 || destY >= height || srcY < 0 || srcY >= source.height) continue;

            for (int x = 0; x < sw; x++)
            {
                int destX = dx + x;
                int srcX = sx + (flipX ? sw - 1 - x : x);
                if (destX < 0 || destX >= width || srcX < 0 || srcX >= source.width) continue;

                int s = ((srcY * source.width) + srcX) * 4;
                int d = ((destY * width) + destX) * 4;
                if (overwrite)
                {
                    Array.Copy(source.pixels, s, pixels, d, 4);
                }
                else
                {
                    BlendPixel(source.pixels, s, d);
                }
            }
        }
    }

    // Source over blending. Fully transparent pixels are stored as all zeros, like a premultiplied bitmap would save them
    void BlendPixel(byte[] src, int s, int d)
    {
        int srcA = src[s + 3];
        if (srcA == 0) return;
        if (srcA == 255)
        {
            Array.Copy(src, s, pixels, d, 4);
            return;
        }

        int destA = pixels[d + 3];
        int outA = srcA + (destA * (255 - srcA) / 255);
        for (int c = 0; c < 3; c++)
        {
            int premultiplied = (src[s + c] * srcA) + (pixels[d + c] * destA * (255 - srcA) / 255);
            pixels[d + c] = (byte)(premultiplied / outA);
        }
        pixels[d + 3] = (byte)outA;
    }

    // Crops to the rect x1..x2, y1..y2 inclusive, grown to include any non-transparent pixel outside it.
    // Returns false and leaves the image unchanged if the resulting rect is empty
    public bool Trim(int left, int right, int top, int bottom)
    {
        for (int y = 0; y < height; y++)
        {
            for (int x = 0; x < width; x++)
            {
                if (GetAlpha(x, y) > 0)
                {
                    if (x < left) left = x;
                    if (x > right) right = x;
                    if (y < top) top = y;
                    if (y > bottom) bottom = y;
                }
            }
        }

        if (left > right || top > bottom) return false;

        Crop(left, top, right - left + 1, bottom - top + 1);
        return true;
    }

    // Keeps the region starting at x, y. Parts outside the current image come out transparent
    public void Crop(int x, int y, int newWidth, int newHeight)
    {
        RgbaImage cropped = new(newWidth, newHeight);
        cropped.DrawImage(this, 0, 0, x, y, newWidth, newHeight, overwrite: true);
        width = newWidth;
        height = newHeight;
        pixels = cropped.pixels;
    }
}
