using SFML.Graphics;
using SFML.System;
using Shared;
using SkinConversion;
using Image = SFML.Graphics.Image;
using Color = SFML.Graphics.Color;

namespace Royale2D
{
    // Owns a skin's base spritesheet and its palette mapping, which the palette shader uses to recolor the skin for mail.
    //
    // Palette mapping is the bottom right 8x8 pixels of the spritesheet, read as pairs of rows (16 colors each):
    // rows 0-1 are the original colors, rows 2-3 replace them for blue mail, rows 4-5 for red mail. Rows 6-7 are unused for now.
    // Slot 0 of the blue and red mail rows holds the power glove and titan's mitt colors, which replace the hand slot of any mail palette.
    // skin.json metadata. Only the fields the engine needs are read, the rest is kept for credits and reference
    public class SkinDataModel
    {
        public string name = "";
        public string shortName = "";
        public List<string> tags = [];
    }

    public class Skin
    {
        public const int PaletteMappingSize = 8;
        public const int PaletteColorCount = PaletteMappingSize * 2;
        public const int MailLevelCount = 3;    // Green (original), blue, red
        public const int GloveLevelCount = 3;   // None, power glove, titan's mitt
        const int GloveSlot = 13;
        static readonly Color[] VanillaGloveColors = [new Color(0xB0, 0xB8, 0xA0), new Color(0xB0, 0xD8, 0x00)];

        // Identifies the skin in options, netcode and replays, so it must be stable and the same on every client
        public string name;
        public string displayName;
        // Fits a player name, for where a skin names its wearer, i.e. bots
        public string shortName;
        public List<string> tags = [];
        // The tag the skins menu's tag sort groups this skin under (see Assets.SetSkinPrimaryTags). Null if untagged
        public string? primaryTag;

        public bool isDefault => name == Assets.DefaultSkinName;

        // Indexed by mail level, so palettes[0] is the original colors
        public Color[][] palettes = new Color[MailLevelCount][];
        // Indexed by glove level - 1
        readonly Color[] gloveColors =new Color[GloveLevelCount - 1];

        // From the skin's voices folder. Played instead of the default voices, see Character.GetVoice
        public readonly VoiceSet voices = new(VoiceSet.SkinVoiceLoudness);
        // From the voices folder's voices.txt. The skin whose voices fill in any this skin doesn't have
        public string voicesSkinName = "";

        // Created on first use, since shaders are loaded after skins. Shader instances are indexed by GetPaletteRow, [0] is always null (original colors)
        Texture? paletteTexture;
        readonly ShaderInstance?[] paletteShaderInstances = new ShaderInstance?[MailLevelCount * GloveLevelCount];

        // Null for the default skin, whose spritesheet is always loaded
        readonly FolderPath? folderPath;
        Texture? loadedTexture;
        public Texture previewTexture;

        // The full spritesheet. Matches load their skins up front (Assets.LoadMatchSkins), so this only loads here as a fallback
        public Texture texture => loadedTexture ??= LoadTexture();
        public bool isLoaded => loadedTexture != null;

        // preview comes from SkinLoader, laid out by Assets.skinPreviewRects
        public Skin(string name, string displayName, string shortName, FolderPath folderPath, RgbaImage preview)
        {
            this.name = name;
            this.displayName = displayName;
            this.shortName = shortName;
            this.folderPath = folderPath;
            previewTexture = CreatePreview(preview);
        }

        // For skins whose texture is already loaded and shared elsewhere, i.e. the default skin's spritesheet
        public Skin(string name, string displayName, string shortName, Texture texture)
        {
            this.name = name;
            this.displayName = displayName;
            this.shortName = shortName;
            loadedTexture = texture;

            using Image image = texture.CopyToImage();
            previewTexture = CreatePreview(SkinCache.CreatePreview(new RgbaImage((int)image.Size.X, (int)image.Size.Y, image.Pixels), Assets.skinPreviewRects));
        }

        // The parts of a skin's spritesheet its preview keeps, see SkinCache.GetPreviewRects
        public static List<PreviewRect> GetPreviewRects(Vector2u spritesheetSize)
        {
            return SkinCache.GetPreviewRects(spriteName =>
            {
                IntRect rect = Assets.sprites[spriteName].frames[0].rect;
                return new PreviewRect(rect.x1, rect.y1, rect.x2, rect.y2);
            }, (int)spritesheetSize.X, (int)spritesheetSize.Y);
        }

