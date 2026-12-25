using SFML.Graphics;
using Shared;

namespace Royale2D
{
    public class SpriteInstance
    {
        public readonly string spriteName;
        public int frameIndex { get; private set; }
        public int currentFrameTime = 0;   // This is in frames, so 3 would be 3 frames elapsed since current frame index
        public int totalFrameTime = 0;     // This is in frames, so 30 would be 30 frames elapsed since start of entire sprite animation
        public Fd frameSpeed = 1;
        public int loopCount = 0;
        public int elapsedFrames;
        bool frameStarted = true;

        // Looked up once rather than on every access, since collision and rendering read it constantly. A sprite that's missing (i.e. a map's,
        // asked for before its assets load) isn't cached, so it's found once it loads
        Sprite? cachedSprite;
        public Sprite sprite
        {
            get
            {
                if (cachedSprite != null) return cachedSprite;
                if (!Assets.sprites.TryGetValue(spriteName, out Sprite? found)) return Assets.emptySprite;
                cachedSprite = found;
                return found;
            }
        }

        public SpriteInstance(string spriteName)
        {
            this.spriteName = spriteName;
        }

        public void Update()
        {
            elapsedFrames++;
            currentFrameTime++;
            totalFrameTime++;
            if (frameSpeed > 0 && currentFrameTime >= GetCurrentFrame().duration / frameSpeed)
            {
                bool onceEnd = sprite.wrapMode == WrapMode.Once && frameIndex == sprite.frames.Count - 1;
                if (!onceEnd)
                {
                    currentFrameTime = 0;
                    frameIndex++;
                    frameStarted = true;
                    if (frameIndex >= sprite.frames.Count)
                    {
                        frameIndex = Math.Clamp(sprite.loopStartFrame, 0, sprite.frames.Count - 1);
                        totalFrameTime = 0;
                        loopCount++;
                    }
                }
            }
        }

        public void Render(Drawer drawer, float x, float y, ZIndex zIndex, 
            int xDir = 1, int yDir = 1, float xScale = 1, float yScale = 1, float alpha = 1, IntPoint? spriteOffset = null, 
            List<string>? tagsToHide = null, Texture? overrideTexture = null, ShaderInstance? shaderInstance = null, IntRect? overrideSourceRect = null,
            OutlineStyle? outline = null, ShaderInstance? paletteShaderInstance = null, ShaderInstance? overlayShaderInstance = null, float angle = 0)
        {
            Point pos = new Point(x, y);
            Frame currentFrame = sprite.frames[frameIndex];
            IntRect sourceRect = overrideSourceRect ?? currentFrame.rect;
            IntPoint spriteOffsetValue = spriteOffset ?? IntPoint.Zero;

            float frameOffsetX = (currentFrame.offset.x + spriteOffsetValue.x) * xDir;
            float frameOffsetY = currentFrame.offset.y + spriteOffsetValue.y;

            float xDirArg = xDir * xScale;
            float yDirArg = yDir * yScale;
            float bodyXScale = currentFrame.flipX ? -xDirArg : xDirArg;
            float bodyYScale = currentFrame.flipY ? -yDirArg : yDirArg;
            // Scaling applies before rotating, so a mirrored body has to rotate the other way to look like the mirror of the rotated one
            float bodyAngle = (bodyXScale * bodyYScale < 0 ? -currentFrame.rotDegrees : currentFrame.rotDegrees) + angle;

            Point center = GetFloatCenter(sourceRect);

            Texture? texture = currentFrame.texture ?? sprite.texture;
            if (overrideTexture != null)
            {
                texture = overrideTexture;
            }
            if (texture == null)
            {
                return;
            }

            if (tagsToHide == null || !tagsToHide.Contains(currentFrame.tags))
            {
                if (outline != null)
                {
                    RenderOutline(drawer, outline, texture, pos.x + frameOffsetX, pos.y + frameOffsetY, sourceRect, zIndex, center, bodyXScale, bodyYScale, bodyAngle, alpha);
                }

                drawer.DrawTexture(
                    texture: texture,
                    x: pos.x + frameOffsetX,
                    y: pos.y + frameOffsetY,
                    sourceRect: sourceRect,
                    zIndex: zIndex,
                    cx: center.x,
                    cy: center.y,
                    xScale: bodyXScale,
                    yScale: bodyYScale,
                    angle: bodyAngle,
                    alpha: alpha,
                    shaderInstance: shaderInstance ?? paletteShaderInstance);

                // Same z-index, so draw order alone puts it right above the body and below every drawbox, even ones level with the body (i.e. a blanket)
                if (overlayShaderInstance != null)
                {
                    drawer.DrawTexture(texture, pos.x + frameOffsetX, pos.y + frameOffsetY, sourceRect, zIndex, center.x, center.y,
                        bodyXScale, bodyYScale, bodyAngle, alpha, overlayShaderInstance);
                }
            }

            foreach (Drawbox drawbox in currentFrame.drawboxes)
            {
                if (tagsToHide != null && tagsToHide.Contains(drawbox.tags)) continue;

                ZIndex childZ = zIndex;

                // In principle, this should have been done in editor, but I'm not manually changing 1000's of textboxes at this point!
                if (drawbox.tags.Contains("sword") && drawbox.zIndex == 0)
                {
                    drawbox.zIndex = 1;
                }

                childZ.drawboxOffset += drawbox.zIndex * 10; // We multiply by 10 to give leeway to insert more z-indicies in between, like wadable

                drawer.DrawTexture(
                    texture: drawbox.texture,
                    x: pos.x + ((drawbox.pos.x + spriteOffsetValue.x) * xDir),
                    y: pos.y + ((drawbox.pos.y + spriteOffsetValue.y) * yDir),
                    sourceRect: drawbox.rect,
                    zIndex: childZ,
                    cx: 0,
                    cy: 0,
                    xScale: xDir,
                    yScale: yDir,
                    angle: 0,
                    alpha: alpha,
                    shaderInstance: shaderInstance);
            }
        }

