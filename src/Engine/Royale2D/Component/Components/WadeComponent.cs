using Shared;

namespace Royale2D
{
    public class WadeComponent : Component
    {
        string wadeSpriteName = "";
        int frameIndex;
        int framesElapsed;

        Sprite? wadeSprite => wadeSpriteName == "" ? null :  Assets.GetSprite(wadeSpriteName);

        public WadeComponent(Actor actor) : base(actor)
        {
        }

        public override void Update()
        {
            bool moved = actor.deltaPos.IsNonZero();
            wadeSpriteName = GetWadeSpriteName(out bool isWater);
            if (isWater)
            {
                framesElapsed++;
                if (framesElapsed > 4)
                {
                    framesElapsed = 0;
                    frameIndex++;
                }
                if (frameIndex > 3)
                {
                    frameIndex = 0;
                }
            }
            else if (wadeSpriteName != "" && moved)
            {
                framesElapsed++;
                if (framesElapsed > 6)
                {
                    framesElapsed = 0;
                    frameIndex++;
                }
                if (frameIndex > 1)
                {
                    frameIndex = 0;
                }
            }
        }

        public override void Render(Drawer drawer)
        {
            if (wadeSprite != null)
            {
                float yOff = 0;
                if (actor is Character chr) yOff = -4;
                Point renderPos = actor.GetRenderFloatPos().AddXY(0, (actor.sprite.frames[0].rect.h / 2.0f) + yOff);
                wadeSprite.Render(drawer, renderPos, frameIndex, actor.GetRenderZIndex(ZIndex.DrawboxOffsetWade));
            }
        }
        
        public string GetWadeSpriteName() => GetWadeSpriteName(out _);

        string GetWadeSpriteName(out bool isWater)
        {
            isWater = false;
            var zComponent = GetComponent<ZComponent>();
            if (zComponent != null && !zComponent.HasLanded())
            {
                return "";
            }

            var colliderComponent = GetComponent<ColliderComponent>();
            if (colliderComponent == null)
            {
                return "";
            }
            else if (colliderComponent.IsInTileWithTag(TileTag.ShallowWater, out TileData? waterTile))
            {
                isWater = true;
                return Assets.GetTileSpriteName("wade_water", waterTile);
            }
            else if (colliderComponent.IsInTileWithTag(TileTag.TallGrass, out TileData? grassTile))
            {
                return Assets.GetTileSpriteName("wade_grass", grassTile);
            }
            else
            {
                return "";
            }
        }
    }
}
