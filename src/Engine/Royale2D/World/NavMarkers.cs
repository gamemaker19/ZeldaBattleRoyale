using System.Text;
using Color = SFML.Graphics.Color;

namespace Royale2D
{
    // Arrows on the screen edge pointing from the viewer toward off screen objectives, with their distance: the closest pearl or upcoming drop
    // in moon pearl mode, otherwise the player's own map markers (not allies', which would be too noisy), plus the nearest chest or field item for compass holders
    // and teammates who recently called for a regroup or help
    public class NavMarkers
    {
        const int CallerMarkerFrames = 15 * 60;
        static readonly Color RegroupColor = new(144, 238, 144);
        static readonly Color HelpColor = new(255, 160, 64);
        // Roughly a character's height
        const float PixelsPerMeter = 16;
        // Objectives this close to the screen's edge still count as on screen
        const float OnScreenSlack = 4;
        const float ArrowLength = 5;
        const float ArrowHalfWidth = 4;
        const float TextGap = 2;
        const FontType TextFont = FontType.Small;
        // Opacity of a fully drained pearl's marker
        const float MinAlpha = 0.6f;

        readonly World world;
        // One per arrow drawn in a frame, since the drawer holds on to the list until it flushes. Grows to the most arrows drawn in a frame
        readonly List<List<Point>> trianglePointLists = [];
        int trianglePointListIndex;
        WorldSection? closestSection;
        Point closestPos;
        float closestDistance;
        Color closestColor;
        readonly StringBuilder distanceSb = new();

        public NavMarkers(World world)
        {
            this.world = world;
        }

        public void Render(Drawer drawer, Character character)
        {
            if (world.freeLookEnabled || world.gameMode.IsOver()) return;
            if (!character.IsAlive() || character.IsRespawning() || !character.battleBusData.dropped || character.section != world.camera.section) return;

            trianglePointListIndex = 0;
            if (world.IsMoonPearlMode())
            {
                RenderMoonPearlMarkers(drawer, character);
            }
            else if (character == world.mainCharacter)
            {
                RenderMapMarkers(drawer, character);
            }

            CompassTracker compassTracker = world.compassTracker;
            if (CompassTracker.ShowsNav(character, false) && compassTracker.TryGetNearestChest(character, out WorldSection chestSection, out FdPoint chestPos))
            {
                RenderMarker(drawer, character, chestSection, chestPos.ToFloatPoint(), compassTracker.GetChestColor());
            }
            if (CompassTracker.ShowsNav(character, true) && compassTracker.GetNearestFieldItem(character) is FieldItem loot)
            {
                RenderMarker(drawer, character, loot.section, loot.pos.ToFloatPoint(), compassTracker.GetFieldItemColor());
            }

            RenderCallerMarkers(drawer, character);
        }

        void RenderCallerMarkers(Drawer drawer, Character character)
        {
            if (!world.match.settings.isTeams || !world.match.ShowsVoiceCommands()) return;
            foreach (Character teammate in world.characters)
            {
                if (teammate == character || teammate.player.muted || !teammate.IsAlliedWith(character) || !teammate.IsAlive() || teammate.IsRespawning() || !teammate.battleBusData.dropped) continue;
                if (teammate.lastVoiceCommandFrame is not int frame || world.frameNum - frame >= CallerMarkerFrames) continue;
                Color? color = teammate.lastVoiceCommand?.type switch
                {
                    VoiceCommandType.Regroup => RegroupColor,
                    VoiceCommandType.Help => HelpColor,
                    _ => null,
                };
                if (color is Color c) RenderMarker(drawer, character, teammate.section, teammate.pos.ToFloatPoint(), c);
            }
        }

        void RenderMapMarkers(Drawer drawer, Character character)
        {
            IReadOnlyList<MapMarker> markers = world.mapMarkers.allMarkers;
            for (int i = 0; i < markers.Count; i++)
            {
                if (!world.mapMarkers.IsOwn(markers[i])) continue;
                RenderMarker(drawer, character, world.mainSection, markers[i].pos, world.mapMarkers.GetColor(markers[i]));
            }
        }

