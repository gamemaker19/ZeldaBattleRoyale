using SFML.Graphics;
using SFML.System;
using Shared;
using System.Text;

namespace Royale2D
{
    public class FontCharData
    {
        public int index;
        public int width;

        public FontCharData(int index, int width)
        {
            this.index = index;
            this.width = width;
        }
    }

    public class BitmapFont
    {
        public string textureName;
        public int cellSize;
        public int columnCount;
        public int maxCharWidth;
        public int charHeight;
        public int paddingX;
        public float scale = 1;
        public int textureCharHeight;
        public Vector2f drawOffset;
        public Dictionary<char, FontCharData> charMap = new Dictionary<char, FontCharData>();
        public Texture texture => Assets.textures[textureName];

        public BitmapFont(string textureName, int cellSize, int columnCount, int maxCharWidth, int charHeight, Dictionary<char, FontCharData> charMap, int paddingX = 0)
        {
            this.textureName = textureName;
            this.cellSize = cellSize;
            this.columnCount = columnCount;
            this.maxCharWidth = maxCharWidth;
            this.charHeight = charHeight;
            this.charMap = charMap;
            this.paddingX = paddingX;
            textureCharHeight = charHeight;
        }

        // Same glyphs drawn at the given scale from a recolored copy of the texture, with metrics in scaled screen pixels
        public BitmapFont CreateScaled(float scale, string textureName)
        {
            return new BitmapFont(textureName, cellSize, columnCount, (int)MathF.Ceiling(maxCharWidth * scale), (int)MathF.Ceiling(charHeight * scale), charMap, paddingX)
            {
                scale = scale,
                textureCharHeight = charHeight,
                drawOffset = new Vector2f(1, 0.5f)
            };
        }

        // Single line width, matching how Drawer.DrawText lays out characters
        public int GetTextWidth(TextSource text, int letterSpacing = 0)
        {
            float width = 0;
            for (int i = 0; i < text.Length; i++)
            {
                width += GetCharWidth(text[i], letterSpacing);
            }
            return (int)MathF.Ceiling(width);
        }

        float GetCharWidth(char c, int letterSpacing)
        {
            if (!charMap.TryGetValue(c, out FontCharData? charData))
            {
                charData = charMap['?'];
            }
            return (charData.width + paddingX + letterSpacing) * scale;
        }

        // Breaks lines at spaces, and mid-word only for words too wide to fit on a line of their own. Existing newlines are kept
        public List<string> WrapText(string text, int maxWidth, int letterSpacing = 0)
        {
            List<string> lines = new();
            StringBuilder line = new();
            float spaceWidth = GetCharWidth(' ', letterSpacing);
            foreach (string paragraph in text.Replace("\r\n", "\n").Split('\n'))
            {
                float lineWidth = 0;
                foreach (string word in paragraph.Split(' '))
                {
                    if (line.Length > 0 && lineWidth + spaceWidth + GetTextWidth(word, letterSpacing) > maxWidth)
                    {
                        lines.Add(line.ToString());
                        line.Clear();
                        lineWidth = 0;
                    }
                    if (line.Length > 0)
                    {
                        line.Append(' ');
                        lineWidth += spaceWidth;
                    }
                    foreach (char c in word)
                    {
                        float charWidth = GetCharWidth(c, letterSpacing);
                        if (line.Length > 0 && lineWidth + charWidth > maxWidth)
                        {
                            lines.Add(line.ToString());
                            line.Clear();
                            lineWidth = 0;
                        }
                        line.Append(c);
                        lineWidth += charWidth;
                    }
                }
                lines.Add(line.ToString());
                line.Clear();
            }
            return lines;
        }

        // Trims the end of the text so it fits in maxWidth with "..." appended
        public string Ellipsize(string text, int maxWidth, int letterSpacing = 0)
        {
            const string Ellipsis = "...";
            int ellipsisWidth = GetTextWidth(Ellipsis, letterSpacing);
            int length = text.Length;
            while (length > 0 && GetTextWidth(text[..length], letterSpacing) + ellipsisWidth > maxWidth)
            {
                length--;
            }
            return text[..length].TrimEnd() + Ellipsis;
        }

        public static bool isSmallTextSharp => Options.main.sharpSmallText && Options.main.highFidelity;

        public static BitmapFont FromFontType(FontType fontType)
        {
            if (fontType == FontType.Small)
            {
                return Assets.bitmapFonts[isSmallTextSharp ? "small_sharp" : "small"];
            }
            else if (fontType == FontType.NumberHUD)
            {
                return Assets.bitmapFonts["number_hud"];
            }
            else if (fontType == FontType.NumberWorld)
            {
                return Assets.bitmapFonts["number_world"];
            }
            else
            {
                return Assets.bitmapFonts["menu"];
            }
        }
    }
}
