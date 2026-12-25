using SFML.Graphics;
using SFML.System;
using Shared;
using System.Diagnostics.CodeAnalysis;
using System.Text;
using Color = SFML.Graphics.Color;

namespace Royale2D
{
    // currentStormCenter/currentStormRadius (and nextStormCenter/nextStormRadius) are read from
    // ThreadedBotWorkScheduler's worker thread via AI pathfinding callbacks (e.g. IsMainSectionPosInStorm,
    // IsMainSectionPosInRiskZoneNotStorm) while Storm.Update()/SetNextStorm() write them on the main thread every
    // frame. FdPoint/Fd are multi-field structs, so reading the center/radius fields separately while they're being
    // written is a genuine torn-read risk (e.g. observing an x from before the update paired with a y from after).
    // StormCircle bundles a center+radius pair into one immutable reference; publishing a new instance is a single
    // atomic pointer write, so a concurrent read always sees a fully consistent pair, never a torn mix of old/new.
    public sealed record StormCircle(FdPoint center, Fd radius);

    public class Storm
    {
        const string renderTextureName = "world_storm";
        readonly StormConfig config;
        // Each phase's target radius: the preset's radius if set, else half the one before (starting from the circle covering the map), and 0 for the last
        readonly Fd[] radiusByPhase;

        // No shrinks: the storm covers the whole map from the start (see the constructor)
        static readonly StormConfig MoonPearlConfig = new() { name = "MoonPearl" };

        // The storm is drawn into a buffer only as big as the view, moved to the camera each frame. The margin covers the camera's fractional position
        const int StormBufferMargin = 2;
        const int ClassicStormBufferW = Game.ClassicScreenW + StormBufferMargin;
        const int ClassicStormBufferH = Game.ScreenH + StormBufferMargin;

        // The drawn ellipse is a polygon slightly inside the true one, so a rect only counts as fully inside or outside the storm with some margin
        const float InsideNormalizedDistSq = 0.998f;
        const float OutsideNormalizedDistSq = 1.002f;

        static readonly RenderStates stormBlendStates = new RenderStates(new BlendMode(BlendMode.Factor.One, BlendMode.Factor.One, BlendMode.Equation.Subtract));

        enum StormCoverage
        {
            None,
            Partial,
            Full
        }

        // Every future safe zone, precomputed at match start so they can be revealed ahead of time (e.g. fortune tellers).
        // Index 0 is the first shrink's target circle, one per phase
        public List<StormCircle> stormSchedule = [];
        const int StormScheduleSeedSalt = 0x570A4;

        public int stormPhase;
        // Set once the storm has shrunk to its last circle, after which it stays put
        public bool isStormDone;
        public bool isStormWait = true;
        public bool isBattleBusPhase = true;
        public bool isFastStormTimer;

        public FdPoint currentStormCenter;
        public Fd currentStormRadius;
        public StormCircle currentStormCircle;

        public FdPoint nextStormCenter;
        public Fd nextStormRadius;
        public StormCircle nextStormCircle;
        public FdPoint nextCenterDir;
        // The circle covering the whole map that the storm starts as
        readonly StormCircle startCircle;

        public Fd centerMoveRatePxPerFrame;
        public Fd stormShrinkRatePxPerFrame;

        FdPoint stormShrinkStartCenter;
        Fd stormShrinkStartRadius;
        // The current (or upcoming) shrink's duration, set from shrinkSecondsByCircle when its wait starts
        int stormShrinkTimeInFrames;

        public int stormTimeInFrames = 30 * 60;
        // debugStorm starts on this phase's circle (1-based), small and with late timings
        const int DebugStormStartPhase = 5;
        const int DebugStormStartDelaySeconds = 5;
        public World world;
        int lastParticleSpawnFrame = -1;
        private readonly RectangleShape stormRect = new();
        private readonly EllipseDrawable stormEllipse = new(1000);

