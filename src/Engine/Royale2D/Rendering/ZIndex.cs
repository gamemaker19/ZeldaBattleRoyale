namespace Royale2D
{
    public struct ZIndex
    {
        // The 4 main hierarchial z-index levels (and pre-defined indices of these levels below each)

        // Level 1: current layer actor is in
        public int layerIndex;
        public const int LayerIndexAirborne = 99;   // Above every map layer, for actors high in the air
        public const int LayerIndexFxGlobal = 100;
        public const int LayerIndexUIGlobal = 101;

        // Level 2: within each layer, there are several "sub-layers"
        public int layerOffset;
        public const int LayerOffsetTile = 0;
        // Shares the actor below shadow slot, so pair with the lowest y to draw above the layer's tiles but below everything standing on it
        public const int LayerOffsetGroundFx = 1;
        // These are offset by 2 because by convention, the one before will be the shadow layer for that layer
        public const int LayerOffsetActorBelow = 2;
        public const int LayerOffsetActor = 4;
        public const int LayerOffsetActorAbove = 6;
        public const int LayerOffsetTileAbove = 8;
        public const int LayerOffsetEverythingAbove = 10;

        // Level 3: within each level 2 sub-layer, y-position determines z-index
        public int yPosition;

        // Level 4: within each level 3, different draw boxes have different z indices (sword, shield, etc)
        public int drawboxOffset;

        public const int DrawboxOffsetOutline = -100;    // Below behind-the-body drawboxes, which are -10
        public const int DrawboxOffsetWade = 1;
        public const int DrawboxOffsetBunnySweat = 10;
        public const int DrawboxOffsetBurn = 11;
        public const int DrawboxOffsetPoof = 12;
        public const int DrawboxOffsetMusicNote = 13;
        public const int DrawboxOffsetFrozenFallback = 14;
        public const int DrawboxOffsetChildActor = 15;   // Parented actors, i.e. a carried object
        public const int DrawboxOffsetHostedParticle = 16;   // Particles that follow an actor, i.e. a crystal drop's sparkles
        public const int DrawboxOffsetUI = 20;

        // Pre-made constants
        public static ZIndex FxGlobalBelow = new ZIndex(-1, 0, 0, 0);
        public static ZIndex FxGlobalAbove = new ZIndex(100, 0, 0, 0);
        public static ZIndex UIGlobal = new ZIndex(101, 0, 0, 0);

        public ZIndex(int layerIndex, int layerOffset, int yPosition, int childSpriteOffset)
        {
            this.layerIndex = layerIndex;
            this.layerOffset = layerOffset;
            this.yPosition = yPosition;
            this.drawboxOffset = childSpriteOffset;
        }

        public static ZIndex FromLayerIndex(int layerIndex, int layerOffset)
        {
            return new ZIndex(layerIndex, layerOffset, 0, 0);
        }

        public int CompareTo(ZIndex zIndex)
        {
            if (layerIndex != zIndex.layerIndex)
            {
                return layerIndex - zIndex.layerIndex;
            }
            if (layerOffset != zIndex.layerOffset)
            {
                return layerOffset - zIndex.layerOffset;
            }
            if (yPosition != zIndex.yPosition)
            {
                return yPosition - zIndex.yPosition;
            }
            if (drawboxOffset != zIndex.drawboxOffset)
            {
                return drawboxOffset - zIndex.drawboxOffset;
            }
            return 0;
        }
    }

    public class ZIndexComparer : IComparer<ZIndex>
    {
        public int Compare(ZIndex x, ZIndex y)
        {
            return x.CompareTo(y);
        }
    }
}
