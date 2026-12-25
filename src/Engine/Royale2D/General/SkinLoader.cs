using Shared;
using SkinConversion;
using Image = SFML.Graphics.Image;

namespace Royale2D
{
    // Skins are folders holding an ALTTPR skin, as skin.zspr or skin.png (the 128x448 ALTTPR skin PNG layout), which is converted to a ZBR
    // spritesheet on load and cached as generated.bin (see SkinCache). It's a .bin rather than an image so players mod the skin's own file
    // instead. The game's own skins come with theirs from the skin export. Startup only reads each skin's preview, a few small rects of the
    // spritesheet stored uncompressed ahead of it, so the full spritesheets are only decompressed for the skins a match uses (see
    // Assets.LoadMatchSkins)
    public static class SkinLoader
    {
        static SkinConverter? skinConverter;
        static string dataHash = "";

        class PendingSkin
        {
            public required FolderPath folderPath;
            public required FilePath sourceFilePath;
            public required byte[] sourceBytes;
            public required string cacheKey;
            // The .zspr's own name, "" for a skin.png
            public string zsprDisplayName = "";
            public RgbaImage? preview;
        }

        // Calls onSkinPreview for each skin folder in order, with its preview (the previewRects of its spritesheet, side by side) and, for a
        // .zspr, the name its author gave it. Throws, naming the skin's file, if a skin is missing its source file or can't be read or converted
        public static void LoadSkinPreviews(List<FolderPath> skinFolderPaths, List<PreviewRect> previewRects, Action<FolderPath, RgbaImage, string> onSkinPreview)
        {
            // Custom skins can be many to convert on first launch, so conversions run in parallel. Batched so only a batch's spritesheets
            // are in memory at once
            int batchSize = Environment.ProcessorCount * 2;
            for (int batchStart = 0; batchStart < skinFolderPaths.Count; batchStart += batchSize)
            {
                List<PendingSkin> batch = [];
                foreach (FolderPath folderPath in skinFolderPaths.Skip(batchStart).Take(batchSize))
                {
                    PendingSkin pending = CreatePendingSkin(folderPath, previewRects);
                    if (pending.sourceFilePath.ext == "zspr")
                    {
                        pending.zsprDisplayName = RunForSkin(pending, "read", () => ZSprite.ReadDisplayName(pending.sourceBytes));
                    }
                    SkinCache.TryReadGenerated(folderPath, pending.cacheKey, false, out pending.preview, out _);
                    batch.Add(pending);
                }

                // Each conversion only touches its own buffers and cache file. PNGs are decoded first, on this thread, since that uses SFML
                Dictionary<PendingSkin, RgbaImage> decodedPngs = [];
                foreach (PendingSkin pending in batch.Where(pending => pending.preview == null && pending.sourceFilePath.ext == "png"))
                {
                    decodedPngs[pending] = RunForSkin(pending, "read", () => DecodePng(pending.sourceBytes));
                }

                Exception? conversionException = null;
                Parallel.ForEach(batch.Where(pending => pending.preview == null), pending =>
                {
                    try
                    {
                        ConvertSkin(pending, decodedPngs.GetValueOrDefault(pending), previewRects, out pending.preview);
                    }
                    catch (Exception e)
                    {
                        Interlocked.CompareExchange(ref conversionException, e, null);
                    }
                });
                if (conversionException != null) throw conversionException;

                foreach (PendingSkin pending in batch)
                {
                    onSkinPreview(pending.folderPath, pending.preview!, pending.zsprDisplayName);
                }
            }
        }

        // The skin's full spritesheet, from generated.bin, or converted again if that's gone stale since startup. Main thread only
        public static Image LoadSpritesheet(FolderPath skinFolderPath, List<PreviewRect> previewRects)
        {
            PendingSkin pending = CreatePendingSkin(skinFolderPath, previewRects);
            SkinCache.TryReadGenerated(skinFolderPath, pending.cacheKey, true, out _, out RgbaImage? spritesheet);
            if (spritesheet == null)
            {
                RgbaImage? decodedPng = pending.sourceFilePath.ext == "png" ? RunForSkin(pending, "read", () => DecodePng(pending.sourceBytes)) : null;
                spritesheet = ConvertSkin(pending, decodedPng, previewRects, out _);
            }
            return new Image((uint)spritesheet.width, (uint)spritesheet.height, spritesheet.pixels);
        }

        static PendingSkin CreatePendingSkin(FolderPath folderPath, List<PreviewRect> previewRects)
        {
            if (skinConverter == null)
            {
                skinConverter = SkinData.CreateConverter(out dataHash);
            }

            FilePath sourceFilePath = SkinCache.GetSourceFilePath(folderPath)
                ?? throw new FatalMessageException($"Skin folder '{folderPath.fullPath}' has neither {SkinCache.ZsprFileName} nor {SkinCache.PngFileName}");
            byte[] sourceBytes = sourceFilePath.ReadAllBytes();
            return new PendingSkin
            {
                folderPath = folderPath,
                sourceFilePath = sourceFilePath,
                sourceBytes = sourceBytes,
                cacheKey = SkinCache.GetCacheKey(dataHash, previewRects, sourceFilePath, sourceBytes),
            };
        }

        // Any thread, given a decoded PNG for a skin.png (decoding uses SFML). Rewrites generated.bin
        static RgbaImage ConvertSkin(PendingSkin pending, RgbaImage? decodedPng, List<PreviewRect> previewRects, out RgbaImage preview)
        {
            RgbaImage alttprPng = decodedPng ?? RunForSkin(pending, "read", () => new ZSprite(pending.sourceBytes).ToAlttprPng());
            RgbaImage spritesheet = RunForSkin(pending, "converted", () => skinConverter!.Convert(alttprPng));
            preview = SkinCache.CreatePreview(spritesheet, previewRects);
            SkinCache.TryWriteGenerated(pending.folderPath, pending.cacheKey, preview, spritesheet);
            return spritesheet;
        }

        static T RunForSkin<T>(PendingSkin pending, string failedVerb, Func<T> func)
        {
            try
            {
                return func();
            }
            catch (Exception e)
            {
                throw new FatalMessageException($"Skin '{pending.sourceFilePath.fullPath}' could not be {failedVerb}: {e.Message}", e);
            }
        }

        static RgbaImage DecodePng(byte[] pngBytes)
        {
            Image image;
            try
            {
                image = new Image(pngBytes);
            }
            catch (SFML.LoadingFailedException)
            {
                throw new Exception("It isn't a valid PNG image");
            }

            using (image)
            {
                return new RgbaImage((int)image.Size.X, (int)image.Size.Y, image.Pixels);
            }
        }
    }
}
