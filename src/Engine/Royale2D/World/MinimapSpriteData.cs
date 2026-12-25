using SFML.Graphics;
using Shared;
using System.Text.Json.Serialization;

namespace Royale2D
{
    public class MinimapSpriteData : MinimapModel
    {
        [JsonIgnore]
        public Sprite sprite = null!;

        // Bounds in on-screen pixels, i.e. after overrideScale
        public int scaledTopLeftX => (int)(topLeftX * overrideScaleX);
        public int scaledTopLeftY => (int)(topLeftY * overrideScaleY);
        public int scaledBottomRightX => (int)(bottomRightX * overrideScaleX);
        public int scaledBottomRightY => (int)(bottomRightY * overrideScaleY);

        public void Render(Drawer drawer, float x, float y)
        {
            sprite.Render(drawer, x, y, 0, overrideXScale: overrideScaleX, overrideYScale: overrideScaleY);
        }

        public void Init(string assetStringKey, FilePath imageFilePath)
        {
            if (Assets.textures.ContainsKey(assetStringKey) || Assets.sprites.ContainsKey(assetStringKey))
            {
                throw new FatalMessageException($"Asset key \"{assetStringKey}\" is reserved for the minimap. Rename the map sprite/spritesheet using it.");
            }
            var texture = Assets.LoadTexture(imageFilePath);
            Assets.textures[assetStringKey] = texture;
            var minimapFrame = new Frame(new IntRect(0, 0, (int)texture.Size.X, (int)texture.Size.Y), 0, IntPoint.Zero, "");
            sprite = new Sprite([minimapFrame], assetStringKey);
            sprite.Init(assetStringKey);
            Assets.sprites[assetStringKey] = sprite;

            if (overrideScaleX == 0) overrideScaleX = 1;
            if (overrideScaleY == 0) overrideScaleY = 1;
            if (bottomRightX == 0) bottomRightX = (int)texture.Size.X;
            if (bottomRightY == 0) bottomRightY = (int)texture.Size.Y;
        }
    }
}