        public float currentStormRadiusFloat => currentStormRadius.floatVal;    // Remember, floats are for rendering only!
        public int stormTimeInSeconds => stormTimeInFrames / 60;
        public bool isShrinking => !isBattleBusPhase && !isStormWait;
        public bool hasSafeZone => currentStormCircle.radius > 0;
        // Moon pearl mode's storm covers the whole map, so there's no getting out of it. Nothing treats anywhere as in the storm (bots, the
        // magic mirror, NPCs, etc.) except the storm's own effects: bunnifying, draining moon pearls and its particles, via IsPosUnderStormEffect
        readonly bool isUnavoidable;
        // A match starting on a later circle already has a real circle during the battle bus phase, which landed characters can walk out of
        public bool startsOnLaterCircle { get; private set; }
        public bool hasPathingTargetStormCenter => !isUnavoidable && (Debug.main?.mockStormCenterPos != null || !isBattleBusPhase || startsOnLaterCircle);
        // The storm still applies everywhere, it just isn't drawn
        public bool isHidden => world.IsMoonPearlMode() && world.map.mapModel.hideStormInMoonPearlMode;

        public Storm(World world)
        {
            this.world = world;
            isUnavoidable = world.IsMoonPearlMode();
            config = world.IsMoonPearlMode() ? MoonPearlConfig : world.map.mapModel.GetStormConfig(world.match.settings.gameModeSettings.stormConfigName);
            stormShrinkTimeInFrames = GetSecondsByCircle(config.shrinkSecondsByCircle, 0) * 60;

            int pixelWidth = world.mainSection.pixelWidth;
            int pixelHeight = world.mainSection.pixelHeight;

            // Half the diagonal is at most ~0.707 * the longer side, so this always covers the whole map
            currentStormRadius = Math.Max(pixelWidth, pixelHeight) * Fd.New(0, 75);
            if (world.IsMoonPearlMode()) currentStormRadius = 0;
            currentStormCenter = new FdPoint(pixelWidth / 2, pixelHeight / 2);
            PublishCurrentStormCircle();
            startCircle = currentStormCircle;
            radiusByPhase = GetRadiusByPhase(startCircle.radius, config.shrinkSecondsByCircle.Length, config.GetRadiusPercentByCircle(world.map.mapModel.stormConfigs));

            nextStormRadius = currentStormRadius;
            nextStormCenter = currentStormCenter;
            PublishNextStormCircle();
            stormShrinkStartCenter = currentStormCenter;
            stormShrinkStartRadius = currentStormRadius;

            world.textureManager.AddRenderTexture(renderTextureName, ClassicStormBufferW, ClassicStormBufferH);

            // Starts the storm around the quick start spot as if its first phases already happened, shortly after the match starts
            bool isDebugStorm = Debug.main != null && Debug.main.debugStorm == true && radiusByPhase.Length > 0;
            if (isDebugStorm)
            {
                int debugStartPhase = Math.Min(DebugStormStartPhase, radiusByPhase.Length);
                currentStormCenter = Debug.main!.quickStartPos.ToFdPoint();
                currentStormRadius = radiusByPhase[debugStartPhase - 1];
                PublishCurrentStormCircle();
                nextStormCenter = currentStormCenter;
                nextStormRadius = currentStormRadius;
                PublishNextStormCircle();
                stormShrinkStartCenter = currentStormCenter;
                stormShrinkStartRadius = currentStormRadius;
                stormTimeInFrames = DebugStormStartDelaySeconds * 60;
                stormPhase = debugStartPhase;
            }

            BuildStormSchedule();

            // Training jumps to it once the main character lands instead, since its circles close in on the landing spot
            if (!isDebugStorm && world.training == null && !world.IsGladiator())
            {
                StartOnCircle(GetStartCircle());
            }
        }

        // The setting capped at this preset's circle count. 1 when there are none (moon pearl mode)
        public int GetStartCircle()
        {
            return Math.Max(GameModeSettings.MinStormStartCircle, Math.Min(world.match.settings.gameModeSettings.stormStartCircle, stormSchedule.Count));
        }

        // Sits on the circle before the given one (1-based) until the battle bus phase ends, which starts that circle's wait. Same order as JumpToCircle
        void StartOnCircle(int phase)
        {
            if (phase <= 1) return;
            startsOnLaterCircle = true;
            StormCircle circle = stormSchedule[phase - 2];
            currentStormCenter = circle.center;
            currentStormRadius = circle.radius;
            PublishCurrentStormCircle();
            nextStormCenter = currentStormCenter;
            nextStormRadius = currentStormRadius;
            PublishNextStormCircle();
            stormShrinkStartCenter = currentStormCenter;
            stormShrinkStartRadius = currentStormRadius;
            stormPhase = phase - 1;
        }

