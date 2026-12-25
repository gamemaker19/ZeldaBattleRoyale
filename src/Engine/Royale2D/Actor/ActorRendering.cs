using SFML.Graphics;
using Shared;
using System.Numerics;

namespace Royale2D
{
    public partial class Actor
    {
        private float _alpha = 1;
        public float alpha
        {
            get => _alpha;
            set => _alpha = Math.Clamp(value, 0, 1);
        }
        public int zLayerOffset = ZIndex.LayerOffsetActor;
        public int? renderYOverride;   // Render-only: replaces pos.y for y-sorting within zLayerOffset
        public string baseSpriteName;
        public SpriteInstance spriteInstance;
        public int xDir = 1;    // Set from the sprite in RefreshSprite if using direction component, don't change manually
        public int yDir = 1;    // Don't change manually if using direction component, use DirectionComponent.Change()
        public bool visible = true;    // Meant for quick and dirty cases on small random actors. Don't overuse since it doesn't handle complexity and multiple sources well
        public IntPoint spriteOffset;
        public float renderScale = 1;   // Render-only: drawboxes don't scale with it
        public bool renderOneLayerUp;   // Render-only: sprite and shadow draw one render layer up
        public bool renderAirborneAbove;   // Render-only: sprite draws above all map layers until it drops below AirborneRenderAboveEndHeight. Shadow is unaffected
        public const int AirborneRenderAboveEndHeight = 16;
        public bool renderFxAbove;   // Render-only: sprite draws in the global fx layer, above all map layers and airborne actors

        public Sprite sprite => spriteInstance.sprite;
        public string spriteName => spriteInstance.spriteName;
        public int frameIndex => spriteInstance.frameIndex;
        public void ChangeFrameIndex(int newFrameIndex) => spriteInstance.ChangeFrameIndex(newFrameIndex);
        public int currentFrameTime => spriteInstance.currentFrameTime;
        public int totalFrameTime => spriteInstance.totalFrameTime;
        public Fd frameSpeed
        {
            get => spriteInstance.frameSpeed;
            set => spriteInstance.frameSpeed = value;
        }
        public int loopCount => spriteInstance.loopCount;
        public int elapsedFrames => spriteInstance.elapsedFrames;
        public bool IsAnimOver() => spriteInstance.IsAnimOver();

        public virtual void Render(Drawer drawer)
        {
            bool blinkedOut = IsBlinkedOut();
            if (!blinkedOut) RenderSprite(drawer);

            Component.SortComponentsForRender(components);
            for (int i = 0; i < components.Count; i++)
            {
                Component component = components[i];
                if (!component.disabled && !(blinkedOut && component.blinksWithActor))
                {
                    component.Render(drawer);
                }
            }
        }

        void RenderSprite(Drawer drawer)
        {
            Point renderPos = GetRenderFloatPos(shake: true);

            ZIndex renderZIndex = GetRenderZIndex();
            Texture? overrideTexture = GetOverrideTexture();
            ShaderInstance? shaderInstance = GetShaderInstance();
            OutlineStyle? outlineStyle = GetOutlineStyle();
            ShaderInstance? paletteShaderInstance = GetPaletteShaderInstance();
            ShaderInstance? overlayShaderInstance = GetOverlayShaderInstance();
            using (var tagsContext = UseDrawboxTagsToHide())
            {
                spriteInstance.Render(
                    drawer,
                    renderPos.x,
                    renderPos.y,
                    renderZIndex,
                    xDir,
                    yDir,
                    xScale: renderScale,
                    yScale: renderScale,
                    alpha,
                    spriteOffset,
                    tagsContext.list,
                    overrideTexture,
                    shaderInstance,
                    outline: outlineStyle,
                    paletteShaderInstance: paletteShaderInstance,
                    overlayShaderInstance: overlayShaderInstance
                );
            }
        }

        // Render-only flicker, i.e. hurt invuln. Unlike IsVisible the actor is still shown, so each draw tied to it picks whether it blinks along:
        // the sprite and components with blinksWithActor do, overlays like health bars and spell radii don't unless they check this
        public virtual bool IsBlinkedOut()
        {
            if (parent?.blinkWithParent == true && parent.parentActor.IsBlinkedOut()) return true;
            for (int i = 0; i < components.Count; i++)
            {
                Component component = components[i];
                if (!component.disabled && component.BlinksActorOut()) return true;
            }
            return false;
        }

