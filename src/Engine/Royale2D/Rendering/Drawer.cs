using SFML.Graphics;
using SFML.System;
using System.Text;
using Color = SFML.Graphics.Color;

namespace Royale2D
{
    public class Drawer
    {
        public RenderTexture renderTexture;
        public List<DrawableWrapper> drawableWrappers = [];
        public int drawCallCountInFrame;
        private readonly RectangleShape sharedRectangleShape = new();
        private readonly CircleShape sharedCircleShape = new();
        private readonly ConvexShape sharedConvexShape = new();
        private readonly Vertex[] sharedLineVertices = new Vertex[4];

        // Sprites that end up next to each other after the z sort, with the same texture and shader instance, are drawn in one call.
        // The draw order never changes, so a sprite with a different texture in between starts a new batch
        Vertex[] spriteBatchVertices = new Vertex[4096];
        int spriteBatchVertexCount;
        Texture? spriteBatchTexture;
        ShaderInstance? spriteBatchShaderInstance;

        readonly SFML.Graphics.View defaultView;

        // Set once per frame in PreRender and held for the whole PreRender..PostRender span, so every draw call
        // issued in between (by game/UI code running between those two calls) can cull against it as it comes in
        SFML.Graphics.View currentView;
        Rect viewBounds;

        // The world position the current view is centered on. Kept under the old "pos" name since that's what
        // world-space render code (fx layers, debug draws) historically read off the drawer to place itself
        public Point pos => new Point(currentView.Center.X, currentView.Center.Y);

        public Drawer(int width, int height)
        {
            renderTexture = new RenderTexture((uint)width, (uint)height);
            defaultView = new SFML.Graphics.View(new SFML.Graphics.FloatRect(0, 0, width, height));
            currentView = defaultView;
        }

        // Called between frames, never between PreRender and PostRender
        public void Resize(int width)
        {
            if (renderTexture.Size.X == width) return;
            uint height = renderTexture.Size.Y;
            renderTexture.Dispose();
            renderTexture = new RenderTexture((uint)width, height);
            defaultView.Reset(new SFML.Graphics.FloatRect(0, 0, width, height));
        }

        public void PreRender(SFML.Graphics.View? view = null)
        {
            currentView = view ?? defaultView;
            viewBounds = Rect.CreateWH(
                currentView.Center.X - currentView.Size.X / 2,
                currentView.Center.Y - currentView.Size.Y / 2,
                currentView.Size.X,
                currentView.Size.Y);

            drawableWrappers.Clear();
            drawCallCountInFrame = 0;
            spriteBatchVertexCount = 0;
        }

        // The current view's world-space bounds, for callers that want to do their own visibility checks (e.g. skipping a loop entirely) on top of the automatic per-draw-call culling below
        public Rect GetScreenRect() => viewBounds;