        // Only depends on static map data (drop tiles, nav mesh) and its own seeded RNG, so every client builds the same schedule
        void BuildStormSchedule()
        {
            NetcodeSafeRng rng = new NetcodeSafeRng(world.match.settings.rngSeed ^ StormScheduleSeedSalt);
            List<GridCoords> candidates = [];
            FdPoint center = currentStormCenter;
            Fd radius = currentStormRadius;
            foreach (Fd nextRadius in radiusByPhase)
            {
                // A circle at least as big as the current one is already covered, i.e. debugStorm starting partway through
                if (nextRadius >= radius)
                {
                    stormSchedule.Add(new StormCircle(center, radius));
                    continue;
                }

                // Gladiator arenas always close in on their center. Elsewhere it shrinks in place if there's nowhere valid to move to
                if (world.IsGladiator() || !TryGetRandStormCenter(rng, center, radius, nextRadius, candidates, out FdPoint nextCenter))
                {
                    nextCenter = center;
                }
                stormSchedule.Add(new StormCircle(nextCenter, nextRadius));
                center = nextCenter;
                radius = nextRadius;
            }
        }

        static Fd[] GetRadiusByPhase(Fd startRadius, int phaseCount, int?[]? radiusPercentByCircle)
        {
            Fd[] radii = new Fd[phaseCount];
            Fd radius = startRadius;
            for (int i = 0; i < phaseCount; i++)
            {
                if (radiusPercentByCircle != null && i < radiusPercentByCircle.Length && radiusPercentByCircle[i] is int percent) radius = startRadius * percent / 100;
                else if (i == phaseCount - 1) radius = 0;
                else radius /= 2;
                radii[i] = radius;
            }
            return radii;
        }

        // Training and test scenarios only: every circle closes in on center instead. Call before the first shrink's wait starts
        public void CenterScheduleOn(FdPoint center)
        {
            for (int i = 0; i < stormSchedule.Count; i++)
            {
                stormSchedule[i] = new StormCircle(center, stormSchedule[i].radius);
            }
        }

        // Training and test scenarios only: waits on the given circle (1-based) from the start of its wait, as if every earlier one had already closed in
        public void JumpToCircle(int phase)
        {
            if (isBattleBusPhase || stormSchedule.Count == 0) return;
            phase = Math.Clamp(phase, 1, stormSchedule.Count);

            // SetNextStorm moves the next circle into the current one, then moves on to the circle after it
            StormCircle circle = phase == 1 ? startCircle : stormSchedule[phase - 2];
            nextStormCenter = circle.center;
            nextStormRadius = circle.radius;
            PublishNextStormCircle();
            stormPhase = phase - 1;
            isStormWait = true;
            isStormDone = false;
            SetNextStorm();
        }

        // phase is 1-based: the circle the storm shrinks to during that phase
        public StormCircle? GetScheduledStormCircle(int phase)
        {
            int index = phase - 1;
            return index >= 0 && index < stormSchedule.Count ? stormSchedule[index] : null;
        }

        // Call after fully updating currentStormCenter/currentStormRadius (or nextStormCenter/nextStormRadius) as a
        // pair, so currentStormCircle/nextStormCircle always publish a consistent snapshot - see the comment on
        // StormCircle above for why this matters.
        [MemberNotNull(nameof(currentStormCircle))]
        void PublishCurrentStormCircle()
        {
            currentStormCircle = new StormCircle(currentStormCenter, currentStormRadius);
        }

        [MemberNotNull(nameof(nextStormCircle))]
        void PublishNextStormCircle()
        {
            nextStormCircle = new StormCircle(nextStormCenter, nextStormRadius);
        }

        public void Update()
        {
            int incRateInFrames = isFastStormTimer ? 100 : world.training?.stormSpeed == TrainingStormSpeed.Fast ? TrainingMode.FastStormSpeed : 1;
            if (isBattleBusPhase)
            {
                // Waits for the main character to land instead, see TrainingMode.OnMainCharacterLanded
                if (world.training != null) return;

                stormTimeInFrames -= incRateInFrames;
                if (stormTimeInFrames <= 0)
                {
                    EndBattleBusPhase();
                }
            }
            else
            {
                if (isStormDone)
                {
                    return;
                }

                stormTimeInFrames -= incRateInFrames;
                if (!isStormWait)
                {
                    int elapsedFrames = stormShrinkTimeInFrames - stormTimeInFrames;
                    if (elapsedFrames > stormShrinkTimeInFrames)
                    {
                        elapsedFrames = stormShrinkTimeInFrames;
                    }

                    currentStormCenter = InterpolateStormCenter(elapsedFrames);
                    currentStormRadius = InterpolateFd(stormShrinkStartRadius, nextStormRadius, elapsedFrames, stormShrinkTimeInFrames);
                    PublishCurrentStormCircle();
                }

                if (stormTimeInFrames <= 0)
                {
                    isStormWait = !isStormWait;
                    SetNextStorm();
                }
            }
        }

