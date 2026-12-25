// Parts of this file are ported from ZSpriteTools (https://github.com/sosuke3/ZSpriteTools), under this license:
//
// MIT License
//
// Copyright (c) 2017 Josh Neta
//
// Permission is hereby granted, free of charge, to any person obtaining a copy
// of this software and associated documentation files (the "Software"), to deal
// in the Software without restriction, including without limitation the rights
// to use, copy, modify, merge, publish, distribute, sublicense, and/or sell
// copies of the Software, and to permit persons to whom the Software is
// furnished to do so, subject to the following conditions:
//
// The above copyright notice and this permission notice shall be included in all
// copies or substantial portions of the Software.
//
// THE SOFTWARE IS PROVIDED "AS IS", WITHOUT WARRANTY OF ANY KIND, EXPRESS OR
// IMPLIED, INCLUDING BUT NOT LIMITED TO THE WARRANTIES OF MERCHANTABILITY,
// FITNESS FOR A PARTICULAR PURPOSE AND NONINFRINGEMENT. IN NO EVENT SHALL THE
// AUTHORS OR COPYRIGHT HOLDERS BE LIABLE FOR ANY CLAIM, DAMAGES OR OTHER
// LIABILITY, WHETHER IN AN ACTION OF CONTRACT, TORT OR OTHERWISE, ARISING FROM,
// OUT OF OR IN CONNECTION WITH THE SOFTWARE OR THE USE OR OTHER DEALINGS IN THE
// SOFTWARE.

namespace SkinConversion;

using System.Text;

// Reads .zspr files, the ALTTPR (A Link to the Past Randomizer) skin format, and renders them as an ALTTPR skin PNG.
// Ported from ZSpriteTools (license above), only the parts needed to read a player sprite.
//
// A .zspr holds 896 SNES 8x8 tiles of 4bpp palette indexes, and 62 colors: green, blue and red mail and bunny palettes (15 each),
// then 2 glove colors (older files have 60 and get the vanilla glove colors)
public class ZSprite
{
    public const int TileCount = 896;
    public const int TileSize = 8;
    const int TilesPerRow = 16;
    const int TileByteCount = 32;
    const int PixelDataLength = TileCount * TileByteCount;
    const int MailPaletteColorCount = 15;
    const int PlayerPaletteColorCount = 60;
    const int HeaderLength = 29;

    // Per tile, 64 palette indexes (0 is transparent, n is palette color n - 1)
    public byte[][] tiles;
    // At least 62 colors. Only the first paletteColorCount come from the file
    public (byte r, byte g, byte b)[] palette;
    int paletteColorCount;

    public ZSprite(byte[] rawData)
    {
        ValidateHeader(rawData);

        int pixelDataOffset = (int)BitConverter.ToUInt32(rawData, 9);
        int paletteDataOffset = (int)BitConverter.ToUInt32(rawData, 15);
        int paletteDataLength = BitConverter.ToUInt16(rawData, 19);

        tiles = new byte[TileCount][];
        for (int i = 0; i < TileCount; i++)
        {
            tiles[i] = DecodeTile(rawData, pixelDataOffset + (i * TileByteCount));
        }

        paletteColorCount = paletteDataLength / 2;
        palette = new (byte, byte, byte)[Math.Max(paletteColorCount, PlayerPaletteColorCount + 2)];
        for (int i = 0; i < paletteColorCount; i++)
        {
            palette[i] = DecodeColor(BitConverter.ToUInt16(rawData, paletteDataOffset + (i * 2)));
        }
        if (paletteColorCount == PlayerPaletteColorCount)
        {
            palette[60] = DecodeColor(0x52F6);
            palette[61] = DecodeColor(0x0376);
            paletteColorCount += 2;
        }
    }

    // The skin's name, as its author set it. Only reads the header, so it's cheap
    public static string ReadDisplayName(byte[] rawData)
    {
        ValidateHeader(rawData);
        int displayNameEnd = GetUnicodeNullTerminator(rawData, HeaderLength);
        return Encoding.Unicode.GetString(rawData, HeaderLength, displayNameEnd - HeaderLength).Trim();
    }

    // Checked in longs, since a corrupt file's offsets can be anything
    static void ValidateHeader(byte[] rawData)
    {
        if (rawData.Length < HeaderLength || rawData[0] != 'Z' || rawData[1] != 'S' || rawData[2] != 'P' || rawData[3] != 'R')
        {
            throw new Exception("Not a .zspr file (it doesn't start with the ZSPR header)");
        }

        long pixelDataOffset = BitConverter.ToUInt32(rawData, 9);
        int pixelDataLength = BitConverter.ToUInt16(rawData, 13);
        long paletteDataOffset = BitConverter.ToUInt32(rawData, 15);
        int paletteDataLength = BitConverter.ToUInt16(rawData, 19);

        if (pixelDataLength != PixelDataLength)
        {
            throw new Exception($"Not a player sprite .zspr file (its pixel data is {pixelDataLength} bytes, a player sprite's is {PixelDataLength})");
        }
        if (paletteDataLength < PlayerPaletteColorCount * 2)
        {
            throw new Exception($"Not a player sprite .zspr file (its palette has {paletteDataLength / 2} colors, a player sprite needs at least {PlayerPaletteColorCount})");
        }
        if (pixelDataOffset + pixelDataLength > rawData.Length || paletteDataOffset + paletteDataLength > rawData.Length)
        {
            throw new Exception($"The .zspr file is cut off or corrupt (its header points past the end of the {rawData.Length} byte file)");
        }
    }