        void RenderMoonPearlMarkers(Drawer drawer, Character character)
        {
            closestSection = null;
            Point charOverworldPos = character.GetOverworldPos().ToFloatPoint();
            foreach (FieldItem fieldItem in world.moonPearlTracker.fieldItems)
            {
                if (fieldItem.isDestroyed) continue;
                Point overworldPos = fieldItem.section.GetMainSectionPos(fieldItem.pos).ToFloatPoint();
                float strength = Math.Clamp(fieldItem.inventoryItem.quantity, 0, Inventory.MoonPearlModeMaxQuantity) / (float)Inventory.MoonPearlModeMaxQuantity;
                InsertIfClosest(fieldItem.section, fieldItem.pos.ToFloatPoint(), overworldPos.DistanceTo(charOverworldPos), GetColor(strength));
            }

            // Upcoming drops, once they're shown on the minimap and the ground
            if (world.moonPearlSpawner is MoonPearlSpawner spawner && spawner.AreNextDropsShown())
            {
                // Always opaque: by the time a player treks there it has likely dropped, so how soon isn't worth showing.
                // Ground pearls do fade, since a weak one could run out before they reach it
                Color dropColor = Color.White;
                foreach (GridCoords mainCoords in spawner.nextDropCoords)
                {
                    Point overworldPos = mainCoords.ToNavMeshNodeFdPoint().ToFloatPoint();
                    (WorldSection section, GridCoords sectionCoords) = spawner.GetSectionAndCoords(mainCoords);
                    InsertIfClosest(section, sectionCoords.ToNavMeshNodeFdPoint().ToFloatPoint(), overworldPos.DistanceTo(charOverworldPos), dropColor);
                }
            }

            if (closestSection != null)
            {
                RenderMarker(drawer, character, closestSection, closestPos, closestColor);
            }
        }

        static Color GetColor(float opacity)
        {
            return new Color(255, 255, 255, (byte)(255 * (MinAlpha + (1 - MinAlpha) * opacity)));
        }

        void InsertIfClosest(WorldSection section, Point pos, float distance, Color color)
        {
            if (closestSection != null && distance >= closestDistance) return;
            closestSection = section;
            closestPos = pos;
            closestDistance = distance;
            closestColor = color;
        }

        void RenderMarker(Drawer drawer, Character character, WorldSection targetSection, Point targetPos, Color color)
        {
            Camera camera = world.camera;
            Point charRenderPos = character.GetRenderFloatPos();
            Point charScreenPos = camera.WorldToScreen(charRenderPos);
            // The world's part of the screen, since a target under the side bars isn't visible, and markers stay over the world
            Rect worldRect = camera.GetScreenRect();

            // In world pixels, so the distance shown doesn't depend on zoom
            Point delta;
            // Where the target shows in the viewer's section, if it does. Something in a section entered from here maps onto its building
            Point? targetPosInView;
            if (targetSection == character.section)
            {
                delta = new Point(targetPos.x - charRenderPos.x, targetPos.y - charRenderPos.y);
                targetPosInView = targetPos;
            }
            else
            {
                // Different sections share no coordinates, so point the overworld way
                FdPoint targetOverworldPos = targetSection.GetMainSectionPos(targetPos.ToFdPoint());
                Point charOverworldPos = character.GetOverworldPos().ToFloatPoint();
                delta = new Point(targetOverworldPos.x.floatVal - charOverworldPos.x, targetOverworldPos.y.floatVal - charOverworldPos.y);
                Point posInView = StormCenterPathing.GetMainSectionPosInSection(targetOverworldPos, character.section).ToFloatPoint();
                bool isInView = posInView.x >= 0 && posInView.y >= 0 && posInView.x < character.section.pixelWidth && posInView.y < character.section.pixelHeight;
                targetPosInView = isInView ? posInView : null;
            }

            if (targetPosInView is Point viewPos)
            {
                Point targetScreenPos = camera.WorldToScreen(viewPos);
                if (targetScreenPos.x >= worldRect.x1 - OnScreenSlack && targetScreenPos.x <= worldRect.x2 + OnScreenSlack
                    && targetScreenPos.y >= worldRect.y1 - OnScreenSlack && targetScreenPos.y <= worldRect.y2 + OnScreenSlack)
                {
                    return;
                }
            }

            float length = MathF.Sqrt(delta.x * delta.x + delta.y * delta.y);
            if (length < 0.01f) return;
            Point dir = new Point(delta.x / length, delta.y / length);

            Point tip = GetScreenEdgePos(charScreenPos, dir, worldRect);
            RenderArrow(drawer, tip, dir, color);
            RenderDistance(drawer, tip, dir, length, color, worldRect);
        }