        // Indoor areas can result in a distorted, elliptical visual representation of the storm due to its coordinate system being "stretched" with respect to the main map section
        public (Fd x, Fd y, Fd xRadius, Fd yRadius) GetIndoorStormEllipse(WorldSection renderSection, GridRect indoorMappingToMainGridRect)
        {
            IntRect indoorMappingRect = indoorMappingToMainGridRect.GetIntRect();

            Fd r = currentStormRadius;
            Fd cx = currentStormCenter.x;
            Fd cy = currentStormCenter.y;
            Fd rx = indoorMappingRect.x1;
            Fd ry = indoorMappingRect.y1;
            Fd rw = indoorMappingRect.w;
            Fd rh = indoorMappingRect.h;
            Fd r2w = renderSection.pixelWidth;
            Fd r2h = renderSection.pixelHeight;

            Fd retCx = ((cx - rx) * r2w) / rw;
            Fd retCy = ((cy - ry) * r2h) / rh;

            Fd retXRadius = (r * r2w) / rw;
            Fd retYRadius = (r * r2h) / rh;

            return (retCx, retCy, retXRadius, retYRadius);
        }

        public void Render(Drawer drawer, WorldSection renderSection, SFML.Graphics.View view)
        {
            if (isHidden) return;

            Point getTopLeftCamPos = new Point(view.Center.X - view.Size.X / 2, view.Center.Y - view.Size.Y / 2);

            Point stormCenterToDraw = currentStormCenter.ToFloatPoint();
            float stormXRadiusToDraw = currentStormRadiusFloat;
            float stormYRadiusToDraw = currentStormRadiusFloat;

            if (renderSection.mainSectionChildPos != null)
            {
                stormCenterToDraw.x -= renderSection.mainSectionChildPos.Value.j * 8;
                stormCenterToDraw.y -= renderSection.mainSectionChildPos.Value.i * 8;
            }
            else if (renderSection.indoorMappingToMain != null)
            {
                (Fd cx, Fd cy, Fd xRadius, Fd yRadius) = GetIndoorStormEllipse(renderSection, renderSection.indoorMappingToMain.Value);
                stormCenterToDraw = new Point(cx.floatVal, cy.floatVal);
                stormXRadiusToDraw = xRadius.floatVal;
                stormYRadiusToDraw = yRadius.floatVal;
            }


            float x = MathF.Floor(getTopLeftCamPos.x);
            float y = MathF.Floor(getTopLeftCamPos.y);
            int viewW = (int)MathF.Ceiling(view.Size.X);
            int viewH = (int)MathF.Ceiling(view.Size.Y);
            int bufferW = viewW + StormBufferMargin;
            int bufferH = viewH + StormBufferMargin;

            // At most once per world frame: particles only update and expire as the world steps, so spawning while it's paused or waiting on players piles them up.
            // A bigger view spawns proportionally more, so the storm looks as dense as at classic size
            if (world.frameNum != lastParticleSpawnFrame)
            {
                lastParticleSpawnFrame = world.frameNum;
                int spawnCount = Math.Max(1, (int)MathF.Round((float)viewW * viewH / (Game.ClassicScreenW * Game.ScreenH)));
                for (int i = 0; i < spawnCount; i++)
                {
                    FdPoint randScreenPos = new FdPoint(Helpers.RandomRange((int)x, (int)x + viewW), Helpers.RandomRange((int)y, (int)y + viewH));
                    if (IsPosUnderStormEffect(randScreenPos, renderSection))
                    {
                        TwilightParticle.Spawn(renderSection, randScreenPos);
                    }
                }
            }

            // Covers the whole view, not just the section, since a section smaller than the view has its background tile filling the rest
            StormCoverage coverage = GetStormCoverage(x, y, x + bufferW, y + bufferH, stormCenterToDraw, stormXRadiusToDraw, stormYRadiusToDraw);
            if (coverage == StormCoverage.None)
            {
                return;
            }

            if (coverage == StormCoverage.Full)
            {
                drawer.DrawRect(x, y, x + bufferW, y + bufferH, true, Colors.StormColor, 0, zIndex: ZIndex.UIGlobal);
                return;
            }

            Game.StartEarlyGpuDraws();
            RenderTexture circleBuffer = world.textureManager.EnsureRenderTextureSize(renderTextureName, (uint)bufferW, (uint)bufferH);
            circleBuffer.Clear(Color.Transparent);

            stormRect.Size = new Vector2f(bufferW, bufferH);
            stormRect.Position = new Vector2f(0, 0);
            stormRect.FillColor = Colors.StormColor;
            stormRect.OutlineColor = Color.White;
            stormRect.OutlineThickness = 0;
            circleBuffer.Draw(stormRect, stormBlendStates);

            stormEllipse.Set(stormCenterToDraw.x - x, stormCenterToDraw.y - y, stormXRadiusToDraw, stormYRadiusToDraw, Colors.StormColor);
            circleBuffer.Draw(stormEllipse, stormBlendStates);

            circleBuffer.Display();
            Game.EndEarlyGpuDraws();

            // The buffer can be bigger than the view, after the view shrinks
            drawer.DrawTexture(circleBuffer.Texture, x, y, new IntRect(0, 0, bufferW, bufferH), ZIndex.UIGlobal);
        }

