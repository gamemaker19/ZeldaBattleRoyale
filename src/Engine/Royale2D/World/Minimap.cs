using SFML.Graphics;
using SFML.System;
using Color = SFML.Graphics.Color;

namespace Royale2D
{
    public readonly struct MinimapMarker
    {
        public readonly Point pos;
        public readonly Color color;
        // The viewer's own marker, drawn with its own animated sprite after everything else so item icons never hide it
        public readonly bool isSelf;

        public MinimapMarker(Point pos, Color color, bool isSelf = false)
        {
            this.pos = pos;
            this.color = color;
            this.isSelf = isSelf;
        }
    }

    public class Minimap
    {
        const string SelfMarkerSpriteName = "map_player_self";
        Storm storm;

        int minimapWidth;
        int minimapHeight;

        float startX;
        float startY;

        // All these "actual" variables represent the actual representation of map pixels and not the padding
        int actualMinimapWidth;
        int actualMinimapHeight;
        float actualMinimapRatio;

        string renderTextureName;
        // Full screen minimaps use their own icon sprites, sized for the larger map
        bool useBigIcons;

        /*
        public float msFlashTime = 0;
        public int msFlashIndex = 0;
        public float msBlinkTime = 0;
        public bool msBlink = false;
        */

        TextureManager textureManager => storm.world.textureManager;
        RenderTexture renderTexture => textureManager.GetRenderTexture(renderTextureName);
        private readonly RectangleShape stormRect = new();
        private readonly CircleShape stormCircle = new();
        private readonly CircleShape dotCircle = new();
        private readonly RectangleShape viewRectShape = new();
        // Batched into one draw, since there can be hundreds
        private Vertex[] pixelVertices = new Vertex[4 * 128];
        private int pixelVertexCount;
        private Vertex[] markerVertices = new Vertex[4 * 128];
        static readonly Color ViewRectFillColor = new(255, 255, 255, 70);
        static readonly Color ViewRectOutlineColor = new(255, 255, 255, 200);
        public static readonly Color FortuneColor = new(190, 60, 255);
        private readonly SFML.Graphics.Sprite sharedSprite = new();

        /*
        - mapWidth: the width of the entire map in pixels (# tile cols * 8)
        - mapHeight: the height of the entire map in pixels (# tile rows * 8)
        - minimapWidth: the width of the entire minimap in pixels
        - minimapHeight: the height of the entire minimap in pixels
        - startX / startY / endX / endY: 
            - The map image itself may have some padding around its edges that depict cliffs/clouds that are not representative of actual map pixels.
            - That's what these set of coordinates are for. They represent the rectanglar area inside the minimap that are the actual representation of map pixels.
            - To simplify an already complex system, we enforce a requirement that these 4 coords must create a rect whose width/height matches ratio of map itself
        */
        public Minimap(int mapWidth, int mapHeight, int minimapWidth, int minimapHeight, int startX, int startY, int endX, int endY, Storm storm, string renderTextureName, bool useBigIcons = false)
        {
            this.useBigIcons = useBigIcons;
            this.minimapWidth = minimapWidth;
            this.minimapHeight = minimapHeight;

            this.startX = startX;
            this.startY = startY;

            this.actualMinimapWidth = endX - startX;
            this.actualMinimapHeight = endY - startY;

            this.actualMinimapRatio = actualMinimapWidth / (float)mapWidth;

            if (!Helpers.AreClose(actualMinimapWidth / (float)actualMinimapHeight, mapWidth / (float)mapHeight, 0.1f))
            {
                throw new Exception("start/end x/y do not match minimap ratio.");
            }

            this.storm = storm;
            this.renderTextureName = renderTextureName;
            textureManager.AddRenderTexture(renderTextureName, (uint)minimapWidth, (uint)minimapHeight);

        }

        public void Update()
        {
            /*
            msBlinkTime += Game.spfConst;
            if (msBlinkTime > 0.5)
            {
                msBlinkTime = 0;
                msBlink = !msBlink;
            }
            */
        }

        public void Render(Drawer drawer, int x, int y, string? additionalSpriteName = null, Point additionalSpriteMapPos = default, bool drawTrackedItems = false)
        {
            Render(drawer, x, y, additionalSpriteName, additionalSpriteMapPos, null, drawTrackedItems: drawTrackedItems);
        }

