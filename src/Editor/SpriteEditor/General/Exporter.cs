using Editor;
using Shared;
using System.Drawing;
using System.IO;

namespace SpriteEditor;

public record SpritePaletteVariant
{
    public string spriteName;
    public string suffix;
    public string[] colorSwaps;

    public SpritePaletteVariant(string spriteName, string suffix, params string[] colorSwaps)
    {
        this.spriteName = spriteName;
        this.suffix = suffix;
        this.colorSwaps = colorSwaps;
    }

    public const string DirToken = "[DIR]";
    public static readonly string[] Dirs = ["up", "down", "right"];

    // A spriteName containing [DIR] matches each direction variant. The suffix goes before the direction, i.e. arrow_[DIR] -> arrow_silver_up
    public bool TryGetVariantName(string sourceName, out string variantName)
    {
        int tokenIndex = spriteName.IndexOf(DirToken);
        if (tokenIndex < 0)
        {
            variantName = $"{sourceName}_{suffix}";
            return sourceName == spriteName;
        }

        string prefix = spriteName[..tokenIndex];
        string postfix = spriteName[(tokenIndex + DirToken.Length)..];
        foreach (string dir in Dirs)
        {
            if (sourceName == prefix + dir + postfix)
            {
                variantName = $"{prefix}{suffix}_{dir}{postfix}";
                return true;
            }
        }

        variantName = "";
        return false;
    }

    public void ReplaceColors(BitmapDrawer drawer)
    {
        foreach (string colorSwap in colorSwaps)
        {
            string[] colors = colorSwap.Split(',');
            if (colors.Length != 2)
            {
                continue; // Invalid color swap format
            }

            Color oldColor = Helpers.HexStringToColor(colors[0]);
            Color newColor = Helpers.HexStringToColor(colors[1]);

            drawer.ReplaceColor(oldColor, newColor);
        }
    }
}

public class Exporter
{
    private State state;
    public SpriteWorkspace workspace => state.workspace;

    public SpriteWorkspace exportWorkspace;
    public int maxImageSize = 1024;
    SpriteWorkspaceConfig config;

    public Exporter(State state, string exportFolderPath)
    {
        this.state = state;
        exportWorkspace = new SpriteWorkspace(exportFolderPath);
        config = SpriteWorkspaceConfig.Load(workspace.baseFolderPath);
    }

    public bool SkipProcessing(string spritesheetPath)
    {
        return config.spritesheetsToNotPack.Any(s => s.EndsWith(Path.GetFileNameWithoutExtension(spritesheetPath)));
    }

    // Unpacked spritesheets ship as is, skipping the packer and its size limit. Some older GPUs can't load a texture over 2048 on a side
    const int MaxUnpackedSpritesheetSize = 2048;

    string? GetUnpackedSpritesheetSizeError()
    {
        List<string> tooBig = state.spritesheets
            .Where(s => SkipProcessing(s.filePath.fullPath) && (s.drawer.width > MaxUnpackedSpritesheetSize || s.drawer.height > MaxUnpackedSpritesheetSize))
            .Select(s => $"{s.name} ({s.drawer.width}x{s.drawer.height})")
            .ToList();
        if (tooBig.Count == 0) return null;

        return $"Export failed: these spritesheets are in spritesheetsToNotPack, so they ship as is, but are over {MaxUnpackedSpritesheetSize} pixels on a side, " +
            $"which some older GPUs can't load:\n{string.Join("\n", tooBig)}\n\nShrink or split them, or take them out of spritesheetsToNotPack so their frames are packed.";
    }

    Drawer GetSpritesheetDrawer(string spritesheetName)
    {
        return state.spritesheets.First(s => s.name == spritesheetName).drawer;
    }

    // Folders a sprite export wipes and rewrites, mapped to their export kind
    public static Dictionary<FolderPath, string> GetOwnedFolders(SpriteWorkspace exportWorkspace)
    {
        return new()
        {
            [exportWorkspace.spritesPath] = SpriteWorkspace.SpriteFolderName,
            [exportWorkspace.spritesheetPath] = SpriteWorkspace.SpritesheetFolderName,
        };
    }

    // The map workspace a sprite workspace is inside of, or null if it isn't a map's own
    public static string? GetMapWorkspacePath(SpriteWorkspace workspace)
    {
        string? parentPath = Path.GetDirectoryName(Path.GetFullPath(workspace.baseFolderPath.fullPath));
        bool isMapWorkspace = parentPath != null &&
            (File.Exists(Path.Combine(parentPath, MapWorkspace.MapFileName)) || Directory.Exists(Path.Combine(parentPath, MapWorkspace.MapSectionFolderName)));
        return isMapWorkspace ? parentPath : null;
    }