        // In high fidelity mode this draws straight onto the window at its native resolution (letterboxed via the view's
        // Viewport) instead of the fixed 256x224 renderTexture, so sub-pixel draw positions land on much finer increments
        public void PostRender()
        {
            bool renderToWindow = Game.highFidelity;
            currentView.Viewport = renderToWindow ? Game.GetLetterboxViewport((int)renderTexture.Size.X) : new SFML.Graphics.FloatRect(0, 0, 1, 1);

            SFML.Graphics.RenderTarget target = renderToWindow ? Game.window : renderTexture;
            target.SetView(currentView);
            if (!renderToWindow)
            {
                renderTexture.Clear(Color.Transparent);
            }

            drawableWrappers.SortNoAlloc(DrawableWrapperComparer.instance);

            foreach (DrawableWrapper drawableWrapper in drawableWrappers)
            {
                if (drawableWrapper.sprite != null)
                {
                    SpriteWrapper sprite = drawableWrapper.sprite.Value;
                    if (sprite.texture != spriteBatchTexture || drawableWrapper.shaderInstance != spriteBatchShaderInstance)
                    {
                        FlushSpriteBatch(target);
                        spriteBatchTexture = sprite.texture;
                        spriteBatchShaderInstance = drawableWrapper.shaderInstance;
                    }
                    AddToSpriteBatch(sprite);
                    continue;
                }

                FlushSpriteBatch(target);
                if (drawableWrapper.rectangleShape != null)
                {
                    DrawRectangleShapeWrapper(target, drawableWrapper.rectangleShape.Value, drawableWrapper.shaderInstance);
                }
                else if (drawableWrapper.circleShape != null)
                {
                    DrawCircleShapeWrapper(target, drawableWrapper.circleShape.Value, drawableWrapper.shaderInstance);
                }
                else if (drawableWrapper.convexShape != null)
                {
                    DrawConvexShapeWrapper(target, drawableWrapper.convexShape.Value, drawableWrapper.shaderInstance);
                }
                else if (drawableWrapper.line != null)
                {
                    DrawLineWrapper(target, drawableWrapper.line.Value, drawableWrapper.shaderInstance);
                }
                else if (drawableWrapper.drawable != null)
                {
                    DrawDrawable(target, drawableWrapper.drawable, drawableWrapper.shaderInstance);
                }
            }
            FlushSpriteBatch(target);
            spriteBatchTexture = null;
            spriteBatchShaderInstance = null;

            if (!renderToWindow)
            {
                renderTexture.Display();
            }
        }

        private void DrawDrawable(SFML.Graphics.RenderTarget target, Drawable drawable, ShaderInstance? shaderInstance)
        {
            if (shaderInstance != null)
            {
                target.Draw(drawable, new RenderStates(shaderInstance.GetShader()));
                drawCallCountInFrame++;
            }
            else
            {
                target.Draw(drawable);
                drawCallCountInFrame++;
            }
        }

        // Builds the same quad SFML's Sprite would, with the same transform math as its Transformable, so batched sprites land exactly where they used to
        void AddToSpriteBatch(in SpriteWrapper sprite)
        {
            SFML.Graphics.IntRect rect = sprite.textureRect;
            if (!sprite.hasTextureRect)
            {
                Vector2u textureSize = sprite.texture.Size;
                rect = new SFML.Graphics.IntRect(0, 0, (int)textureSize.X, (int)textureSize.Y);
            }
            float width = MathF.Abs(rect.Width);
            float height = MathF.Abs(rect.Height);
            float left = rect.Left;
            float right = left + rect.Width;
            float top = rect.Top;
            float bottom = top + rect.Height;

            float angle = -sprite.rotation * 3.141592654f / 180f;
            float cosine = (float)Math.Cos(angle);
            float sine = (float)Math.Sin(angle);
            float sxc = sprite.scale.X * cosine;
            float syc = sprite.scale.Y * cosine;
            float sxs = sprite.scale.X * sine;
            float sys = sprite.scale.Y * sine;
            float tx = -sprite.origin.X * sxc - sprite.origin.Y * sys + sprite.position.X;
            float ty = sprite.origin.X * sxs - sprite.origin.Y * syc + sprite.position.Y;

            if (spriteBatchVertexCount + 4 > spriteBatchVertices.Length)
            {
                Array.Resize(ref spriteBatchVertices, spriteBatchVertices.Length * 2);
            }

            int v = spriteBatchVertexCount;
            spriteBatchVertices[v] = new Vertex(new Vector2f(tx, ty), sprite.color, new Vector2f(left, top));
            spriteBatchVertices[v + 1] = new Vertex(new Vector2f(sys * height + tx, syc * height + ty), sprite.color, new Vector2f(left, bottom));
            spriteBatchVertices[v + 2] = new Vertex(new Vector2f(sxc * width + sys * height + tx, -sxs * width + syc * height + ty), sprite.color, new Vector2f(right, bottom));
            spriteBatchVertices[v + 3] = new Vertex(new Vector2f(sxc * width + tx, -sxs * width + ty), sprite.color, new Vector2f(right, top));
            spriteBatchVertexCount += 4;
        }