        static StormCoverage GetStormCoverage(float x1, float y1, float x2, float y2, Point center, float xRadius, float yRadius)
        {
            if (xRadius <= 0 || yRadius <= 0)
            {
                return StormCoverage.Full;
            }

            // Dividing by the radii turns the ellipse into a unit circle around the origin, and the axis-aligned rect stays a rect
            float nx1 = (x1 - center.x) / xRadius;
            float nx2 = (x2 - center.x) / xRadius;
            float ny1 = (y1 - center.y) / yRadius;
            float ny2 = (y2 - center.y) / yRadius;

            float farX = MathF.Max(MathF.Abs(nx1), MathF.Abs(nx2));
            float farY = MathF.Max(MathF.Abs(ny1), MathF.Abs(ny2));
            if (farX * farX + farY * farY < InsideNormalizedDistSq)
            {
                return StormCoverage.None;
            }

            float nearX = nx1 > 0 ? nx1 : (nx2 < 0 ? -nx2 : 0);
            float nearY = ny1 > 0 ? ny1 : (ny2 < 0 ? -ny2 : 0);
            if (nearX * nearX + nearY * nearY > OutsideNormalizedDistSq)
            {
                return StormCoverage.Full;
            }

            return StormCoverage.Partial;
        }

        // Training's storm skips StartOnCircle at match start, since its circles only center on the main character once it lands (or the bus is skipped)
        public void EndTrainingBattleBusPhase()
        {
            EndBattleBusPhase();
            if (GetStartCircle() > 1) JumpToCircle(GetStartCircle());
        }

        // Also called at match start by modes without a battle bus, so the first circle's wait starts right away
        public void EndBattleBusPhase()
        {
            isBattleBusPhase = false;
            SetNextStorm();
        }

        public void SetNextStorm()
        {
            if (isStormWait)
            {
                // setCurrentMessage("Twilight moves in " + stormShrinkTime.ToString() + " seconds", 5);
                currentStormCenter = nextStormCenter;
                currentStormRadius = nextStormRadius;
                PublishCurrentStormCircle();

                // The last circle is reached, so stop the timer, alerts and warning music for good
                if (stormPhase >= stormSchedule.Count)
                {
                    isStormDone = true;
                    stormTimeInFrames = 0;
                    return;
                }

                // stormPhase is incremented below, so here it's still the index of the circle being waited on
                stormTimeInFrames = GetSecondsByCircle(config.waitSecondsByCircle, stormPhase) * 60;
                // At least a frame, since the shrink rate divides by it. Export rejects 0, but map.json can be hand-edited
                stormShrinkTimeInFrames = Math.Max(1, GetSecondsByCircle(config.shrinkSecondsByCircle, stormPhase) * 60);
                nextStormCenter = stormSchedule[stormPhase].center;
                nextStormRadius = stormSchedule[stormPhase].radius;
                PublishNextStormCircle();

                nextCenterDir = currentStormCenter.DirToNormalized(nextStormCenter);
                stormShrinkRatePxPerFrame = (currentStormRadius - nextStormRadius) / stormShrinkTimeInFrames;
                centerMoveRatePxPerFrame = currentStormCenter.DistanceTo(nextStormCenter) / stormShrinkTimeInFrames;

                stormPhase++;
            }
            else
            {
                foreach (Character character in world.characters)
                {
                    character.charMusic.SetWarningMusic();
                }
                world.hud.SetAlert1("Warning: Twilight now moving!");
                stormTimeInFrames = stormShrinkTimeInFrames;
                stormShrinkStartCenter = currentStormCenter;
                stormShrinkStartRadius = currentStormRadius;
            }
        }