        // Render-only jitter, i.e. stun. Only added by GetRenderPos(shake: true), so gameplay and anything else tied to the actor stays steady
        public FdPoint GetShakeOffset()
        {
            FdPoint offset = GetComponent<ShakeComponent>()?.shakeAmount ?? FdPoint.Zero;
            if (parent?.shakeWithParent == true) offset += parent.parentActor.GetShakeOffset();
            return offset;
        }

        // This is the definitive Point at which the actor will be rendered, and should be used in most actor/component rendering code
        // Actor.pos can "lie" to you; it's an abstraction that doesn't always represent where the actor is rendered/shown on screen.
        // This is the case for ZComponent, where the character's pos remains at the ground, yet they are rendered higher up.
        // Pass shake for draws that should jitter with the sprite
        public FdPoint GetRenderPos(bool shake = false)
        {
            FdPoint renderOffset = FdPoint.Zero;
            Component.SortComponentsForRender(components);
            for (int i = 0; i < components.Count; i++)
            {
                Component component = components[i];
                if (!component.disabled)
                {
                    renderOffset += component.GetRenderOffset();
                }
            }
            if (shake) renderOffset += GetShakeOffset();
            return pos + renderOffset;
        }

        public Point GetRenderFloatPos(bool shake = false)
        {
            return GetRenderPos(shake).ToFloatPoint();
        }

        // This is in WORLD coordinates, NOT local
        public FdPoint GetFirstPOI(string? withTag = null, bool useRenderOffset = false)
        {
            FdPoint basePos = useRenderOffset ? GetRenderPos() : pos;
            POI? poi = GetFirstCurrentFramePOI(withTag);
            if (poi == null) return basePos;
            return basePos.AddXY(poi.x * xDir, poi.y);
        }

        // This is in WORLD coordinates, NOT local
        public FdPoint? GetFirstPOIOrNull(string? withTag = null, bool useRenderOffset = false)
        {
            FdPoint basePos = useRenderOffset ? GetRenderPos() : pos;
            POI? poi = GetFirstCurrentFramePOI(withTag);
            if (poi == null) return null;
            return basePos.AddXY(poi.x * xDir, poi.y);
        }

        private POI? GetFirstCurrentFramePOI(string? withTag)
        {
            List<POI> pois = spriteInstance.GetCurrentFrame().POIs;
            for (int i = 0; i < pois.Count; i++)
            {
                POI poi = pois[i];
                if (withTag == null || poi.tags == withTag)
                {
                    return poi;
                }
            }
            return null;
        }

        public virtual ShaderInstance? GetShaderInstance()
        {
            return GetUnderLayerRevealShaderInstance();
        }

        // Stuff under overhead tiles is revealed by drawing it above them with a shadowey shader. Without that shader it just stays hidden beneath them, so the tile check is skipped too
        private ShaderInstance? GetUnderLayerRevealShaderInstance()
        {
            if (renderAirborneAbove || renderOneLayerUp || renderFxAbove) return null;
            if (Assets.GetShader(SilhouetteShader.ShaderName) == null || !IsCompletelyUnderLayerAbove()) return null;
            return RelationRendering.GetUnderLayerRevealShader(this);
        }

        // Recolors only the actor's main sprite (not its drawboxes, which have their own spritesheet). Ignored while GetShaderInstance() is active, since a draw can only use one shader
        public virtual ShaderInstance? GetPaletteShaderInstance()
        {
            return null;
        }

        // Drawn again over the main sprite (not its drawboxes), so it stacks with GetShaderInstance and the palette rather than replacing them
        public virtual ShaderInstance? GetOverlayShaderInstance()
        {
            return null;
        }

        // Override to outline the actor's main sprite (not its drawboxes). Must return a style from OutlineStyle.Get(), never a new one per frame
        public virtual OutlineStyle? GetOutlineStyle()
        {
            return RelationRendering.GetOutlineStyle(this);
        }

