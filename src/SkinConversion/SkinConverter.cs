namespace SkinConversion;

using Shared;

// Converts an ALTTPR skin PNG (see ZSprite.ToAlttprPng) into a ZBR skin spritesheet: every link sprite frame cut out with the same trims
// as the default skin's char.png, so it packs into the same layout and the char sprite JSONs work with any skin. The skin's palette
// swatch is stamped in the bottom right for the engine's mail palette shader.
//
// Everything that's the same for every skin (draw calls, trims, packing order) is worked out once in the constructor. Convert only reads
// that, so one converter can convert skins on several threads at once.
//
// Bump Version whenever the output changes for the same input, so cached conversions (generated.bin) are redone
public class SkinConverter
{
    public const int Version = 2;
    public const int PaletteMappingSize = 8;
    public const int AlttprPngWidth = 128;
    public const int AlttprPngHeight = 448;
    const int MaxSpritesheetSize = 1024;
    const int Padding = 1;

    record FrameRecipe(List<DrawCall> drawCalls, int minX, int minY, int width, int height, SpriteTrimData trimData);

    // In packing order. Frames that were identical in the original import share one packed image, which comes from the last frame with
    // that hash (like the import did)
    readonly List<FrameRecipe> framesInPackOrder;

    public SkinConverter(List<RomSprite> romSprites, Dictionary<string, SpriteTrimData> spriteTrimDatas)
    {
        Dictionary<string, (FrameRecipe recipe, string frameKey)> lastFrameByHash = [];
        foreach (RomSprite sprite in romSprites)
        {
            for (int frameIndex = 0; frameIndex < sprite.steps.Count; frameIndex++)
            {
                string spriteFrameKey = $"{sprite.name}_{frameIndex}";
                List<DrawCall> drawCalls = RomData.GetDrawCalls(sprite.name, sprite.steps[frameIndex].sprites);

                int minX = drawCalls.Min(dc => dc.offX);
                int minY = drawCalls.Min(dc => dc.offY);
                int maxX = drawCalls.Max(dc => dc.offX + dc.rect.w);
                int maxY = drawCalls.Max(dc => dc.offY + dc.rect.h);

                if (!spriteTrimDatas.TryGetValue(spriteFrameKey, out SpriteTrimData? trimData))
                {
                    throw new Exception($"Sprite trim data is missing frame {spriteFrameKey}. It must cover every frame in rom_animation_data.json");
                }

                // Drawboxes (swords, shields and other equipment) come from the shared char_drawbox spritesheet, not the skin
                FrameRecipe recipe = new(drawCalls.Where(dc => !dc.isDrawbox).ToList(), minX, minY, maxX - minX, maxY - minY, trimData);
                lastFrameByHash[trimData.hash] = (recipe, spriteFrameKey);
            }
        }

        // Frame keys are unique, so sorting by key alone matches the editor's ImagePacker order
        var packed = lastFrameByHash.Values.ToList();
        packed.Sort((a, b) => a.frameKey.CompareToNatural(b.frameKey));
        framesInPackOrder = packed.Select(p => p.recipe).ToList();
    }

    public RgbaImage Convert(RgbaImage alttprPng)
    {
        if (alttprPng.width != AlttprPngWidth || alttprPng.height != AlttprPngHeight)
        {
            throw new Exception($"Skin image must be {AlttprPngWidth}x{AlttprPngHeight} (the ALTTPR skin PNG layout), got {alttprPng.width}x{alttprPng.height}");
        }

        List<RgbaImage> frameImages = [];
        foreach (FrameRecipe recipe in framesInPackOrder)
        {
            RgbaImage frameImage = new(recipe.width, recipe.height);
            foreach (DrawCall drawCall in recipe.drawCalls)
            {
                frameImage.DrawImage(alttprPng, drawCall.offX - recipe.minX, drawCall.offY - recipe.minY, drawCall.rect.x1, drawCall.rect.y1, drawCall.rect.w, drawCall.rect.h, drawCall.flipX, drawCall.flipY);
            }
            SpriteTrimData trimData = recipe.trimData;
            frameImage.Trim(trimData.left, trimData.right, trimData.top, trimData.bottom);
            frameImages.Add(frameImage);
        }

        RgbaImage paletteMapping = new(PaletteMappingSize, PaletteMappingSize);
        paletteMapping.DrawImage(alttprPng, 0, 0, alttprPng.width - PaletteMappingSize, alttprPng.height - PaletteMappingSize, PaletteMappingSize, PaletteMappingSize, overwrite: true);

        return Pack(frameImages, paletteMapping);
    }

    // Same packing as the editor's ImagePacker for a single spritesheet: left to right in rows, then cropped to the packed content and
    // grown to fit the palette mapping in the bottom right corner
    static RgbaImage Pack(List<RgbaImage> frameImages, RgbaImage paletteMapping)
    {
        RgbaImage spritesheet = new(MaxSpritesheetSize, MaxSpritesheetSize);
        int currentX = 0;
        int currentY = 0;
        int maxRowHeight = 0;
        int contentWidth = 0;
        int contentHeight = 0;
        foreach (RgbaImage image in frameImages)
        {
            if (currentX + (Padding * 2) + image.width > MaxSpritesheetSize)
            {
                currentX = 0;
                currentY += maxRowHeight + (Padding * 2);
                maxRowHeight = 0;
            }
            maxRowHeight = Math.Max(maxRowHeight, image.height);
            if (currentY + Padding + image.height >= MaxSpritesheetSize)
            {
                throw new Exception($"Skin frames don't fit in a single {MaxSpritesheetSize}x{MaxSpritesheetSize} spritesheet");
            }

            spritesheet.DrawImage(image, currentX + Padding, currentY + Padding);
            contentWidth = Math.Max(contentWidth, currentX + Padding + image.width);
            contentHeight = Math.Max(contentHeight, currentY + Padding + image.height);
            currentX += (Padding * 2) + image.width;
        }

        spritesheet.Crop(0, 0, contentWidth + PaletteMappingSize, contentHeight + PaletteMappingSize);
        spritesheet.DrawImage(paletteMapping, contentWidth, contentHeight, overwrite: true);
        return spritesheet;
    }
}