        void FlushSpriteBatch(SFML.Graphics.RenderTarget target)
        {
            if (spriteBatchVertexCount == 0) return;

            RenderStates states = RenderStates.Default;
            states.Texture = spriteBatchTexture;
            states.Shader = spriteBatchShaderInstance?.GetShader();
            target.Draw(spriteBatchVertices, 0, (uint)spriteBatchVertexCount, PrimitiveType.Quads, states);
            drawCallCountInFrame++;
            spriteBatchVertexCount = 0;
        }

        private void DrawRectangleShapeWrapper(SFML.Graphics.RenderTarget target, RectangleShapeWrapper rectangleShapeWrapper, ShaderInstance? shaderInstance)
        {
            sharedRectangleShape.Size = rectangleShapeWrapper.size;
            sharedRectangleShape.Position = rectangleShapeWrapper.position;
            sharedRectangleShape.FillColor = rectangleShapeWrapper.fillColor;
            sharedRectangleShape.OutlineColor = rectangleShapeWrapper.outlineColor;
            sharedRectangleShape.OutlineThickness = rectangleShapeWrapper.outlineThickness;

            DrawDrawable(target, sharedRectangleShape, shaderInstance);
        }

        private void DrawCircleShapeWrapper(SFML.Graphics.RenderTarget target, CircleShapeWrapper circleShapeWrapper, ShaderInstance? shaderInstance)
        {
            sharedCircleShape.Radius = circleShapeWrapper.radius;
            sharedCircleShape.SetPointCount(circleShapeWrapper.pointCount);
            sharedCircleShape.Position = circleShapeWrapper.position;
            sharedCircleShape.Origin = circleShapeWrapper.origin;
            sharedCircleShape.FillColor = circleShapeWrapper.fillColor;
            sharedCircleShape.OutlineColor = circleShapeWrapper.outlineColor;
            sharedCircleShape.OutlineThickness = circleShapeWrapper.outlineThickness;

            DrawDrawable(target, sharedCircleShape, shaderInstance);
        }

        private void DrawConvexShapeWrapper(SFML.Graphics.RenderTarget target, ConvexShapeWrapper convexShapeWrapper, ShaderInstance? shaderInstance)
        {
            if (convexShapeWrapper.intPoints != null)
            {
                sharedConvexShape.SetPointCount((uint)convexShapeWrapper.intPoints.Count);
                for (int i = 0; i < convexShapeWrapper.intPoints.Count; i++)
                {
                    float x = convexShapeWrapper.intPoints[i].x;
                    float y = convexShapeWrapper.intPoints[i].y;
                    sharedConvexShape.SetPoint((uint)i, new Vector2f(x, y));
                }
            }
            else if (convexShapeWrapper.points != null)
            {
                sharedConvexShape.SetPointCount((uint)convexShapeWrapper.points.Count);
                for (int i = 0; i < convexShapeWrapper.points.Count; i++)
                {
                    float x = convexShapeWrapper.points[i].x;
                    float y = convexShapeWrapper.points[i].y;
                    sharedConvexShape.SetPoint((uint)i, new Vector2f(x, y));
                }
            }

            sharedConvexShape.FillColor = convexShapeWrapper.fillColor;
            sharedConvexShape.OutlineColor = convexShapeWrapper.outlineColor;
            sharedConvexShape.OutlineThickness = convexShapeWrapper.outlineThickness;

            DrawDrawable(target, sharedConvexShape, shaderInstance);
        }