    // A sprite workspace inside a map workspace exports into that map's export folder (i.e. "oot", only checked in debug builds), any other into the game's "assets"
    // folder, or "custom_assets" for players modding the game's sprites. Null if exportPath matches
    public static string? GetExportFolderNameError(SpriteWorkspace workspace, string exportPath)
    {
        string? notFullPathError = ExportFolderGuard.GetNotFullPathError(exportPath);
        if (notFullPathError != null) return notFullPathError;

        string? mapWorkspacePath = GetMapWorkspacePath(workspace);
#if !DEBUG
        // Goes with the map's export, which players can name anything
        if (mapWorkspacePath != null) return null;
#endif
        string[] expectedFolderNames = mapWorkspacePath != null ? [ExportFolderGuard.GetMapExportFolderName(mapWorkspacePath)] : ["assets", "custom_assets"];

        string exportFolderName = ExportFolderGuard.GetFolderName(exportPath);
        if (expectedFolderNames.Any(name => exportFolderName.Equals(name, StringComparison.OrdinalIgnoreCase))) return null;

        string reason = mapWorkspacePath != null ? $"This sprite workspace belongs to the map workspace {mapWorkspacePath}" : "This isn't a map's sprite workspace";
        string expected = string.Join(" or ", expectedFolderNames.Select(name => $"\"{name}\""));
        return $"Export folder name \"{exportFolderName}\" is wrong. {reason}, so it exports to a folder named {expected}.";
    }

    // The workspace's own folders, which an export must never wipe
    public static List<FolderPath> GetWorkspaceDataFolders(SpriteWorkspace workspace)
    {
        return [workspace.spritesPath, workspace.spritesheetPath];
    }