        // The character this actor belongs to for relation based rendering, i.e. who threw, shot or placed it
        public virtual Character? GetOwnerCharacter()
        {
            // Disabled too, since many objects only turn their damager on for part of their life
            return GetComponent<DamagerComponent>(includeDisabled: true)?.attacker;
        }

        // Exception for things on the owner's side that still target the owner, so the owner sees them as an enemy's
        public virtual bool AttacksOwner()
        {
            return false;
        }

        private bool IsCompletelyUnderLayerAbove()
        {
            WorldSectionLayer? layerAbove = section.layers.SafeGet(section.baseLayerIndex + 1);
            if (layerAbove == null) return false;

            Rect? drawRect = GetCurrentDrawRect();
            if (drawRect == null || drawRect.Value.w <= 0 || drawRect.Value.h <= 0) return false;

            const int drawRectInset = 2;
            Rect insetDrawRect = new Rect(
                drawRect.Value.x1 + drawRectInset,
                drawRect.Value.y1 + drawRectInset,
                drawRect.Value.x2 - drawRectInset,
                drawRect.Value.y2 - drawRectInset);
            if (insetDrawRect.w <= 0 || insetDrawRect.h <= 0) return false;

            const int tileSize = 8;
            int i1 = Math.Max(0, (int)MathF.Floor(insetDrawRect.y1 / tileSize));
            int j1 = Math.Max(0, (int)MathF.Floor(insetDrawRect.x1 / tileSize));
            int i2 = Math.Min(layerAbove.tileGrid.GetLength(0) - 1, (int)MathF.Ceiling(insetDrawRect.y2 / tileSize) - 1);
            int j2 = Math.Min(layerAbove.tileGrid.GetLength(1) - 1, (int)MathF.Ceiling(insetDrawRect.x2 / tileSize) - 1);

            if (i1 > i2 || j1 > j2) return false;

            int px1 = (int)MathF.Floor(insetDrawRect.x1);
            int py1 = (int)MathF.Floor(insetDrawRect.y1);
            int px2 = (int)MathF.Ceiling(insetDrawRect.x2);
            int py2 = (int)MathF.Ceiling(insetDrawRect.y2);
            int coveredPixels = 0;
            int areaPixels = 0;
            for (int i = i1; i <= i2; i++)
            {
                for (int j = j1; j <= j2; j++)
                {
                    TileData tile = layerAbove.tileGrid[i, j];
                    if (tile.id == 0)
                    {
                        return false;
                    }
                    ulong areaMask = GetTileAreaMask(px1 - j * tileSize, py1 - i * tileSize, px2 - j * tileSize, py2 - i * tileSize);
                    coveredPixels += BitOperations.PopCount(areaMask & tile.GetRenderTile().opaqueMask);
                    areaPixels += BitOperations.PopCount(areaMask);
                }
            }

            // See-through tiles above (i.e. fences) leave the actor visible enough that it doesn't need revealing
            const float maxUncoveredFraction = 0.25f;
            return areaPixels - coveredPixels < areaPixels * maxUncoveredFraction;
        }

        // Bits of an 8x8 tile mask inside the given tile local pixel bounds
        static ulong GetTileAreaMask(int x1, int y1, int x2, int y2)
        {
            x1 = Math.Clamp(x1, 0, 8);
            x2 = Math.Clamp(x2, 0, 8);
            y1 = Math.Clamp(y1, 0, 8);
            y2 = Math.Clamp(y2, 0, 8);
            if (x1 >= x2 || y1 >= y2) return 0;

            ulong rowMask = ((1UL << x2) - 1) & ~((1UL << x1) - 1);
            ulong mask = 0;
            for (int y = y1; y < y2; y++)
            {
                mask |= rowMask << (y * 8);
            }
            return mask;
        }