        // No downward offset: an outline below the sprite would draw over the shadow and the ground the character stands on
        static readonly (float x, float y)[] OutlineOffsets = [(-1, 0), (1, 0), (0, -1)];

        // Draws the frame's silhouette offset in each direction, below the sprite itself. Drawboxes (sword, shield, etc) are intentionally not outlined
        static void RenderOutline(Drawer drawer, OutlineStyle outline, Texture texture, float x, float y, IntRect sourceRect,
            ZIndex zIndex, Point center, float xScale, float yScale, float angle, float alpha)
        {
            zIndex.drawboxOffset += ZIndex.DrawboxOffsetOutline;

            for (int i = 0; i < OutlineOffsets.Length; i++)
            {
                drawer.DrawTexture(
                    texture: texture,
                    x: x + (OutlineOffsets[i].x * outline.thickness),
                    y: y + (OutlineOffsets[i].y * outline.thickness),
                    sourceRect: sourceRect,
                    zIndex: zIndex,
                    cx: center.x,
                    cy: center.y,
                    xScale: xScale,
                    yScale: yScale,
                    angle: angle,
                    alpha: alpha,
                    shaderInstance: outline.shaderInstance);
            }
        }

        public void ChangeFrameIndex(int newFrameIndex)
        {
            if (newFrameIndex < 0 || newFrameIndex >= sprite.frames.Count) return;
            if (newFrameIndex != frameIndex) frameStarted = true;
            frameIndex = newFrameIndex;
        }

        // Picks up where another sprite's animation is, i.e. the same action turned to another direction's sprite
        public void ContinueFrom(SpriteInstance other)
        {
            frameIndex = Math.Min(other.frameIndex, sprite.frames.Count - 1);
            currentFrameTime = other.currentFrameTime;
            totalFrameTime = other.totalFrameTime;
            elapsedFrames = other.elapsedFrames;
            loopCount = other.loopCount;
            frameStarted = other.frameStarted;
        }

        // True once per frame the animation enters, for triggering its effect POIs
        public bool TakeFrameStarted()
        {
            bool started = frameStarted;
            frameStarted = false;
            return started;
        }

        public void GetFrameColliders(List<Collider> output, List<string> tagsToHide, bool includeSpriteGlobalHitboxes = false)
        {
            output.Clear();
            Frame currentFrame = sprite.frames[frameIndex];

            if (includeSpriteGlobalHitboxes)
            {
                foreach (Hitbox hitbox in sprite.hitboxes)
                {
                    if (tagsToHide.Contains(hitbox.tags)) continue;
                    output.Add(hitbox.ToCollider());
                }
            }

            foreach (Hitbox hitbox in currentFrame.hitboxes)
            {
                if (tagsToHide.Contains(hitbox.tags)) continue;
                output.Add(hitbox.ToCollider());
            }
        }

        public Frame GetCurrentFrame()
        {
            return sprite.frames[frameIndex];
        }

        public bool IsAnimOver()
        {
            return (frameIndex == sprite.frames.Count - 1 && currentFrameTime >= GetCurrentFrame().duration) || loopCount > 0;
        }

        public void Reset()
        {
            frameIndex = 0;
            currentFrameTime = 0;
            totalFrameTime = 0;
            loopCount = 0;
            elapsedFrames = 0;
            frameStarted = true;
        }

        public Point GetFloatCenter()
        {
            return GetFloatCenter(GetCurrentFrame().rect);
        }

        public Point GetFloatCenter(IntRect sourceRect)
        {
            (float cx, float cy) = Helpers.GetAlignmentOriginFloat(sprite.alignment, sourceRect.w, sourceRect.h);
            return new Point(cx, cy);
        }

        public IntPoint GetIntCenter()
        {
            (int cx, int cy) = Helpers.GetAlignmentOriginInt(sprite.alignment, GetCurrentFrame().rect.w, GetCurrentFrame().rect.h);
            return new IntPoint(cx, cy);
        }
    }
}