        // mapViewRect: optional rect in overworld map pixels to outline, e.g. the free look camera's view
        // magicMirrorPos: optional overworld pos the magic mirror would warp to, drawn blinking
        public void Render(Drawer drawer, int x, int y, string additionalSpriteName, List<MinimapMarker> markers, Rect? mapViewRect = null, bool drawTrackedItems = false, Point? magicMirrorPos = null)
        {
            Render(drawer, x, y, additionalSpriteName, default, markers, mapViewRect, drawTrackedItems, magicMirrorPos);
        }

        void Render(Drawer drawer, int x, int y, string? additionalSpriteName, Point additionalSpriteMapPos, List<MinimapMarker>? markers, Rect? mapViewRect = null, bool drawTrackedItems = false, Point? magicMirrorPos = null)
        {
            Game.StartEarlyGpuDraws();
            renderTexture.Clear(Color.Transparent);

            RenderStates states = new RenderStates(renderTexture.Texture);
            states.BlendMode = new BlendMode(BlendMode.Factor.One, BlendMode.Factor.One, BlendMode.Equation.Subtract);

            // Initial storm rect
            stormRect.Size = new Vector2f(minimapWidth, minimapHeight);
            stormRect.Position = new Vector2f(0, 0);
            stormRect.FillColor = Colors.StormColor;
            stormRect.OutlineColor = Color.White;
            stormRect.OutlineThickness = 0;
            if (!storm.isHidden) renderTexture.Draw(stormRect, states);

            // With no safe zone left, the storm rect above covers everything
            if (storm.hasSafeZone)
            {
                // The current safe zone. It is a circle "scooped out" of the rectangle above
                stormCircle.Radius = MathF.Ceiling(storm.currentStormRadiusFloat * actualMinimapRatio);
                stormCircle.FillColor = Colors.StormColor;
                stormCircle.OutlineColor = Color.White;
                stormCircle.OutlineThickness = 0;
                stormCircle.Origin = new Vector2f(stormCircle.Radius, stormCircle.Radius);
                Point minimapStormCenter = GetMinimapPos(storm.currentStormCenter.ToFloatPoint());
                stormCircle.Position = new Vector2f(minimapStormCenter.x, minimapStormCenter.y);
                renderTexture.Draw(stormCircle, states);

                // Red outline of the current safe zone
                stormCircle.OutlineThickness = 1;
                stormCircle.OutlineColor = Color.Red;
                stormCircle.FillColor = Color.Transparent;
                renderTexture.Draw(stormCircle);

                // A black circle outline representing the next safe zone
                stormCircle.Radius = MathF.Ceiling(storm.nextStormRadius.floatVal * actualMinimapRatio);
                stormCircle.OutlineThickness = 1;
                stormCircle.OutlineColor = Color.Black;
                stormCircle.FillColor = Color.Transparent;
                stormCircle.Origin = new Vector2f(stormCircle.Radius, stormCircle.Radius);
                Point nextStormCenter = GetMinimapPos(storm.nextStormCenter.ToFloatPoint());
                stormCircle.Position = new Vector2f(nextStormCenter.x, nextStormCenter.y);
                renderTexture.Draw(stormCircle);
            }

            // Fortune teller reveal: a blinking outline of a future safe zone, until the storm catches up and shows it as the next zone
            if (storm.world.specCharacter.boughtFortune
                && !storm.world.IsMoonPearlMode()
                && storm.stormPhase < DialogState.FortuneRevealedStormPhase
                && storm.GetScheduledStormCircle(DialogState.FortuneRevealedStormPhase) is StormCircle fortuneCircle
                && Game.frameCount % 60 < 30)
            {
                stormCircle.Radius = MathF.Ceiling(fortuneCircle.radius.floatVal * actualMinimapRatio);
                stormCircle.OutlineThickness = 1;
                stormCircle.OutlineColor = FortuneColor;
                stormCircle.FillColor = Color.Transparent;
                stormCircle.Origin = new Vector2f(stormCircle.Radius, stormCircle.Radius);
                Point fortuneCenter = GetMinimapPos(fortuneCircle.center.ToFloatPoint());
                stormCircle.Position = new Vector2f(fortuneCenter.x, fortuneCenter.y);
                renderTexture.Draw(stormCircle);
            }

            if (mapViewRect != null)
            {
                Point topLeft = GetMinimapPos(new Point(mapViewRect.Value.x1, mapViewRect.Value.y1));
                Point botRight = GetMinimapPos(new Point(mapViewRect.Value.x2, mapViewRect.Value.y2));
                viewRectShape.Position = new Vector2f(MathF.Round(topLeft.x), MathF.Round(topLeft.y));
                viewRectShape.Size = new Vector2f(MathF.Max(1, MathF.Round(botRight.x - topLeft.x)), MathF.Max(1, MathF.Round(botRight.y - topLeft.y)));
                viewRectShape.FillColor = ViewRectFillColor;
                viewRectShape.OutlineColor = ViewRectOutlineColor;
                viewRectShape.OutlineThickness = 1;
                renderTexture.Draw(viewRectShape);
            }

            // Under the player markers, which matter more
            if (drawTrackedItems) storm.world.compassTracker.RenderMinimapReveals(this);

            if (additionalSpriteName != null)
            {
                if (markers != null)
                {
                    DrawMarkers(additionalSpriteName, markers);
                }
                else
                {
                    DrawSpriteOnMinimap(additionalSpriteName, additionalSpriteMapPos, Color.White);
                }
            }

            // After the player markers, so item blips stay visible under a player standing on them
            if (magicMirrorPos != null && Game.frameCount % 30 < 15)
            {
                DrawSpriteOnMinimap("map_mirror", magicMirrorPos.Value, Color.White);
            }

            if (drawTrackedItems && storm.world.IsMoonPearlMode())
            {
                storm.world.moonPearlSpawner?.RenderMinimapIcons(this, useBigIcons);
                storm.world.moonPearlTracker.RenderMinimapIcons(this, useBigIcons);
            }

            if (drawTrackedItems) storm.world.crystalDropSpawner?.RenderMinimapIcons(this, useBigIcons);
            if (drawTrackedItems) storm.world.triforceTracker.RenderMinimapIcons(this, useBigIcons);

            if (drawTrackedItems && storm.world.masterSwordTracker.TryGetMinimapIcon(useBigIcons, out string swordSpriteName, out Point swordPos, out int swordFrameIndex))
            {
                DrawSpriteOnMinimap(swordSpriteName, swordPos, Color.White, swordFrameIndex);
            }

            if (drawTrackedItems)
            {
                storm.world.mapMarkers.RenderMinimapIcons(this, useBigIcons);
                if (Debug.main?.showAllMinimapDots == true)
                {
                    DigSpotPlacer.RenderMinimapDots(storm.world, this, useBigIcons);
                    TreePlacer.RenderMinimapDots(storm.world, this, useBigIcons);
                }
            }

            // The viewer's own marker, animated so it's easy to find among the others
            if (additionalSpriteName != null && markers != null)
            {
                int selfFrameIndex = Assets.GetSprite(SelfMarkerSpriteName).GetLoopFrameIndex(Game.frameCount);
                foreach (MinimapMarker marker in markers)
                {
                    if (marker.isSelf) DrawSpriteOnMinimap(SelfMarkerSpriteName, marker.pos, marker.color, selfFrameIndex);
                }
            }

            renderTexture.Display();
            Game.EndEarlyGpuDraws();

            drawer.DrawTexture(renderTexture.Texture, x, y);
        }

