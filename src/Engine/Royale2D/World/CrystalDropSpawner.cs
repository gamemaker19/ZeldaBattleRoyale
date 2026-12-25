using Shared;

namespace Royale2D
{
    // One crystal drop from when its landing spot is announced until it bursts, so whatever tracks it (i.e. bots rushing it) keeps
    // the same target once it lands
    public class CrystalDropSite
    {
        public readonly WorldSection section;
        public readonly FdPoint pos;
        public readonly FdPoint mainSectionPos;
        public int framesUntilDrop;
        // Null until it drops
        public CrystalDrop? crystal;
        public int droppedFrame;

        public CrystalDropSite(WorldSection section, FdPoint pos, int framesUntilDrop)
        {
            this.section = section;
            this.pos = pos;
            mainSectionPos = section.GetMainSectionPos(pos);
            this.framesUntilDrop = framesUntilDrop;
        }

        public bool isIncoming => crystal == null;
        public bool isGone => crystal?.isDestroyed == true;
        // Where the crystal is now, which moves off the landing spot if a break is cut short
        public WorldSection currentSection => crystal?.section ?? section;
        public FdPoint currentPos => crystal?.pos ?? pos;
    }

    // Battle royale crystal drops, like supply drops: each crystal's landing spot shows on the minimap and the ground for a while
    // before it falls from the sky. One drops at a time, tapering off as the storm closes in and stopping for its last circle.
    // Exists in every battle royale match outside moon pearl mode, with no drops when the setting is off
    public class CrystalDropSpawner
    {
        // The first drop waits until the first storm circle has finished shrinking, i.e. the second one is announced
        const int FirstDropStormPhase = 2;
        const int RngSeedSalt = 0xC2757;
        // Scattered away from the last few crystals, which covers the ones still around unless they've sat unbroken for a long time
        const int ScatterLookbackCrystals = 3;
        // Storm circles not yet announced, at or below which crystals drop half as often, and none
        const int LateCirclesLeft = 3;
        const int FinalCirclesLeft = 1;
        const int MinIncomingMinimapAlpha = 128;
        // Same look as the moon pearl landing spots but a diamond, sized for the crystal
        const int LandingSpotOutlineThickness = 1;
        const int LandingSpotRadius = 7 - LandingSpotOutlineThickness;
        const float LandingSpotMinAlpha = 0.1f;
        const float LandingSpotMaxAlpha = 0.3f;
        const float LandingSpotGlowSpeed = 4;
        const float LandingSpotOutlineAlphaScale = 2;
        static readonly SFML.Graphics.Color LandingSpotColor = new(120, 200, 255);

        readonly World world;
        readonly DropSpots dropSpots;
        // Every landing spot rolled so far, in main section grid coords
        readonly List<GridCoords> rolledCoords = [];
        readonly Func<GridCoords, bool> isInNextSafeZoneFunc;
        StormCircle dropTimeStormCircle;
        // Announced and not yet burst, in announce order
        public readonly List<CrystalDropSite> sites = [];
        readonly int dropIntervalFrames;
        readonly int warningFrames;
        int framesUntilDrop;

        public CrystalDropSpawner(World world)
        {
            this.world = world;
            dropSpots = new DropSpots(world, RngSeedSalt);
            isInNextSafeZoneFunc = IsInNextSafeZone;
            dropTimeStormCircle = world.storm.nextStormCircle;
            CrystalDropRate rate = world.match.settings.gameModeSettings.crystalDropRate;
            // One at a time, each at least the warning so only one is ever incoming
            int intervalSeconds = rate switch
            {
                CrystalDropRate.Low => 180,
                CrystalDropRate.High => 45,
                _ => 90,
            };
            dropIntervalFrames = intervalSeconds * 60;
            int warningSeconds = rate switch
            {
                CrystalDropRate.Low => PlaytestFlags.CrystalDropWarningSecondsLow,
                CrystalDropRate.High => PlaytestFlags.CrystalDropWarningSecondsHigh,
                _ => PlaytestFlags.CrystalDropWarningSecondsNormal,
            };
            warningFrames = warningSeconds * 60;
            framesUntilDrop = rate == CrystalDropRate.Off ? int.MaxValue : 0;

            if (Debug.main?.debugCrystal == true && world.mainCharacter is Character mainChar)
            {
                AddSite(mainChar.section, mainChar.pos, warningFrames);
            }
        }

        // Also for debugging and test scenarios
        public CrystalDropSite AddSite(WorldSection section, FdPoint pos, int framesUntilDrop)
        {
            var site = new CrystalDropSite(section, pos, framesUntilDrop);
            sites.Add(site);
            return site;
        }

