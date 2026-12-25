using Shared;

namespace Royale2D
{
    // Moon pearl mode's pearl supply: pearls dropping from the sky every so often, starting about when the battle bus is done.
    // When and where they drop is all decided here
    public class MoonPearlSpawner
    {
        // Roughly when the battle bus auto-drops everyone
        const int FirstDropDelaySeconds = 30;
        const int DropIntervalSeconds = 30;
        // Each drop has one fewer pearl every DropsPerPearlDecrease drops, down to one pearl at a time so the last players have to fight over it
        readonly int firstDropPearls;
        const int DropsPerPearlDecrease = 2;
        public const int DroppedPearlSeconds = Inventory.MoonPearlModeMaxQuantity;
        const int RngSeedSalt = 0x9EA41;
        const int MinDropMinimapAlpha = 128;
        // The moon pearl item icon is 12px wide, which the circle plus its outline fill at full size
        const int LandingSpotOutlineThickness = 1;
        const int LandingSpotRadius = 6 - LandingSpotOutlineThickness;
        const float LandingSpotMinAlpha = 0.1f;
        const float LandingSpotMaxAlpha = 0.3f;
        const float LandingSpotGlowSpeed = 4;
        // Brighter than the fill so the ring still stands out
        const float LandingSpotOutlineAlphaScale = 2;
        static readonly SFML.Graphics.Color LandingSpotColor = new(255, 105, 180);

        readonly World world;
        readonly DropSpots dropSpots;
        // Rolled a drop ahead so the minimap can warn where they'll land
        public readonly List<GridCoords> nextDropCoords = [];
        // Every pearl rolled so far in drop order, including ones rolled further ahead for fortune tellers.
        // Rolling ahead doesn't change the spots, since the RNG is only used for these in this order
        readonly List<GridCoords> rolledCoords = [];
        int nextDropStartIndex;
        const int FortunePearls = 3;
        public int framesUntilDrop { get; private set; }
        public int dropIndex { get; private set; }

        public MoonPearlSpawner(World world)
        {
            this.world = world;
            firstDropPearls = world.match.settings.gameModeSettings.pearlDropRate switch
            {
                PearlDropRate.Low => 2,
                PearlDropRate.High => 6,
                _ => 4,
            };
            // Start energy past the pickup cap pushes the drops back, so the first one lands with the same time left on spawn pearls as usual
            int extraStartSeconds = Math.Max(0, world.match.settings.gameModeSettings.GetStartPearlSeconds() - Inventory.MoonPearlModeMaxQuantity);
            framesUntilDrop = (FirstDropDelaySeconds + extraStartSeconds) * 60;
            dropSpots = new DropSpots(world, RngSeedSalt);
            RollNextDropCoords();
        }

        public void Update()
        {
            framesUntilDrop--;
            if (framesUntilDrop > 0) return;

            framesUntilDrop = DropIntervalSeconds * 60;
            foreach (GridCoords mainCoords in nextDropCoords)
            {
                DropPearl(mainCoords);
            }
            dropIndex++;
            RollNextDropCoords();
        }

        int GetPearlsForDrop(int dropIndex)
        {
            return Math.Max(1, firstDropPearls - (dropIndex / DropsPerPearlDecrease));
        }

        void RollNextDropCoords()
        {
            nextDropStartIndex += nextDropCoords.Count;
            nextDropCoords.Clear();
            if (dropSpots.isEmpty) return;
            int pearls = GetPearlsForDrop(dropIndex);
            RollUpTo(nextDropStartIndex + pearls);
            for (int i = 0; i < pearls; i++)
            {
                nextDropCoords.Add(rolledCoords[nextDropStartIndex + i]);
            }
        }

        void RollUpTo(int count)
        {
            while (rolledCoords.Count < count)
            {
                // Scattered away from the pearls of the same drop and recent drops
                rolledCoords.Add(dropSpots.RollScattered(rolledCoords, firstDropPearls)!.Value);
            }
        }

        // Rolls the pearls after the already warned drop and returns the first one's index
        public int RevealFortunePearls()
        {
            int startIndex = nextDropStartIndex + nextDropCoords.Count;
            if (!dropSpots.isEmpty) RollUpTo(startIndex + FortunePearls);
            return startIndex;
        }

        // Blinks where the next pearls will land, for as long as the gap between drops before each one
        public bool AreNextDropsShown()
        {
            return framesUntilDrop <= DropIntervalSeconds * 60;
        }

