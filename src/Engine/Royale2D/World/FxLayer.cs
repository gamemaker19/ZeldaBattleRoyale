using SFML.Graphics;
using Shared;

namespace Royale2D
{
    public abstract class FxLayer
    {
        public bool isForeground;

        public FxLayer(bool isForeground)
        {
            this.isForeground = isForeground;
        }

        public virtual void Update()
        {
        }

        public virtual void Render(Drawer drawer)
        {
        }
    }

    public class WoodsFogFxLayer : FxLayer
    {
        public Point woodsFogOffset;
        public Point woodsBackdropOffset;
        public float alpha = 1;
        public bool fadeOut;
        readonly Texture fogTexture;

        public WoodsFogFxLayer(string textureName) : base(true)
        {
            fogTexture = Assets.textures[textureName];
        }

        public override void Update()
        {
            woodsFogOffset.x += Game.spfConst * 6;
            woodsFogOffset.y += Game.spfConst * 6;
            if (woodsFogOffset.x > 256)
            {
                woodsFogOffset.x = 0;
                woodsFogOffset.y = 0;
            }
            if (fadeOut)
            {
                alpha -= Game.spfConst * 4;
                if (alpha < 0) alpha = 0;
            }
        }

        public override void Render(Drawer drawer)
        {
            int size = (int)fogTexture.Size.X;
            int tileCount = 2048 / size;
            for (int col = -1; col < tileCount; col++)
            {
                for (int row = -1; row < tileCount; row++)
                {
                    drawer.DrawTexture(fogTexture, woodsFogOffset.x + (col * size), woodsFogOffset.y + (row * size), ZIndex.UIGlobal, alpha: alpha);
                }
            }
        }
    }

    public class WoodsShadowFxLayer : FxLayer
    {
        float alpha;

        // Fades in from the master sword pull unless it starts shown
        public WoodsShadowFxLayer(bool startShown = false) : base(true)
        {
            if (startShown) alpha = 1;
        }

        public override void Update()
        {
            if (alpha < 1)
            {
                alpha += Game.spfConst * 4;
                if (alpha > 1) alpha = 1;
            }
        }

        public override void Render(Drawer drawer)
        {
            ParallaxFxLayer.Render(drawer, Assets.textures["woods"], ZIndex.UIGlobal, alpha);
        }
    }

    public class StaticOverlayFxLayer : FxLayer
    {
        readonly Texture texture;

        public StaticOverlayFxLayer(string textureName) : base(true)
        {
            texture = Assets.textures[textureName];
        }

        public override void Render(Drawer drawer)
        {
            drawer.DrawTexture(texture, 0, 0, ZIndex.FxGlobalAbove);
        }
    }

    public class MountainFxLayer : FxLayer
    {
        int time;
        int frame;
        readonly Texture[] groundTextures;

        public MountainFxLayer(string texturePrefix) : base(false)
        {
            groundTextures = [Assets.textures[texturePrefix + "1"], Assets.textures[texturePrefix + "2"], Assets.textures[texturePrefix + "3"]];
        }

        public override void Update()
        {
            time++;
            if (time > 8)
            {
                time = 0;
                frame++;
                if (frame > 2)
                {
                    frame = 0;
                }
            }
        }

        public override void Render(Drawer drawer)
        {
            ParallaxFxLayer.Render(drawer, groundTextures[frame], ZIndex.FxGlobalBelow);
        }
    }

    public static class ParallaxFxLayer
    {
        // Tiles the texture over the view, scrolling at half the camera's speed
        public static void Render(Drawer drawer, Texture texture, ZIndex zIndex, float alpha = 1)
        {
            Rect view = drawer.GetScreenRect();
            int tileW = (int)texture.Size.X;
            int tileH = (int)texture.Size.Y;
            float originX = (drawer.pos.x - view.w) * 0.5f;
            float originY = (drawer.pos.y - view.h) * 0.5f;
            int col1 = MyMath.Floor((view.x1 - originX) / tileW);
            int row1 = MyMath.Floor((view.y1 - originY) / tileH);
            int col2 = MyMath.Floor((view.x2 - originX) / tileW);
            int row2 = MyMath.Floor((view.y2 - originY) / tileH);
            for (int col = col1; col <= col2; col++)
            {
                for (int row = row1; row <= row2; row++)
                {
                    drawer.DrawTexture(texture, originX + (col * tileW), originY + (row * tileH), zIndex, alpha: alpha);
                }
            }
        }
    }
}
