using SFML.Graphics;
using SFML.System;
using Shared;

namespace Royale2D
{
    public class TextureManager
    {
        private const int RenderTextureBytesPerPixel = 4;

        public Dictionary<string, RenderTexture> renderTextures = new Dictionary<string, RenderTexture>();

        public RenderTexture GetRenderTexture(string key)
        {
            if (!renderTextures.ContainsKey(key))
            {
                throw new Exception($"RenderTexture with key {key} does not exist.");
            }
            return renderTextures[key];
        }

        public RenderTexture AddRenderTexture(string key, uint width, uint height)
        {
            if (renderTextures.ContainsKey(key))
            {
                throw new Exception($"RenderTexture with key {key} already exists.");
            }
            renderTextures[key] = new RenderTexture(width, height);
            return renderTextures[key];
        }

        // Grows only, so a view flipping between sizes doesn't keep reallocating
        public RenderTexture EnsureRenderTextureSize(string key, uint width, uint height)
        {
            RenderTexture renderTexture = GetRenderTexture(key);
            if (renderTexture.Size.X >= width && renderTexture.Size.Y >= height) return renderTexture;
            width = Math.Max(width, renderTexture.Size.X);
            height = Math.Max(height, renderTexture.Size.Y);
            renderTexture.Dispose();
            renderTextures[key] = new RenderTexture(width, height);
            return renderTextures[key];
        }

        public void Cleanup()
        {
            foreach (RenderTexture rt in renderTextures.Values)
            {
                rt.Dispose();
            }
        }

        public long GetEstimatedRenderTextureVramBytes()
        {
            long bytes = 0;

            foreach (RenderTexture renderTexture in renderTextures.Values)
            {
                bytes += GetEstimatedRenderTextureVramBytes(renderTexture);
            }

            return bytes;
        }

        public int GetRenderTextureCount()
        {
            return renderTextures.Count;
        }

        public static long GetEstimatedRenderTextureVramBytes(RenderTexture? renderTexture)
        {
            return GetEstimatedTextureVramBytes(renderTexture?.Texture);
        }

        public static long GetEstimatedTextureVramBytes(Texture? texture)
        {
            if (texture == null) return 0;

            Vector2u size = texture.Size;
            return (long)size.X * size.Y * RenderTextureBytesPerPixel;
        }
    }
}