        public void DrawSpriteOnMinimap(string spriteName, Point mapPos, Color color, int frameIndex = 0)
        {
            Sprite sprite = Assets.GetSprite(spriteName);
            IntRect spriteRect = sprite.frames[frameIndex].rect;
            var minimapPos = GetMinimapPos(mapPos);
            sharedSprite.Texture = sprite.frames[frameIndex].texture;
            sharedSprite.TextureRect = new SFML.Graphics.IntRect(spriteRect.x1, spriteRect.y1, spriteRect.w, spriteRect.h);
            sharedSprite.Origin = new Vector2f(spriteRect.w / 2, spriteRect.h / 2);
            // Snap to whole pixels: the render texture uses point sampling, so a marker this small drawn at a
            // fractional position can rasterize a row/col wider or narrower than its actual size (looks scaled/clipped).
            sharedSprite.Position = new Vector2f(MathF.Round(minimapPos.x), MathF.Round(minimapPos.y));
            sharedSprite.Scale = new Vector2f(1, 1);
            sharedSprite.Rotation = 0;
            sharedSprite.Color = color;
            renderTexture.Draw(sharedSprite);
        }

        // Batched into one draw, since moon pearl mode can show a marker for every player
        void DrawMarkers(string spriteName, List<MinimapMarker> markers)
        {
            Sprite sprite = Assets.GetSprite(spriteName);
            IntRect spriteRect = sprite.frames[0].rect;
            float originX = spriteRect.w / 2;
            float originY = spriteRect.h / 2;
            int count = 0;
            for (int i = 0; i < markers.Count; i++)
            {
                if (markers[i].isSelf) continue;
                if (count + 4 > markerVertices.Length) Array.Resize(ref markerVertices, markerVertices.Length * 2);
                Point minimapPos = GetMinimapPos(markers[i].pos);
                // Snapped to whole pixels like DrawSpriteOnMinimap
                float x = MathF.Round(minimapPos.x) - originX;
                float y = MathF.Round(minimapPos.y) - originY;
                Color color = markers[i].color;
                markerVertices[count++] = new Vertex(new Vector2f(x, y), color, new Vector2f(spriteRect.x1, spriteRect.y1));
                markerVertices[count++] = new Vertex(new Vector2f(x + spriteRect.w, y), color, new Vector2f(spriteRect.x1 + spriteRect.w, spriteRect.y1));
                markerVertices[count++] = new Vertex(new Vector2f(x + spriteRect.w, y + spriteRect.h), color, new Vector2f(spriteRect.x1 + spriteRect.w, spriteRect.y1 + spriteRect.h));
                markerVertices[count++] = new Vertex(new Vector2f(x, y + spriteRect.h), color, new Vector2f(spriteRect.x1, spriteRect.y1 + spriteRect.h));
            }
            if (count == 0) return;
            renderTexture.Draw(markerVertices, 0, (uint)count, PrimitiveType.Quads, new RenderStates(sprite.frames[0].texture));
        }

