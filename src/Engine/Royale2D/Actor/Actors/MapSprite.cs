using Shared;

namespace Royale2D
{
    // A sprite animation placed on the map, with no collision or behavior
    public class MapSprite : Actor
    {
        public MapSprite(WorldSection section, FdPoint pos, MapSpriteProperties properties) :
            base(section, pos, Assets.GetMapSpriteName(properties.spriteName))
        {
            switch (properties.z)
            {
                case MapSpriteZ.ground:
                    zLayerOffset = ZIndex.LayerOffsetGroundFx;
                    renderYOverride = int.MinValue;
                    break;
                case MapSpriteZ.below:
                    zLayerOffset = ZIndex.LayerOffsetActorBelow;
                    break;
                case MapSpriteZ.above:
                    zLayerOffset = ZIndex.LayerOffsetActorAbove;
                    break;
                case MapSpriteZ.top:
                    renderFxAbove = true;
                    break;
            }
        }
    }
}
