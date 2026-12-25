using SFML.Graphics;
using Shared;
using System.Text;

namespace Royale2D
{
    public partial class Debug
    {
        const int GpuReportTopTextureCount = 10;

        public static void PrintGpuMemoryReport()
        {
            StringBuilder sb = new StringBuilder();
            sb.AppendLine("=== GPU memory estimate (RGBA8 textures only) ===");

            long assetBytes = 0;
            List<(string name, long bytes, uint w, uint h)> assetTextures = new(Assets.textures.Count);
            foreach (KeyValuePair<string, Texture> kvp in Assets.textures)
            {
                long bytes = TextureManager.GetEstimatedTextureVramBytes(kvp.Value);
                assetBytes += bytes;
                assetTextures.Add((kvp.Key, bytes, kvp.Value.Size.X, kvp.Value.Size.Y));
            }
            assetTextures.Sort((a, b) => b.bytes.CompareTo(a.bytes));

            // The default skin's spritesheet is already counted in Assets.textures
            long skinBytes = 0;
            int loadedSkinCount = 0;
            foreach (Skin skin in Assets.skinsByName.Values)
            {
                skinBytes += TextureManager.GetEstimatedTextureVramBytes(skin.previewTexture);
                if (skin.isDefault || !skin.isLoaded) continue;
                skinBytes += TextureManager.GetEstimatedTextureVramBytes(skin.texture);
                loadedSkinCount++;
            }
            assetBytes += skinBytes;

            sb.AppendLine($"Assets.textures: {assetTextures.Count} textures, {ToMb(assetBytes - skinBytes):F2} MB");
            int topCount = Math.Min(GpuReportTopTextureCount, assetTextures.Count);
            for (int i = 0; i < topCount; i++)
            {
                var t = assetTextures[i];
                sb.AppendLine($"    {t.name}  {t.w}x{t.h}  {ToMb(t.bytes):F2} MB");
            }
            sb.AppendLine($"Skins: {loadedSkinCount} loaded, {ToMb(skinBytes):F2} MB with every skin's preview");

            long totalBytes = assetBytes;

            World? world = Match.current?.world;
            if (world == null)
            {
                sb.AppendLine("No active match (world textures not loaded)");
            }
            else
            {
                long tilesetBytes = 0;
                foreach (Texture texture in world.textures.Values)
                {
                    tilesetBytes += TextureManager.GetEstimatedTextureVramBytes(texture);
                }
                sb.AppendLine($"World.textures (tilesets): {world.textures.Count} textures, {ToMb(tilesetBytes):F2} MB");
                totalBytes += tilesetBytes;

                TextureManager textureManager = world.textureManager;
                long textureManagerBytes = textureManager.GetEstimatedRenderTextureVramBytes();
                sb.AppendLine($"World TextureManager (render textures): {textureManager.GetRenderTextureCount()} textures, {ToMb(textureManagerBytes):F2} MB");
                totalBytes += textureManagerBytes;
            }

            sb.AppendLine($"Total: {ToMb(totalBytes):F2} MB ({totalBytes:N0} bytes). Excludes window backbuffer, shaders, and driver overhead.");
            Logger.LogRelease(sb.ToString());
        }

        static double ToMb(long bytes)
        {
            return bytes / (1024d * 1024d);
        }
    }
}