        public void Update()
        {
            foreach (CrystalDropSite site in sites)
            {
                if (!site.isIncoming) continue;
                site.framesUntilDrop--;
                if (site.framesUntilDrop > 0) continue;
                site.crystal = new CrystalDrop(site.section, site.pos);
                site.droppedFrame = world.frameNum;
                world.hud.SetAlert1("A Crystal dropped.");
                Game.PlaySound("crystal");
            }
            sites.RemoveAll(static site => site.isGone);

            Storm storm = world.storm;
            // A later start circle puts the phase past the first drop's while everyone is still on the bus
            if (storm.isBattleBusPhase || storm.stormPhase < FirstDropStormPhase) return;
            framesUntilDrop--;
            if (framesUntilDrop > 0) return;

            int circlesLeft = storm.stormSchedule.Count - storm.stormPhase;
            bool willAnnounce = !dropSpots.isEmpty && !storm.isStormDone && circlesLeft > FinalCirclesLeft;
            // Held back a frame at a time until neither its alerts would show at the same time as the twilight's
            if (willAnnounce && (storm.IsMoveWarningNear(0, HUD.DefaultAlertFrames) || storm.IsMoveWarningNear(warningFrames, HUD.DefaultAlertFrames)))
            {
                framesUntilDrop = 1;
                return;
            }

            framesUntilDrop = circlesLeft <= LateCirclesLeft ? dropIntervalFrames * 2 : dropIntervalFrames;
            if (!willAnnounce) return;
            dropTimeStormCircle = storm.GetNextStormCircleIn(warningFrames);
            FdPoint circleCenter = dropTimeStormCircle.center;
            // A couple tiles over the radius covers rounding the center and spots to the tile grid
            int searchRadiusTiles = dropTimeStormCircle.radius.intVal / 8 + 2;
            GridCoords mainCoords = dropSpots.RollLoosened(rolledCoords, ScatterLookbackCrystals, isInNextSafeZoneFunc,
                new GridCoords(circleCenter.y.intVal / 8, circleCenter.x.intVal / 8), searchRadiusTiles);
            rolledCoords.Add(mainCoords);
            (WorldSection section, GridCoords sectionCoords) = dropSpots.GetSectionAndCoords(mainCoords);
            // The center of the 2x2 landing spot
            AddSite(section, sectionCoords.ToNavMeshNodeFdPoint(), warningFrames);
            world.hud.SetAlert1("A Crystal is dropping soon.");
            Game.PlaySound("crystal alert");
        }

        // Checked against the circle the storm is closing in on when it drops, since late circles can start a new shrink before then
        bool IsInNextSafeZone(GridCoords mainCoords)
        {
            (WorldSection section, GridCoords sectionCoords) = dropSpots.GetSectionAndCoords(mainCoords);
            FdPoint pos = sectionCoords.ToNavMeshNodeFdPoint();
            return !world.storm.IsPosInStorm(pos, section) && !world.storm.IsPosOutsideCircle(pos, section, dropTimeStormCircle);
        }

        // 0 when its landing spot first shows, 1 when it drops. For rendering only
        float GetProgress(CrystalDropSite site)
        {
            return Math.Clamp(warningFrames - site.framesUntilDrop, 0, warningFrames) / (float)warningFrames;
        }

        // Incoming crystals blink as a question mark, getting more opaque as they near. Dropped ones blink as a crystal until they burst into loot
        public void RenderMinimapIcons(Minimap minimap, bool big)
        {
            if ((Game.frameCount / 30) % 2 != 0) return;

            string crystalSpriteName = big ? "map_crystal_big" : "map_crystal";
            string dropSpriteName = big ? "map_crystal_drop_big" : "map_crystal_drop";
            foreach (CrystalDropSite site in sites)
            {
                if (site.crystal is CrystalDrop crystal)
                {
                    if (crystal.isDestroyed) continue;
                    minimap.DrawSpriteOnMinimap(crystalSpriteName, crystal.section.GetMainSectionPos(crystal.pos).ToFloatPoint(), SFML.Graphics.Color.White);
                    continue;
                }
                byte alpha = (byte)(MinIncomingMinimapAlpha + ((255 - MinIncomingMinimapAlpha) * GetProgress(site)));
                minimap.DrawSpriteOnMinimap(dropSpriteName, site.mainSectionPos.ToFloatPoint(), new SFML.Graphics.Color(255, 255, 255, alpha));
            }
        }

        // Small glowing ground diamond where each incoming crystal will land, growing as its drop nears
        public void RenderLandingSpots(Drawer drawer, WorldSection renderedSection)
        {
            float glow = 0.5f + 0.5f * MathF.Sin((float)Game.time * LandingSpotGlowSpeed);
            float alpha = LandingSpotMinAlpha + (LandingSpotMaxAlpha - LandingSpotMinAlpha) * glow;
            SFML.Graphics.Color color = LandingSpotColor;
            color.A = (byte)(alpha * 255);
            SFML.Graphics.Color outlineColor = new(255, 255, 255, (byte)(alpha * LandingSpotOutlineAlphaScale * 255));

            foreach (CrystalDropSite site in sites)
            {
                if (!site.isIncoming || site.section != renderedSection) continue;
                float radius = LandingSpotRadius * GetProgress(site);
                if (radius <= 0) continue;
                Point pos = site.pos.ToFloatPoint();
                ZIndex zIndex = new ZIndex(site.section.baseLayerIndex, ZIndex.LayerOffsetGroundFx, int.MinValue, 0);
                drawer.DrawCircle(pos.x, pos.y, radius, true, color, LandingSpotOutlineThickness, outlineColor, pointCount: 4, zIndex: zIndex);
            }
        }
    }
}