    static int GetUnicodeNullTerminator(byte[] rawData, int offset)
    {
        for (int i = offset; i + 1 < rawData.Length; i += 2)
        {
            if (rawData[i] == 0 && rawData[i + 1] == 0) return i;
        }
        return offset;
    }

    // SNES 4bpp planar: rows of bitplanes 0 and 1 interleaved in the first 16 bytes, bitplanes 2 and 3 in the last 16
    static byte[] DecodeTile(byte[] rawData, int offset)
    {
        byte[] indexes = new byte[TileSize * TileSize];
        for (int i = 0; i < TileByteCount; i++)
        {
            int plane = (i % 2) + ((i / 16) * 2);
            int row = i % 16 / 2;
            byte tileByte = rawData[offset + i];
            for (int p = 0; p < 8; p++)
            {
                int bit = (tileByte >> (7 - p)) & 0x1;
                indexes[(row * 8) + p] |= (byte)(bit << plane);
            }
        }
        return indexes;
    }

    // SNES BGR555 to RGB, 5 bits per channel shifted into the top of each byte
    static (byte r, byte g, byte b) DecodeColor(ushort color)
    {
        return ((byte)((color & 0x001F) << 3), (byte)(((color & 0x03E0) >> 5) << 3), (byte)(((color & 0x7C00) >> 10) << 3));
    }

    // A PNG only stores colors, so two green mail slots with the same color can't be told apart by the engine's palette shader, and every
    // pixel of that color gets the first slot's blue/red mail replacement. SNES colors only use the top 5 bits of each channel, so duplicates
    // are nudged in the unused low bits to stay visually identical but distinct
    static (byte r, byte g, byte b)[] GetPaletteWithUniqueMailColors((byte r, byte g, byte b)[] palette)
    {
        var result = ((byte r, byte g, byte b)[])palette.Clone();
        HashSet<(byte, byte, byte)> usedColors = [];
        for (int i = 0; i < MailPaletteColorCount; i++)
        {
            var original = result[i];
            for (int nudge = 1; !usedColors.Add(result[i]) && nudge < 64; nudge++)
            {
                result[i] = ((byte)(original.r + nudge / 8), original.g, (byte)(original.b + nudge % 8));
            }
        }
        return result;
    }

    // The ALTTPR skin PNG layout: 128x448, tiles 16 per row drawn in green mail colors, and every palette in the bottom right 8x8 swatch.
    // Each pair of swatch rows holds one palette as 16 slots, slot n being palette color n - 1. Slot 0 is black for green mail and bunny,
    // and a glove color for blue and red mail
    public RgbaImage ToAlttprPng()
    {
        var colors = GetPaletteWithUniqueMailColors(palette);
        RgbaImage image = new(TilesPerRow * TileSize, TileCount / TilesPerRow * TileSize);

        for (int i = 0; i < TileCount; i++)
        {
            int tileX = i * TileSize % image.width;
            int tileY = i * TileSize / image.width * TileSize;
            for (int p = 0; p < TileSize * TileSize; p++)
            {
                byte index = tiles[i][p];
                if (index == 0) continue;
                var c = colors[index - 1];
                image.SetPixel(tileX + (p % TileSize), tileY + (p / TileSize), c.r, c.g, c.b, 255);
            }
        }

        int swatchX = image.width - SkinConverter.PaletteMappingSize;
        int swatchY = image.height - SkinConverter.PaletteMappingSize;
        for (int y = 0; y < SkinConverter.PaletteMappingSize; y++)
        {
            for (int x = 0; x < SkinConverter.PaletteMappingSize; x++)
            {
                (byte r, byte g, byte b) c = (0, 0, 0);
                if (x == 0 && y % 2 == 0)
                {
                    // Matches ZSpriteTools, which leaves the glove slots black for a palette of any size besides 60 or 62 colors
                    bool hasGloves = paletteColorCount == PlayerPaletteColorCount + 2;
                    if (y == 2 && hasGloves) c = colors[60];
                    else if (y == 4 && hasGloves) c = colors[61];
                }
                else
                {
                    int palettePair = y / 2;
                    c = colors[(palettePair * MailPaletteColorCount) + (x + ((y % 2) * 8)) - 1];
                }
                image.SetPixel(swatchX + x, swatchY + y, c.r, c.g, c.b, 255);
            }
        }

        return image;
    }
}