    public bool Export()
    {
        // Before CanClear, which can ask a question, so it never asks and then refuses anyway
        state.ReloadChangedSpritesheets();
        string? unpackedSizeError = GetUnpackedSpritesheetSizeError();
        if (unpackedSizeError != null)
        {
            Prompt.ShowError(unpackedSizeError);
            return false;
        }

        // The game crashes when it draws one
        List<string> emptySpriteNames = state.sprites.Where(sprite => sprite.frames.Count == 0).Select(sprite => sprite.name).ToList();
        if (emptySpriteNames.Count > 0)
        {
            Prompt.ShowError($"Export aborted. These sprites have no frames. Add one or delete the sprite:\n{string.Join("\n", emptySpriteNames)}");
            return false;
        }

        Dictionary<FolderPath, string> ownedFolders = GetOwnedFolders(exportWorkspace);
        if (!ExportFolderGuard.CanClear(exportWorkspace.baseFolderPath, workspace.baseFolderPath, GetWorkspaceDataFolders(workspace), ownedFolders))
        {
            return false;
        }

        foreach ((FolderPath folder, string kind) in ownedFolders)
        {
            ExportFolder.Clear(folder, kind, workspace.baseFolderPath);
        }

        Dictionary<SpriteModel, SpritePaletteVariant> spriteModelToPaletteVariants = new();
        List<SpriteModel> allClonedSprites = [];
        foreach (Sprite sprite in state.sprites.ToList())
        {
            if (SkipProcessing(sprite.spritesheetName))
            {
                SpriteModel skippedSprite = sprite.ToModel();
                exportWorkspace.SaveSprite(skippedSprite with { frames = skippedSprite.frames.SelectList(ConvertZTag) });
                continue;
            }

            SpriteModel newSprite = sprite.ToModel();
            allClonedSprites.Add(newSprite);

            foreach (SpritePaletteVariant variant in config.spritesheetPaletteVariants)
            {
                if (!variant.TryGetVariantName(sprite.name, out string variantName))
                {
                    continue;
                }

                SpriteModel clonedPaletteSprite = newSprite with
                {
                    name = variantName
                };
                allClonedSprites.Add(clonedPaletteSprite);
                spriteModelToPaletteVariants[clonedPaletteSprite] = variant;
            }
        }

        Dictionary<string, ExportedPixelRect> hashToExportedFrames = new();

        foreach (SpriteModel sprite in allClonedSprites)
        {
            SpritePaletteVariant? variant = spriteModelToPaletteVariants.GetValueOrDefault(sprite);

            foreach (FrameModel frame in sprite.frames)
            {
                string frameHash = GetFrameHash(sprite.spritesheetName, frame.rect, variant);
                if (!hashToExportedFrames.ContainsKey(frameHash))
                {
                    BitmapDrawer drawer = new(frame.rect.w, frame.rect.h);
                    drawer.DrawImage(GetSpritesheetDrawer(sprite.spritesheetName), 0, 0, frame.rect.x1, frame.rect.y1, frame.rect.w, frame.rect.h);
                    variant?.ReplaceColors(drawer);

                    // This idea is useful for getting a visualization background in editor only for frame rects
                    drawer.ReplaceColor(Color.Magenta, Color.Transparent);

                    hashToExportedFrames[frameHash] = new ExportedPixelRect(drawer);
                }

                foreach (DrawboxModel drawbox in frame.drawboxes)
                {
                    string drawboxHash = GetFrameHash(drawbox.spritesheetName, drawbox.rect, null);
                    if (!hashToExportedFrames.ContainsKey(drawboxHash))
                    {
                        BitmapDrawer drawer = new(drawbox.rect.w, drawbox.rect.h);
                        drawer.DrawImage(GetSpritesheetDrawer(drawbox.spritesheetName), 0, 0, drawbox.rect.x1, drawbox.rect.y1, drawbox.rect.w, drawbox.rect.h);
                        hashToExportedFrames[drawboxHash] = new ExportedPixelRect(drawer);
                    }
                }
            }
        }

        ImagePacker imagePacker = new(exportWorkspace.spritesheetPath, "packaged", maxImageSize);
        // Sorted by key so the packing (and so the exported frame rects and sprites checksum) only depends on the workspace's contents, not the
        // editor's sprite list order, which depends on file enumeration order and on sprites added this session
        List<ExportedPixelRect> framesInPackOrder = hashToExportedFrames.OrderBy(pair => pair.Key, StringComparer.Ordinal).Select(pair => pair.Value).ToList();
        imagePacker.PackExportImages(framesInPackOrder, true, false);

        foreach (SpriteModel sprite in allClonedSprites)
        {
            SpritePaletteVariant? variant = spriteModelToPaletteVariants.GetValueOrDefault(sprite);

            List<FrameModel> newFrames = sprite.frames.SelectList((FrameModel frame) =>
            {
                string frameHash = GetFrameHash(sprite.spritesheetName, frame.rect, variant);
                ExportedPixelRect exportedFrame = hashToExportedFrames[frameHash];

                List<DrawboxModel> newDrawboxes = frame.drawboxes.SelectList((DrawboxModel drawbox) =>
                {
                    // No variant, like when drawbox images are collected above, since drawboxes are never recolored
                    string drawboxHash = GetFrameHash(drawbox.spritesheetName, drawbox.rect, null);
                    ExportedPixelRect exportedDrawbox = hashToExportedFrames[drawboxHash];

                    return drawbox with
                    {
                        rect = exportedDrawbox.newRect!.Value,
                        spritesheetName = imagePacker.GetExportImageFileName(exportedDrawbox.newSpritesheetNum)
                    };
                });

                return ConvertZTag(frame with
                {
                    rect = exportedFrame.newRect!.Value,
                    spritesheetName = imagePacker.GetExportImageFileName(exportedFrame.newSpritesheetNum),
                    drawboxes = newDrawboxes
                });
            });

            // Save the sprite without spritesheet name since we are saving the spritesheet name in the frame
            exportWorkspace.SaveSprite(sprite with { spritesheetName = "", frames = newFrames });
        }

        // Directly copy over the image files not to be processed, keeping their subfolders since sprites reference them by relative path
        foreach (Spritesheet spritesheet in state.spritesheets)
        {
            if (SkipProcessing(spritesheet.name))
            {
                exportWorkspace.spritesheetPath.AppendFile(spritesheet.name).WriteAllBytes(spritesheet.filePath.ReadAllBytes());
            }
        }

        // Everything above writes plain files. They're encoded last so players mod the workspace instead (see ExportedFile)
        foreach (FolderPath folder in ownedFolders.Keys)
        {
            ExportedFile.EncodeFolderInPlace(folder);
        }

        return true;
    }

    // A "z" tagged frame has a jump height baked into its y offset. Export moves that height into the tag (i.e. "z-21", or "z+3" for down)
    // so the engine can drive a z component instead, and shifts drawboxes/hitboxes/POIs back down to match the grounded frame
    static FrameModel ConvertZTag(FrameModel frame)
    {
        if (frame.tags != "z") return frame;

        int dy = -frame.offset.y;
        return frame with
        {
            offset = new MyPoint(frame.offset.x, 0),
            tags = "z" + frame.offset.y.ToString("+0;-0;+0"),
            drawboxes = frame.drawboxes.SelectList(d => d with { pos = new MyPoint(d.pos.x, d.pos.y + dy) }),
            hitboxes = frame.hitboxes.SelectList(h => h with { rect = new MyRect(h.rect.x1, h.rect.y1 + dy, h.rect.x2, h.rect.y2 + dy) }),
            POIs = frame.POIs.SelectList(p => p with { y = p.y + dy })
        };
    }

    private string GetFrameHash(string spritesheetPath, MyRect rect, SpritePaletteVariant? variant)
    {
        return spritesheetPath + "_" + rect.ToString() + "_" + (variant?.suffix ?? "");
    }
}