        // Drawn on the next DrawAddedPixels
        public void AddPixelOnMinimap(Point mapPos, Color color)
        {
            if (pixelVertexCount + 4 > pixelVertices.Length) Array.Resize(ref pixelVertices, pixelVertices.Length * 2);
            Point minimapPos = GetMinimapPos(mapPos);
            float x = MathF.Floor(minimapPos.x);
            float y = MathF.Floor(minimapPos.y);
            pixelVertices[pixelVertexCount++] = new Vertex(new Vector2f(x, y), color);
            pixelVertices[pixelVertexCount++] = new Vertex(new Vector2f(x + 1, y), color);
            pixelVertices[pixelVertexCount++] = new Vertex(new Vector2f(x + 1, y + 1), color);
            pixelVertices[pixelVertexCount++] = new Vertex(new Vector2f(x, y + 1), color);
        }

        public void DrawAddedPixels()
        {
            if (pixelVertexCount == 0) return;
            renderTexture.Draw(pixelVertices, 0, (uint)pixelVertexCount, PrimitiveType.Quads);
            pixelVertexCount = 0;
        }

        public void DrawDotOnMinimap(Point mapPos, float radius, Color color)
        {
            Point minimapPos = GetMinimapPos(mapPos);
            dotCircle.Radius = radius;
            dotCircle.Origin = new Vector2f(radius, radius);
            dotCircle.Position = new Vector2f(MathF.Round(minimapPos.x), MathF.Round(minimapPos.y));
            dotCircle.FillColor = color;
            dotCircle.OutlineThickness = 0;
            renderTexture.Draw(dotCircle);
        }

        public float mapPxPerMinimapPx => 1 / actualMinimapRatio;

        public Point GetMinimapPos(Point mapPos)
        {
            float x = startX + (mapPos.x * actualMinimapRatio);
            float y = startY + (mapPos.y * actualMinimapRatio);

            return new Point(x, y);
        }
    }
}