        // A quad thickness wide along the line, built into one shared vertex array so line draws don't allocate
        private void DrawLineWrapper(SFML.Graphics.RenderTarget target, LineWrapper lineWrapper, ShaderInstance? shaderInstance)
        {
            Vector2f direction = lineWrapper.point2 - lineWrapper.point1;
            Vector2f unitDirection = direction / MathF.Sqrt(direction.X * direction.X + direction.Y * direction.Y);
            Vector2f unitPerpendicular = new Vector2f(-unitDirection.Y, unitDirection.X);
            Vector2f offset = (lineWrapper.thickness / 2.0f) * unitPerpendicular;

            sharedLineVertices[0] = new Vertex(lineWrapper.point1 + offset, lineWrapper.color);
            sharedLineVertices[1] = new Vertex(lineWrapper.point2 + offset, lineWrapper.color);
            sharedLineVertices[2] = new Vertex(lineWrapper.point2 - offset, lineWrapper.color);
            sharedLineVertices[3] = new Vertex(lineWrapper.point1 - offset, lineWrapper.color);

            if (shaderInstance != null)
            {
                target.Draw(sharedLineVertices, PrimitiveType.Quads, new RenderStates(shaderInstance.GetShader()));
            }
            else
            {
                target.Draw(sharedLineVertices, PrimitiveType.Quads);
            }
            drawCallCountInFrame++;
        }

        private void DrawInternal(Drawable drawable, ZIndex zIndex = default, ShaderInstance? shaderInstance = null)
        {
            drawableWrappers.Add(new DrawableWrapper(drawable, zIndex, shaderInstance, drawableWrappers.Count));
        }

        private void DrawInternal(SpriteWrapper sprite, ZIndex zIndex = default, ShaderInstance? shaderInstance = null)
        {
            if (!IsSpriteVisible(sprite)) return;
            drawableWrappers.Add(new DrawableWrapper(sprite, zIndex, shaderInstance, drawableWrappers.Count));
        }

        private void DrawInternal(RectangleShapeWrapper rectangleShape, ZIndex zIndex = default, ShaderInstance? shaderInstance = null)
        {
            float pad = rectangleShape.outlineThickness;
            Rect bounds = Rect.CreateWH(rectangleShape.position.X - pad, rectangleShape.position.Y - pad, rectangleShape.size.X + pad * 2, rectangleShape.size.Y + pad * 2);
            if (!viewBounds.Overlaps(bounds, true)) return;

            drawableWrappers.Add(new DrawableWrapper(rectangleShape, zIndex, shaderInstance, drawableWrappers.Count));
        }

        private void DrawInternal(CircleShapeWrapper circleShape, ZIndex zIndex = default, ShaderInstance? shaderInstance = null)
        {
            float r = circleShape.radius + circleShape.outlineThickness;
            Rect bounds = Rect.CreateWH(circleShape.position.X - r, circleShape.position.Y - r, r * 2, r * 2);
            if (!viewBounds.Overlaps(bounds, true)) return;

            drawableWrappers.Add(new DrawableWrapper(circleShape, zIndex, shaderInstance, drawableWrappers.Count));
        }

        private void DrawInternal(ConvexShapeWrapper convexShape, ZIndex zIndex = default, ShaderInstance? shaderInstance = null)
        {
            if (!IsConvexVisible(convexShape)) return;
            drawableWrappers.Add(new DrawableWrapper(convexShape, zIndex, shaderInstance, drawableWrappers.Count));
        }

        // A circle around the sprite's position (its rotation pivot) that's guaranteed to contain it no matter its rotation, so this stays correct without needing trig per draw call
        private bool IsSpriteVisible(SpriteWrapper sprite)
        {
            float width;
            float height;
            if (sprite.hasTextureRect)
            {
                width = sprite.textureRect.Width;
                height = sprite.textureRect.Height;
            }
            else
            {
                Vector2u textureSize = sprite.texture.Size;
                width = textureSize.X;
                height = textureSize.Y;
            }

            float scaleX = MathF.Abs(sprite.scale.X);
            float scaleY = MathF.Abs(sprite.scale.Y);
            float w = width * scaleX;
            float h = height * scaleY;
            float ox = sprite.origin.X * scaleX;
            float oy = sprite.origin.Y * scaleY;

            float maxDx = MathF.Max(ox, w - ox);
            float maxDy = MathF.Max(oy, h - oy);
            float radius = MathF.Sqrt(maxDx * maxDx + maxDy * maxDy);

            Rect bounds = Rect.CreateWH(sprite.position.X - radius, sprite.position.Y - radius, radius * 2, radius * 2);
            return viewBounds.Overlaps(bounds, true);
        }