        // For SpriteInstance.Render's overrideSourceRect, along with previewTexture as its overrideTexture
        public IntRect GetPreviewSourceRect(string spriteName)
        {
            int x = 0;
            int index = Array.IndexOf(SkinCache.PreviewSpriteNames, spriteName);
            for (int i = 0; i < index; i++)
            {
                x += Assets.skinPreviewRects[i].w;
            }
            PreviewRect rect = Assets.skinPreviewRects[index];
            return new IntRect(x, 0, x + rect.w, rect.h);
        }

        Texture CreatePreview(RgbaImage preview)
        {
            using Image image = new((uint)preview.width, (uint)preview.height, preview.pixels);
            ReadPalettes(image, (uint)preview.width - PaletteMappingSize);
            return new Texture(image);
        }

        // A skin removed or broken since startup (i.e. a modder renaming its folder with the game open) draws as the default skin instead
        // of crashing the match. A copy, since Unload disposes it
        Texture LoadTexture()
        {
            try
            {
                using Image image = SkinLoader.LoadSpritesheet(folderPath!, Assets.skinPreviewRects);
                return new Texture(image);
            }
            catch (Exception)
            {
                return new Texture(Assets.defaultSkin.texture);
            }
        }

        // Never while a world may still draw with the texture. The default skin's stays loaded
        public void Unload()
        {
            voices.Unload();
            if (folderPath == null || loadedTexture == null) return;
            loadedTexture.Dispose();
            loadedTexture = null;
        }

        // The palette swatch is the preview's last rect, top aligned
        void ReadPalettes(Image image, uint startX)
        {
            for (int mailLevel = 0; mailLevel < MailLevelCount; mailLevel++)
            {
                palettes[mailLevel] = new Color[PaletteColorCount];
            }

            for (int mailLevel = 0; mailLevel < MailLevelCount; mailLevel++)
            {
                for (int i = 0; i < PaletteColorCount; i++)
                {
                    uint x = (uint)(i % PaletteMappingSize);
                    uint y = (uint)((mailLevel * 2) + (i / PaletteMappingSize));
                    palettes[mailLevel][i] = image.GetPixel(startX + x, y);
                }
                if (mailLevel > 0)
                {
                    // A skin PNG whose artist left the glove slots black would get black hands, so those get the vanilla colors
                    Color gloveColor = palettes[mailLevel][0];
                    gloveColors[mailLevel - 1] = gloveColor.R == 0 && gloveColor.G == 0 && gloveColor.B == 0 ? VanillaGloveColors[mailLevel - 1] : gloveColor;
                    gloveColors[mailLevel - 1].A = 255;
                }
                // Index 0 is the SNES transparent slot. Its placeholder color (usually black) can collide with a real palette color and hijack it,
                // so clear it to make the palette shader never match it
                palettes[mailLevel][0] = Color.Transparent;
            }
        }

        static int GetPaletteRow(int mailLevel, int gloveLevel)
        {
            return (mailLevel * GloveLevelCount) + gloveLevel;
        }

        // Returns null for the original colors (no mail or glove) or if shaders are unsupported, in which case the base texture is drawn as-is
        public ShaderInstance? GetPaletteShaderInstance(int mailLevel, int gloveLevel)
        {
            if (mailLevel < 0 || mailLevel >= MailLevelCount || gloveLevel < 0 || gloveLevel >= GloveLevelCount) return null;
            int row = GetPaletteRow(mailLevel, gloveLevel);
            if (row == 0) return null;

            ShaderInstance? shaderInstance = paletteShaderInstances[row];
            if (shaderInstance != null) return shaderInstance;

            shaderInstance = Assets.CreateShaderInstance("palette");
            if (shaderInstance == null) return null;

            paletteTexture ??= CreatePaletteTexture();
            shaderInstance.SetUniform("paletteTexture", paletteTexture);
            shaderInstance.SetUniform("palette", row);
            paletteShaderInstances[row] = shaderInstance;
            return shaderInstance;
        }

        // One row per mail and glove level pair (see GetPaletteRow), one column per palette color
        Texture CreatePaletteTexture()
        {
            using Image image = new Image(PaletteColorCount, MailLevelCount * GloveLevelCount, Color.Transparent);
            for (int mailLevel = 0; mailLevel < MailLevelCount; mailLevel++)
            {
                for (int gloveLevel = 0; gloveLevel < GloveLevelCount; gloveLevel++)
                {
                    uint row = (uint)GetPaletteRow(mailLevel, gloveLevel);
                    for (int i = 0; i < PaletteColorCount; i++)
                    {
                        Color color = gloveLevel > 0 && i == GloveSlot ? gloveColors[gloveLevel - 1] : palettes[mailLevel][i];
                        image.SetPixel((uint)i, row, color);
                    }
                }
            }
            return new Texture(image);
        }
    }
}