        // World space bounds of the sprite and its visible drawboxes as currently drawn
        public Rect? GetCurrentDrawRect()
        {
            Frame currentFrame = spriteInstance.GetCurrentFrame();
            Point renderPos = GetRenderFloatPos();
            IntPoint spriteOffsetValue = spriteOffset;
            using var tagsContext = UseDrawboxTagsToHide();
            List<string> tagsToHide = tagsContext.list;
            Point center = spriteInstance.GetFloatCenter();
            Rect? drawRect = null;

            if (!tagsToHide.Contains(currentFrame.tags))
            {
                float x = renderPos.x + (currentFrame.offset.x + spriteOffsetValue.x) * xDir;
                float y = renderPos.y + currentFrame.offset.y + spriteOffsetValue.y;
                AddDrawRect(ref drawRect, x, y, currentFrame.rect.w, currentFrame.rect.h, center.x, center.y, xDir, yDir);
            }

            foreach (Drawbox drawbox in currentFrame.drawboxes)
            {
                if (tagsToHide.Contains(drawbox.tags)) continue;

                float x = renderPos.x + (drawbox.pos.x + spriteOffsetValue.x) * xDir;
                float y = renderPos.y + (drawbox.pos.y + spriteOffsetValue.y) * yDir;
                AddDrawRect(ref drawRect, x, y, drawbox.rect.w, drawbox.rect.h, 0, 0, xDir, yDir);
            }

            return drawRect;
        }

        private static void AddDrawRect(
            ref Rect? combinedRect,
            float x,
            float y,
            float width,
            float height,
            float originX,
            float originY,
            float scaleX,
            float scaleY)
        {
            float x1 = x - originX * scaleX;
            float y1 = y - originY * scaleY;
            float x2 = x + (width - originX) * scaleX;
            float y2 = y + (height - originY) * scaleY;

            Rect rect = new Rect(
                Math.Min(x1, x2),
                Math.Min(y1, y2),
                Math.Max(x1, x2),
                Math.Max(y1, y2));

            combinedRect = combinedRect == null
                ? rect
                : new Rect(
                    Math.Min(combinedRect.Value.x1, rect.x1),
                    Math.Min(combinedRect.Value.y1, rect.y1),
                    Math.Max(combinedRect.Value.x2, rect.x2),
                    Math.Max(combinedRect.Value.y2, rect.y2));
        }

        readonly NoAllocList<string> hiddenDrawboxTags = new(8);
        public NoAllocList<string>.Context UseDrawboxTagsToHide()
        {
            var context = hiddenDrawboxTags.Use();
            try
            {
                GetDrawboxTagsToHide(context.list);
                return context;
            }
            catch
            {
                context.Dispose();
                throw;
            }
        }

        public virtual void GetDrawboxTagsToHide(List<string> output)
        {
            output.Clear();
        }

        public virtual Texture? GetOverrideTexture()
        {
            return null;
        }

        public ZIndex GetRenderZIndex(int childZIndexOffset = 0, int? overrideYPos = null)
        {
            // Child components should be considered part of the parent for z-index rendering
            if (parent != null)
            {
                /*
                // This abstraction system is used to "hook" into parent sprite's child frame matching a certain tag for getting z-index
                // For example it's mainly used to determine z-index of child liftable actor as it's being lifted
                if (childComponent.childSpriteTag != "")
                {
                    Frame? matchingChildFrame = childComponent.parent.spriteInstance.GetCurrentFrame().childFrames.FirstOrDefault(f => f.tags.Contains(childComponent.childSpriteTag));
                    childZIndexOffset = matchingChildFrame?.zIndex ?? childZIndexOffset;
                }
                */

                // Always above the parent's body. Otherwise they tie, and which draws on top depends on which actor was created first
                ZIndex parentZIndex = parent.parentActor.GetRenderZIndex();
                parentZIndex.drawboxOffset += ZIndex.DrawboxOffsetChildActor + childZIndexOffset;
                return parentZIndex;
            }

            if (renderFxAbove)
            {
                return new ZIndex(ZIndex.LayerIndexFxGlobal, zLayerOffset, overrideYPos ?? renderYOverride ?? GetRenderSortY(), childZIndexOffset);
            }

            // Keeps the usual offset/y sort within the airborne layer so nearby airborne actors tiebreak like grounded ones
            if (renderAirborneAbove)
            {
                return new ZIndex(ZIndex.LayerIndexAirborne, zLayerOffset, overrideYPos ?? renderYOverride ?? GetRenderSortY(), childZIndexOffset);
            }

            int baseLayerIndex = GetBaseRenderLayerIndex();
            int layerIndexToUse = baseLayerIndex;
            if (GetUnderLayerRevealShaderInstance() != null)
            {
                layerIndexToUse = Math.Max(layerIndexToUse, baseLayerIndex + 1);
            }

            return new ZIndex(layerIndexToUse, zLayerOffset, overrideYPos ?? renderYOverride ?? GetRenderSortY(), childZIndexOffset);
        }

