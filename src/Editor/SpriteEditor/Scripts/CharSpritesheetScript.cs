using Editor;
using Shared;
using SkiaSharp;
using SkinConversion;

namespace SpriteEditor;

public partial class State
{
    const string CharSpritesheetName = "char.png";

    // Tells modders not to edit char.png. Goes in the empty space of the bottom row, between the last frame and the palette swatch
    const string CharDisclaimerFileName = "char_disclaimer.png";
    const int CharDisclaimerX = 327;
    const int CharDisclaimerY = 116;

    // char.png is the default skin, so it's converted from the base link skin exactly like any other skin and always matches their layout.
    // Rerun after changing how skins convert. Only the texture is regenerated: the char sprite JSONs' frame rects must keep matching the
    // skin layout, see src/SkinConversion/readme.md
    [Script("gcs", "Regenerate spritesheets/char.png (the default skin) from SkinConversion's base_link_skin.png. Overwrites char.png", "Skins")]
    public void GenerateCharSpritesheet(string[] args)
    {
        Spritesheet? charSpritesheet = spritesheets.FirstOrDefault(s => s.name == CharSpritesheetName);
        if (charSpritesheet == null)
        {
            Prompt.ShowError($"No {CharSpritesheetName} spritesheet in this workspace. Open the game's sprite workspace first.");
            return;
        }

        SkinConverter skinConverter = SkinData.CreateConverter(out _);
        RgbaImage spritesheet = skinConverter.Convert(DecodePng(SkinData.ReadEmbeddedFile(SkinData.BaseLinkSkinFileName)));
        spritesheet.DrawImage(DecodePng(SkinData.ReadEmbeddedFile(CharDisclaimerFileName)), CharDisclaimerX, CharDisclaimerY);

        SavePng(spritesheet, workspace.spritesheetPath.AppendFile(CharSpritesheetName));

        ReloadSpritesheet(charSpritesheet);
        Prompt.ShowMessage($"Regenerated {CharSpritesheetName} ({spritesheet.width}x{spritesheet.height}). Export the workspace to update the game's copy.");
    }

    static void SavePng(RgbaImage image, FilePath path)
    {
        SKBitmap bitmap = new(new SKImageInfo(image.width, image.height, SKColorType.Rgba8888, SKAlphaType.Unpremul));
        System.Runtime.InteropServices.Marshal.Copy(image.pixels, 0, bitmap.GetPixels(), image.pixels.Length);
        using BitmapDrawer drawer = new(bitmap);
        drawer.SaveBitmapToDisk(path);
    }

    static RgbaImage DecodePng(byte[] pngBytes)
    {
        using SKBitmap decoded = SKBitmap.Decode(pngBytes) ?? throw new Exception("Not a valid PNG image");
        using SKBitmap rgba = new(new SKImageInfo(decoded.Width, decoded.Height, SKColorType.Rgba8888, SKAlphaType.Unpremul));
        decoded.ScalePixels(rgba, SKFilterQuality.None);
        return new RgbaImage(decoded.Width, decoded.Height, rgba.Bytes);
    }
}