        // Where a ray from the viewer toward the objective leaves the screen
        static Point GetScreenEdgePos(Point origin, Point dir, Rect bounds)
        {
            float x1 = bounds.x1;
            float y1 = bounds.y1;
            float x2 = bounds.x2 - 1;
            float y2 = bounds.y2 - 1;
            Point o = new Point(Math.Clamp(origin.x, x1, x2), Math.Clamp(origin.y, y1, y2));

            float t = float.MaxValue;
            if (dir.x > 0) t = MathF.Min(t, (x2 - o.x) / dir.x);
            else if (dir.x < 0) t = MathF.Min(t, (x1 - o.x) / dir.x);
            if (dir.y > 0) t = MathF.Min(t, (y2 - o.y) / dir.y);
            else if (dir.y < 0) t = MathF.Min(t, (y1 - o.y) / dir.y);
            return new Point(MathF.Round(Math.Clamp(o.x + dir.x * t, x1, x2)), MathF.Round(Math.Clamp(o.y + dir.y * t, y1, y2)));
        }

        void RenderArrow(Drawer drawer, Point tip, Point dir, Color color)
        {
            Point perp = new Point(-dir.y, dir.x);
            Point baseCenter = new Point(tip.x - dir.x * ArrowLength, tip.y - dir.y * ArrowLength);

            if (trianglePointListIndex == trianglePointLists.Count) trianglePointLists.Add([default, default, default]);
            List<Point> points = trianglePointLists[trianglePointListIndex++];
            points[0] = tip;
            points[1] = new Point(baseCenter.x + perp.x * ArrowHalfWidth, baseCenter.y + perp.y * ArrowHalfWidth);
            points[2] = new Point(baseCenter.x - perp.x * ArrowHalfWidth, baseCenter.y - perp.y * ArrowHalfWidth);
            drawer.DrawPolygon(points, color, fill: true);
        }

        // Just inside the arrow's base, kept fully on screen
        void RenderDistance(Drawer drawer, Point tip, Point dir, float distancePixels, Color color, Rect bounds)
        {
            distanceSb.Clear().Append((int)MathF.Round(distancePixels / PixelsPerMeter)).Append('m');
            BitmapFont font = BitmapFont.FromFontType(TextFont);
            float halfW = font.GetTextWidth(distanceSb) / 2f;
            float halfH = font.charHeight / 2f;

            float inset = ArrowLength + TextGap + MathF.Abs(dir.x) * halfW + MathF.Abs(dir.y) * halfH;
            float x = Math.Clamp(tip.x - dir.x * inset, bounds.x1 + halfW, bounds.x2 - halfW);
            float y = Math.Clamp(tip.y - dir.y * inset, bounds.y1 + halfH, bounds.y2 - halfH);
            drawer.DrawText(distanceSb, MathF.Round(x), MathF.Round(y), AlignX.Center, AlignY.Middle, TextFont, color: color);
        }
    }
}