        // 0 right after the last drop, 1 at the next one. For rendering only
        public float GetNextDropProgress()
        {
            int intervalFrames = DropIntervalSeconds * 60;
            return Math.Clamp(intervalFrames - framesUntilDrop, 0, intervalFrames) / (float)intervalFrames;
        }

        public void RenderMinimapIcons(Minimap minimap, bool big)
        {
            // Fortune pearls show as purple dots until their drop is the next one, which shows them as normal
            Character specChar = world.specCharacter;
            if (specChar.boughtFortune)
            {
                int start = Math.Max(specChar.fortunePearlStartIndex, nextDropStartIndex + nextDropCoords.Count);
                int end = Math.Min(specChar.fortunePearlStartIndex + FortunePearls, rolledCoords.Count);
                for (int i = start; i < end; i++)
                {
                    minimap.DrawDotOnMinimap(rolledCoords[i].ToNavMeshNodeFdPoint().ToFloatPoint(), big ? 3 : 2, Minimap.FortuneColor);
                }
            }

            if (!AreNextDropsShown() || (Game.frameCount / 30) % 2 != 0) return;

            // Like the dropped pearls' minimap fade but reversed: more opaque as the drop nears
            byte alpha = (byte)(MinDropMinimapAlpha + ((255 - MinDropMinimapAlpha) * GetNextDropProgress()));
            SFML.Graphics.Color color = new(255, 255, 255, alpha);

            string spriteName = big ? "map_moon_pearl_drop_big" : "map_moon_pearl_drop";
            foreach (GridCoords mainCoords in nextDropCoords)
            {
                minimap.DrawSpriteOnMinimap(spriteName, mainCoords.ToNavMeshNodeFdPoint().ToFloatPoint(), color);
            }
        }

        // Small glowing ground circle where each of the next pearls will land, like a medallion's spell radius, growing as the drop nears
        public void RenderLandingSpots(Drawer drawer, WorldSection renderedSection)
        {
            if (!AreNextDropsShown()) return;

            // Grows from nothing right after the last drop to the pearl's size as its drop nears
            float intervalFrames = DropIntervalSeconds * 60;
            float radius = LandingSpotRadius * Math.Clamp(1 - framesUntilDrop / intervalFrames, 0, 1);
            if (radius <= 0) return;

            float glow = 0.5f + 0.5f * MathF.Sin((float)Game.time * LandingSpotGlowSpeed);
            SFML.Graphics.Color color = LandingSpotColor;
            float alpha = LandingSpotMinAlpha + (LandingSpotMaxAlpha - LandingSpotMinAlpha) * glow;
            color.A = (byte)(alpha * 255);
            SFML.Graphics.Color outlineColor = new(255, 255, 255, (byte)(alpha * LandingSpotOutlineAlphaScale * 255));

            foreach (GridCoords mainCoords in nextDropCoords)
            {
                (WorldSection section, GridCoords sectionCoords) = GetSectionAndCoords(mainCoords);
                if (section != renderedSection) continue;
                Point pos = sectionCoords.ToNavMeshNodeFdPoint().ToFloatPoint();
                ZIndex zIndex = new ZIndex(section.baseLayerIndex, ZIndex.LayerOffsetGroundFx, int.MinValue, 0);
                drawer.DrawCircle(pos.x, pos.y, radius, true, color, LandingSpotOutlineThickness, outlineColor, zIndex: zIndex);
            }
        }

        public (WorldSection section, GridCoords sectionCoords) GetSectionAndCoords(GridCoords mainCoords)
        {
            return dropSpots.GetSectionAndCoords(mainCoords);
        }

        void DropPearl(GridCoords mainCoords)
        {
            (WorldSection section, GridCoords sectionCoords) = GetSectionAndCoords(mainCoords);
            // The center of the 2x2 landing spot
            FdPoint pos = sectionCoords.ToNavMeshNodeFdPoint();

            // Falls from the same height and draws above the map like a landing character, bouncing once
            var fieldItem = new FieldItem(section, pos, new InventoryItem(ItemType.moonPearl, DroppedPearlSeconds), FdPoint.Zero, launchUp: true);
            fieldItem.zComponent.z = ZComponent.FallThroughStartZ;
            fieldItem.zComponent.zVel = 0;
            fieldItem.zComponent.bounce = true;
            fieldItem.renderAirborneAbove = true;
        }
    }
}