        private bool IsConvexVisible(ConvexShapeWrapper convexShape)
        {
            float minX = float.MaxValue, minY = float.MaxValue, maxX = float.MinValue, maxY = float.MinValue;
            if (convexShape.intPoints != null)
            {
                foreach (IntPoint p in convexShape.intPoints)
                {
                    if (p.x < minX) minX = p.x;
                    if (p.x > maxX) maxX = p.x;
                    if (p.y < minY) minY = p.y;
                    if (p.y > maxY) maxY = p.y;
                }
            }
            else if (convexShape.points != null)
            {
                foreach (Point p in convexShape.points)
                {
                    if (p.x < minX) minX = p.x;
                    if (p.x > maxX) maxX = p.x;
                    if (p.y < minY) minY = p.y;
                    if (p.y > maxY) maxY = p.y;
                }
            }
            else
            {
                return false;
            }

            float pad = convexShape.outlineThickness;
            return viewBounds.Overlaps(new Rect(minX - pad, minY - pad, maxX + pad, maxY + pad), true);
        }

        public void DrawTexture(Texture texture, float x, float y, ZIndex zIndex = default, float alpha = 1, float xScale = 1, float yScale = 1)
        {
            var sprite = new SpriteWrapper(
                texture,
                new Vector2f(x, y),
                new Vector2f(xScale, yScale),
                new Color(255, 255, 255, (byte)(alpha * 255)));

            DrawInternal(sprite, zIndex);
        }

        // Not culled, so callers should do their own visibility checks
        public void DrawDrawable(Drawable drawable, ZIndex zIndex = default)
        {
            DrawInternal(drawable, zIndex);
        }

        public void DrawTexture(string textureName, float x, float y, ZIndex zIndex = default, float xScale = 1, float yScale = 1)
        {
            DrawTexture(Assets.textures[textureName], x, y, zIndex, xScale: xScale, yScale: yScale);
        }

        public void DrawTexture(Texture texture, float x, float y, IntRect sourceRect, ZIndex zIndex,
            float cx = 0, float cy = 0, float xScale = 1, float yScale = 1, float angle = 0, float alpha = 1, ShaderInstance? shaderInstance = null)
        {
            var sprite = new SpriteWrapper(
                texture,
                new SFML.Graphics.IntRect((int)sourceRect.x1, (int)sourceRect.y1, (int)sourceRect.w, (int)sourceRect.h),
                new Vector2f(x, y),
                new Vector2f(cx, cy),
                new Vector2f(xScale, yScale),
                angle,
                new Color(255, 255, 255, (byte)(alpha * 255)));

            DrawInternal(sprite, zIndex, shaderInstance: shaderInstance);
        }

        public void DrawLine(float x1, float y1, float x2, float y2, Color color, float thickness, ZIndex zIndex = default)
        {
            float pad = thickness;
            Rect bounds = new Rect(MathF.Min(x1, x2) - pad, MathF.Min(y1, y2) - pad, MathF.Max(x1, x2) + pad, MathF.Max(y1, y2) + pad);
            if (!viewBounds.Overlaps(bounds, true)) return;

            drawableWrappers.Add(new DrawableWrapper(new LineWrapper(new Vector2f(x1, y1), new Vector2f(x2, y2), color, thickness), zIndex, null, drawableWrappers.Count));
        }