        // Whether the "Twilight now moving" warning shows (or showed) less than withinFrames away from framesFromNow, at the normal storm speed
        public bool IsMoveWarningNear(int framesFromNow, int withinFrames)
        {
            if (isBattleBusPhase || isStormDone) return false;
            if (!isStormWait)
            {
                int warnedFramesAgo = stormShrinkTimeInFrames - stormTimeInFrames;
                if (Math.Abs(framesFromNow + warnedFramesAgo) < withinFrames) return true;
            }

            // Walks the upcoming waits and shrinks, the same way SetNextStorm steps through them
            int frames = stormTimeInFrames;
            bool isWait = isStormWait;
            int phase = stormPhase;
            int shrinkFrames = stormShrinkTimeInFrames;
            while (frames < framesFromNow + withinFrames)
            {
                if (isWait)
                {
                    if (Math.Abs(frames - framesFromNow) < withinFrames) return true;
                    frames += shrinkFrames;
                }
                else
                {
                    if (phase >= stormSchedule.Count) return false;
                    frames += GetSecondsByCircle(config.waitSecondsByCircle, phase) * 60;
                    shrinkFrames = Math.Max(1, GetSecondsByCircle(config.shrinkSecondsByCircle, phase) * 60);
                    phase++;
                }
                isWait = !isWait;
            }
            return false;
        }

        // The circle the storm will be waiting on or shrinking toward framesFromNow from now, at the normal storm speed
        public StormCircle GetNextStormCircleIn(int framesFromNow)
        {
            if (isBattleBusPhase || isStormDone) return nextStormCircle;

            int frames = stormTimeInFrames;
            bool isWait = isStormWait;
            int phase = stormPhase;
            while (frames < framesFromNow)
            {
                // A shrink ending starts the next circle's wait, the way SetNextStorm does
                if (!isWait)
                {
                    if (phase >= stormSchedule.Count) break;
                    frames += GetSecondsByCircle(config.waitSecondsByCircle, phase) * 60;
                    phase++;
                }
                else
                {
                    frames += phase == stormPhase ? stormShrinkTimeInFrames : Math.Max(1, GetSecondsByCircle(config.shrinkSecondsByCircle, phase - 1) * 60);
                }
                isWait = !isWait;
            }
            return phase == stormPhase ? nextStormCircle : stormSchedule[phase - 1];
        }

        public bool IsPosOutsideCircle(FdPoint pos, WorldSection section, StormCircle circle)
        {
            FdPoint mainSectionPos = section.name == "main" ? pos : section.GetMainSectionPos(pos);
            return circle.radius <= 0 || IsMainSectionPosOutsideCircle(mainSectionPos, circle.center, circle.radius);
        }

        static int GetSecondsByCircle(int[] secondsByCircle, int circleIndex)
        {
            // Moon pearl mode has no phases
            if (secondsByCircle.Length == 0) return 0;
            return secondsByCircle[Math.Min(circleIndex, secondsByCircle.Length - 1)];
        }

        FdPoint InterpolateStormCenter(int elapsedFrames)
        {
            return new FdPoint(
                InterpolateFd(stormShrinkStartCenter.x, nextStormCenter.x, elapsedFrames, stormShrinkTimeInFrames),
                InterpolateFd(stormShrinkStartCenter.y, nextStormCenter.y, elapsedFrames, stormShrinkTimeInFrames));
        }

        static Fd InterpolateFd(Fd start, Fd end, int elapsedFrames, int durationInFrames)
        {
            if (elapsedFrames <= 0)
            {
                return start;
            }

            if (elapsedFrames >= durationInFrames)
            {
                return end;
            }

            int startInternalVal = start.GetInternalVal();
            int endInternalVal = end.GetInternalVal();
            int internalVal = startInternalVal + (int)(((long)(endInternalVal - startInternalVal) * elapsedFrames) / durationInFrames);
            return Fd.FromInternalVal(internalVal);
        }