        // The y this actor sorts at within its sub-layer, by default its pos, which is the middle of most sprites
        protected virtual int GetRenderSortY()
        {
            return pos.y.intVal;
        }

        // Sorts by where the sprite meets the ground, like a character with their feet there, so a small sprite on the ground isn't drawn
        // over someone standing in front of it
        protected int GetGroundRenderSortY()
        {
            Frame frame = spriteInstance.GetCurrentFrame();
            int bottom = frame.rect.h - spriteInstance.GetIntCenter().y + frame.offset.y;
            return pos.y.intVal + bottom - Character.SpriteFeetY;
        }

        // Layer shared by the sprite and its shadow
        public int GetBaseRenderLayerIndex()
        {
            return renderOneLayerUp ? section.baseLayerIndex + 1 : section.baseLayerIndex;
        }

        // Covers both real z height and LandState's spriteOffset-based fake height
        public int GetAirborneHeight()
        {
            return (GetComponent<ZComponent>()?.z.intVal ?? 0) - spriteOffset.y;
        }

        public virtual bool IsVisible()
        {
            for (int i = 0; i < components.Count; i++)
            {
                Component component = components[i];
                if (!component.IsVisible())
                {
                    return false;
                }
            }
            return visible;
        }

        // Called automatically in PostUpdate, should be called manually if you need the new spriteInstance ready before then
        public void RefreshSprite()
        {
            string spriteNameToUse = GetSpriteNameToUse();
            if (spriteNameToUse != spriteInstance.spriteName)
            {
                if (Assets.sprites.ContainsKey(spriteNameToUse))
                {
                    spriteInstance = new SpriteInstance(spriteNameToUse);
                }
                // Already on the fallback, i.e. a dead character asking for char_hurt with its direction component disabled. Recreating it
                // here every frame was the game's biggest allocation in big matches
                else if (spriteInstance.spriteName != "empty")
                {
                    spriteInstance = new SpriteInstance("empty");
                }
            }
            GetComponent<DirectionComponent>()?.SyncXDir(spriteInstance.spriteName);
        }

        public virtual string GetSpriteNameToUse()
        {
            string baseSpriteNameToUse = baseSpriteName;

            Character? chr = this as Character;
            if (chr != null)
            {
                // Ledge jump state is unique in that it puts the player in a "freeze-frame" of the last charstate's exact sprite used
                if (chr.charState is LedgeJumpState ljs)
                {
                    return ljs.baseSpriteName;
                }

                baseSpriteNameToUse = chr.charState.baseSpriteName;
            }
            if (GetComponent<BunnyComponent>() is BunnyComponent bc && bc.bunnyTime > 0)
            {
                baseSpriteNameToUse = bc.baseSpriteName;
            }
            if (GetComponent<DirectionComponent>() is DirectionComponent dc)
            {
                string dcSpriteName = dc.GetSpriteName(baseSpriteNameToUse);
                if (Assets.sprites.ContainsKey(dcSpriteName))
                {
                    baseSpriteNameToUse = dcSpriteName;
                }
                // A sprite with only a right variant (i.e. the shovel) uses it unflipped for up/down
                else if (!Assets.sprites.ContainsKey(baseSpriteNameToUse))
                {
                    string rightSpriteName = StringConcatCache.Get(baseSpriteNameToUse, "_right");
                    if (Assets.sprites.ContainsKey(rightSpriteName)) baseSpriteNameToUse = rightSpriteName;
                }
            }
            if (chr != null && (!chr.lastMoveData.moveAmount.IsZero() || chr.charState.ForceMoveSprite()))
            {
                string moveStr = StringConcatCache.Get(baseSpriteNameToUse, "_move");
                if (Assets.sprites.ContainsKey(moveStr))
                {
                    baseSpriteNameToUse = moveStr;
                }
            }

            return baseSpriteNameToUse;
        }
    }
}