        public void DrawCircle(float x, float y, float radius, bool filled, Color color, float thickness = 0, Color? outlineColor = null, uint? pointCount = null, ZIndex zIndex = default)
        {
            Color fillColor;
            Color finalOutlineColor = Color.White;
            float finalOutlineThickness = 0;
            if (filled)
            {
                fillColor = color;
                if (outlineColor != null)
                {
                    finalOutlineColor = (Color)outlineColor;
                    finalOutlineThickness = thickness;
                }
            }
            else
            {
                fillColor = Color.Transparent;
                finalOutlineColor = color;
                finalOutlineThickness = thickness;
            }
            var circle = new CircleShapeWrapper(
                radius,
                new Vector2f(x, y),
                new Vector2f(radius, radius),
                fillColor,
                finalOutlineColor,
                finalOutlineThickness,
                pointCount ?? CircleShapeWrapper.DefaultPointCount);

            DrawInternal(circle, zIndex);
        }

        public void DrawPixel(float x, float y, Color color, ZIndex zIndex = default)
        {
            var rect = new RectangleShapeWrapper(
                new Vector2f(1, 1),
                new Vector2f(x, y),
                color,
                Color.White,
                0);

            DrawInternal(rect, zIndex);
        }

        public void DrawRect(float x1, float y1, float x2, float y2, bool filled, Color color, float thickness, Color? outlineColor = null, ZIndex zIndex = default)
        {
            Color fillColor;
            Color finalOutlineColor = Color.White;
            float finalOutlineThickness = 0;
            if (filled)
            {
                fillColor = color;
                if (outlineColor != null)
                {
                    finalOutlineColor = (Color)outlineColor;
                    finalOutlineThickness = thickness;
                }
            }
            else
            {
                fillColor = Color.Transparent;
                finalOutlineColor = outlineColor ?? color;
                finalOutlineThickness = thickness;
            }
            var rect = new RectangleShapeWrapper(
                new Vector2f(x2 - x1, y2 - y1),
                new Vector2f(x1, y1),
                fillColor,
                finalOutlineColor,
                finalOutlineThickness);

            DrawInternal(rect, zIndex);
        }

        public void DrawRectWH(float x1, float y1, float w, float h, bool filled, Color color, int thickness, Color? outlineColor = null, ZIndex zIndex = default)
        {
            DrawRect(x1, y1, x1 + w, y1 + h, filled, color, thickness, outlineColor, zIndex);
        }

        public void DrawPolygon(List<IntPoint> points, Color color, bool fill, ZIndex zIndex = default)
        {
            Color fillColor = Color.White;
            Color outlineColor = Color.White;
            float outlineThickness = 0;
            if (fill)
            {
                fillColor = color;
            }
            else
            {
                outlineColor = color;
                outlineThickness = 1;
            }
            var shape = new ConvexShapeWrapper(points, fillColor, outlineColor, outlineThickness);

            DrawInternal(shape, zIndex);
        }

        // The points are read when the frame is drawn, not now, so they must stay unchanged until then
        public void DrawPolygon(List<Point> points, Color color, bool fill, ZIndex zIndex = default, Color? fillOutlineColor = null, float fillOutlineThickness = 1)
        {
            Color fillColor = Color.White;
            Color outlineColor = Color.White;
            float outlineThickness = 0;
            if (fill)
            {
                fillColor = color;
                if (fillOutlineColor is Color fillOutline)
                {
                    outlineColor = fillOutline;
                    outlineThickness = fillOutlineThickness;
                }
            }
            else
            {
                outlineColor = color;
                outlineThickness = 1;
            }
            var shape = new ConvexShapeWrapper(points, fillColor, outlineColor, outlineThickness);

            DrawInternal(shape, zIndex);
        }

        public float DrawText(
            string text,
            float x,
            float y,
            AlignX alignX = AlignX.Left,
            AlignY alignY = AlignY.Top,
            FontType fontType = FontType.Normal,
            ZIndex zIndex = default,
            int letterSpacing = 0,
            Color? color = null,
            int lineSpacing = DefaultLineSpacing,
            ShaderInstance? shaderInstance = null)
        {
            return DrawText(
                new TextSource(text),
                x,
                y,
                alignX,
                alignY,
                fontType,
                zIndex,
                letterSpacing,
                color,
                lineSpacing,
                shaderInstance);
        }