        public FdPoint GetRandPointInCircle(FdPoint center, Fd radius, Fd insideCircleRadius)
        {
            radius -= insideCircleRadius;
            int randRadius = world.match.netcodeSafeRng.RandomRange(0, radius.intVal);
            int randAngle = world.match.netcodeSafeRng.RandomRange(0, 360);
            return center + new FdPoint(randRadius * NetcodeSafeMath.CosD(randAngle), randRadius * NetcodeSafeMath.SinD(randAngle));
        }

        // Always a drop tile. False if there's none left to shrink to
        bool TryGetRandStormCenter(NetcodeSafeRng rng, FdPoint center, Fd radius, Fd insideCircleRadius, List<GridCoords> candidates, out FdPoint result)
        {
            CollectAllowedStormCenters(center, radius, insideCircleRadius, candidates);
            if (candidates.Count == 0)
            {
                result = default;
                return false;
            }

            result = candidates[rng.RandomRange(0, candidates.Count - 1)].ToFdPoint();
            return true;
        }

        void CollectAllowedStormCenters(FdPoint center, Fd radius, Fd insideCircleRadius, List<GridCoords> candidates)
        {
            candidates.Clear();
            for (int i = 0; i < world.mainSection.gridHeight; i++)
            {
                for (int j = 0; j < world.mainSection.gridWidth; j++)
                {
                    if (IsAllowedDropStormCenter(i, j, center, radius, insideCircleRadius))
                    {
                        candidates.Add(new GridCoords(i, j));
                    }
                }
            }
        }

        bool IsAllowedDropStormCenter(int i, int j, FdPoint center, Fd radius, Fd insideCircleRadius)
        {
            if (!world.mainSection.dropData.dropTileCoordHashes.Contains(Shared.GridCoords.GetHashCode(i, j)))
            {
                return false;
            }
            // Under a child section, the spot is in its walls rather than on main's ground
            if (world.GetMainOrChildSectionAt(i, j) != world.mainSection)
            {
                return false;
            }

            FdPoint prospectiveNext = new GridCoords(i, j).ToFdPoint();
            Fd allowedRadius = radius - insideCircleRadius;
            if (center.SqeuDistanceTo(prospectiveNext) > allowedRadius.longFd * allowedRadius.longFd)
            {
                return false;
            }

            int pixelWidth = world.mainSection.pixelWidth;
            int pixelHeight = world.mainSection.pixelHeight;
            return prospectiveNext.x - insideCircleRadius >= 0
                && prospectiveNext.y - insideCircleRadius >= 0
                && prospectiveNext.x + insideCircleRadius <= pixelWidth
                && prospectiveNext.y + insideCircleRadius <= pixelHeight;
        }

        // False everywhere when the storm is unavoidable, see isUnavoidable
        public bool IsPosInStorm(FdPoint pos, WorldSection section)
        {
            return !isUnavoidable && IsPosUnderStormEffect(pos, section);
        }

        // Only for the storm's own effects. Everything else uses IsPosInStorm
        public bool IsPosUnderStormEffect(FdPoint pos, WorldSection section)
        {
            FdPoint mainSectionPos = section.name == "main"
                ? pos
                : section.GetMainSectionPos(pos);
            return IsMainSectionPosInStorm(mainSectionPos);
        }

        public bool IsGridCoordsInStorm(GridCoords coords, WorldSection section)
        {
            return IsPosInStorm(coords.ToNavMeshNodeFdPoint(), section);
        }

        public bool IsPosInRiskZoneNotStorm(FdPoint pos, WorldSection section, Fd extraSafetyRadius = default)
        {
            if (isUnavoidable)
            {
                return false;
            }

            FdPoint mainSectionPos = section.name == "main"
                ? pos
                : section.GetMainSectionPos(pos);
            return IsMainSectionPosInRiskZoneNotStorm(mainSectionPos, extraSafetyRadius);
        }

        public bool IsGridCoordsInRiskZoneNotStorm(GridCoords coords, WorldSection section, Fd extraSafetyRadius = default)
        {
            return IsPosInRiskZoneNotStorm(coords.ToNavMeshNodeFdPoint(), section, extraSafetyRadius);
        }