        public float DrawText(
            StringBuilder text,
            float x,
            float y,
            AlignX alignX = AlignX.Left,
            AlignY alignY = AlignY.Top,
            FontType fontType = FontType.Normal,
            ZIndex zIndex = default,
            int letterSpacing = 0,
            Color? color = null,
            int lineSpacing = DefaultLineSpacing)
        {
            return DrawText(
                new TextSource(text),
                x,
                y,
                alignX,
                alignY,
                fontType,
                zIndex,
                letterSpacing,
                color,
                lineSpacing);
        }

        // Extra pixels between lines of multi-line text
        public const int DefaultLineSpacing = 2;

        private float DrawText(
            TextSource text,
            float x,
            float y,
            AlignX alignX,
            AlignY alignY,
            FontType fontType,
            ZIndex zIndex,
            int letterSpacing,
            Color? color,
            int lineSpacing,
            ShaderInstance? shaderInstance = null)
        {
            BitmapFont bitmapFont = BitmapFont.FromFontType(fontType);
            Color textColor = color ?? Color.White;

            int maxTextW = 0;

            float scale = bitmapFont.scale;
            int charH = bitmapFont.textureCharHeight;
            int textW = 0;
            float textH = 0;
            int paddingX = bitmapFont.paddingX + letterSpacing;
            Dictionary<char, FontCharData> charMap = bitmapFont.charMap;

            int currentStartIndex = 0;

            while (currentStartIndex <= text.Length)
            {
                int currentEndIndex = currentStartIndex;

                while (currentEndIndex < text.Length &&
                       text[currentEndIndex] != '\n')
                {
                    currentEndIndex++;
                }

                for (int i = currentStartIndex; i < currentEndIndex; i++)
                {
                    char c = text[i];

                    if (!charMap.TryGetValue(c, out FontCharData? charData))
                    {
                        charData = charMap['?'];
                    }

                    textW += (charData.width + paddingX);
                }

                Point offset = new();

                if (alignX == AlignX.Center) offset.x -= textW / 2;
                if (alignX == AlignX.Right) offset.x -= textW;
                if (alignY == AlignY.Middle) offset.y -= charH / 2;
                if (alignY == AlignY.Bottom) offset.y -= charH;

                int charX = 0;

                for (int i = currentStartIndex; i < currentEndIndex; i++)
                {
                    char c = text[i];

                    if (!charMap.TryGetValue(c, out FontCharData? charData))
                    {
                        charData = charMap['?'];
                    }

                    int charW = charData.width;
                    int position = charData.index;
                    int xPos = position % bitmapFont.columnCount * bitmapFont.cellSize;
                    int yPos = position / bitmapFont.columnCount * bitmapFont.cellSize;

                    SpriteWrapper sprite = new(
                        bitmapFont.texture,
                        new SFML.Graphics.IntRect(xPos, yPos, charW, charH),
                        new Vector2f(
                            x + bitmapFont.drawOffset.X + (charX + offset.x) * scale,
                            y + bitmapFont.drawOffset.Y + textH + offset.y * scale),
                        default,
                        new Vector2f(scale, scale),
                        0,
                        textColor);

                    DrawInternal(sprite, zIndex, shaderInstance);

                    charX += (charW + paddingX);
                }

                if (textW > maxTextW)
                {
                    maxTextW = textW;
                }

                textW = 0;
                textH += bitmapFont.charHeight + lineSpacing;
                currentStartIndex = currentEndIndex + 1;
            }

            return maxTextW * scale;
        }
    }

    // Abstraction layer around text scale/quality and swapping of fonts
    public enum FontType
    {
        Small,
        Normal,
        NumberHUD,
        NumberItemBox,
        NumberWorld
    }
}