        // Unlike the risk zone, not gated by phase or storm wait: true whenever pos is outside the next safe circle once it's known
        public bool IsPosOutsideNextSafeZone(FdPoint pos, WorldSection section, Fd extraSafetyRadius = default)
        {
            if (isBattleBusPhase || isUnavoidable)
            {
                return false;
            }

            FdPoint mainSectionPos = section.name == "main"
                ? pos
                : section.GetMainSectionPos(pos);
            StormCircle next = nextStormCircle;
            return next.radius <= 0 || IsMainSectionPosOutsideCircle(mainSectionPos, next.center, Fd.ClampMin0(next.radius - extraSafetyRadius));
        }

        public FdPoint GetPathingTargetStormCenter()
        {
            return Debug.main?.mockStormCenterPos?.ToFdPoint()
                ?? (isBattleBusPhase ? currentStormCenter : nextStormCenter);
        }

        // extraSafetyRadius shrinks the effective safe circle by that amount, so a caller can require a
        // position to be further inside the next storm circle than the raw edge before it's considered
        // out of the risk zone (e.g. EvadeStormBN uses this to give dumb bots a randomized stopping
        // distance, rather than always stopping exactly on the boundary).
        bool IsMainSectionPosInRiskZoneNotStorm(FdPoint pos, Fd extraSafetyRadius = default)
        {
            // Used to rule out chest/roam/master sword targets. During a wait there's still time to reach them, and from phase 4
            // the next circle is so small that nearly every target would be ruled out, leaving smart bots with nothing to do.
            // Dumb bots don't use this for storm evasion; see IsPosOutsideNextSafeZone
            if (isBattleBusPhase || isStormWait || stormPhase > 3)
            {
                return false;
            }

            if (IsMainSectionPosInStorm(pos))
            {
                return false;
            }

            // Read via the published snapshot, not the raw fields, since this can run on ThreadedBotWorkScheduler's
            // worker thread (through AI pathfinding callbacks) concurrently with SetNextStorm() writing them.
            StormCircle next = nextStormCircle;
            Fd effectiveRadius = Fd.ClampMin0(next.radius - extraSafetyRadius);
            return IsMainSectionPosOutsideCircle(pos, next.center, effectiveRadius);
        }

        private bool IsMainSectionPosInStorm(FdPoint pos)
        {
            // Read via the published snapshot, not the raw fields, since this can run on ThreadedBotWorkScheduler's
            // worker thread (through AI pathfinding callbacks) concurrently with Update()/SetNextStorm() writing them.
            StormCircle current = currentStormCircle;
            // Checked separately since a 0 radius circle would still count its exact center as inside
            return current.radius <= 0 || IsMainSectionPosOutsideCircle(pos, current.center, current.radius);
        }

        bool IsMainSectionPosOutsideCircle(FdPoint pos, FdPoint center, Fd radius)
        {
            Fd deltaX = (pos.x - center.x).abs;
            Fd deltaY = (pos.y - center.y).abs;
            if (deltaX > radius || deltaY > radius)
            {
                return true;
            }

            LongFd squaredDistance = (deltaX.longFd * deltaX.longFd) + (deltaY.longFd * deltaY.longFd);
            LongFd squaredRadius = radius.longFd * radius.longFd;
            return squaredDistance > squaredRadius;
        }

        public float GetStormDamage()
        {
            if (stormPhase < 4) return 0.25f;
            else if (stormPhase == 4) return 0.5f;
            else if (stormPhase == 5) return 0.75f;
            else return 1;
        }

        public string GetStormDisplayTime()
        {
            int stormTimeMinutesPart = stormTimeInSeconds / 60;
            int stormTimeSecondsPart = stormTimeInSeconds - (stormTimeMinutesPart * 60);
            string minutesStr = stormTimeMinutesPart.ToString();
            string secondsStr = stormTimeSecondsPart.ToString();
            if (secondsStr.Length == 1) secondsStr = "0" + secondsStr;
            return minutesStr + ":" + secondsStr;
        }

        public StringBuilder GetStormDisplayTime(StringBuilder output)
        {
            int stormTimeMinutesPart = stormTimeInSeconds / 60;
            int stormTimeSecondsPart = stormTimeInSeconds - (stormTimeMinutesPart * 60);

            output.Clear();
            output.Append(stormTimeMinutesPart);
            output.Append(':');
            if (stormTimeSecondsPart < 10)
            {
                output.Append('0');
            }
            output.Append(stormTimeSecondsPart);
            return output;
        }
    }
}
