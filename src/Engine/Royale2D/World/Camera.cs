using SFML.System;
using Shared;

namespace Royale2D
{
    public class Camera
    {
        public Point targetPos;
        public WorldSection section;
        public bool enabled;

        public Drawer drawer => Game.worldDrawer;

        public Point pos
        {
            get => new Point(view.Center.X, view.Center.Y);
            set => view.Center = new Vector2f(value.x, value.y);
        }

        public SFML.Graphics.View view;

        // Where the camera would be without screen shake, for callers that feed the camera position back in as its next target
        public Point unshakenPos;

        // Whether the world fills the screen's width (a custom aspect match, or spectating with Spectate Wide View) or stays classic, centered in it
        readonly bool allowsCustomAspect;
        public bool spectateWidescreen;
        public bool fillsScreenWidth => (allowsCustomAspect || spectateWidescreen) && Game.CanUseWidescreen();
        public int canvasW => fillsScreenWidth ? Game.ScreenW : Game.ClassicScreenW;

        // World pixels per screen pixel. Set by the world before each Update
        public float zoom = 1;

        public float viewW => canvasW * zoom;
        public float viewH => Game.ScreenH * zoom;
        public float halfViewW => viewW / 2;
        public float halfViewH => viewH / 2;

        public Camera(Point targetPos, WorldSection section, bool allowsCustomAspect)
        {
            this.allowsCustomAspect = allowsCustomAspect;
            this.targetPos = targetPos;
            this.section = section;
            view = new SFML.Graphics.View(new Vector2f(targetPos.x, targetPos.y), new Vector2f(viewW, viewH));
            unshakenPos = targetPos;
        }

        // Where a world position lands on the screen (HUD) canvas
        public Point WorldToScreen(Point worldPos)
        {
            return new Point((worldPos.x - pos.x) / zoom + Game.HalfScreenW, (worldPos.y - pos.y) / zoom + Game.HalfScreenH);
        }

        // The part of the screen canvas the world is drawn in. The HUD can extend past it on wide screens
        public Rect GetScreenRect()
        {
            return Rect.CreateWH((Game.ScreenW - canvasW) / 2, 0, canvasW, Game.ScreenH);
        }

        // The character the camera is following, if any. Its own shakes are always full power since it's always on screen
        Actor? followedActor;

        public void Update(Point targetPos, WorldSection section, Actor? followedActor)
        {
            this.targetPos = targetPos;
            this.section = section;
            this.followedActor = followedActor;
            view.Size = new Vector2f(viewW, viewH);

            // Snap to map section bounds
            pos = new Point(
                ClampToSection(targetPos.x, halfViewW, section.pixelWidth),
                ClampToSection(targetPos.y, halfViewH, section.pixelHeight)
            );

            // Snap out of no scroll areas, which are laid out for the classic view. A bigger view (zoomed or widescreen) already shows past them,
            // so it ignores them unless their properties allow a view that wide
            foreach (NoScrollZone noScrollZone in section.noScrollZones)
            {
                if (viewW > noScrollZone.properties.maxViewW) continue;
                Rect noScrollRect = noScrollZone.rect;
                Rect camRect = Rect.CreateWH(view.Center.X - view.Size.X / 2, view.Center.Y - view.Size.Y / 2, view.Size.X, view.Size.Y);
                if (camRect.Overlaps(noScrollRect, false))
                {
                    float? overlapX = camRect.GetOverlapX(noScrollRect);
                    float? overlapY = camRect.GetOverlapY(noScrollRect);

                    if (overlapX != null && overlapY != null)
                    {
                        if (Math.Abs(overlapX.Value) < Math.Abs(overlapY.Value))
                        {
                            pos = pos.AddXY(overlapX.Value, 0);
                        }
                        else
                        {
                            pos = pos.AddXY(0, overlapY.Value);
                        }
                    }
                    else if (overlapX != null)
                    {
                        pos = pos.AddXY(overlapX.Value, 0);
                    }
                    else if (overlapY != null)
                    {
                        pos = pos.AddXY(0, overlapY.Value);
                    }
                }
            }

            unshakenPos = pos;

            // Add shake amount if any
            Point shakeAmount = GetShakeAmount();
            pos = new Point(
                GetShakenCoord(pos.x, shakeAmount.x, halfViewW, section.pixelWidth - halfViewW),
                GetShakenCoord(pos.y, shakeAmount.y, halfViewH, section.pixelHeight - halfViewH)
            );
        }

        // A section smaller than the view is centered, with the base layer's background tile filling the rest
        static float ClampToSection(float center, float halfView, float sectionSize)
        {
            if (sectionSize <= halfView * 2) return sectionSize / 2;
            return MyMath.Clamp(center, halfView, sectionSize - halfView);
        }

        // Against a section edge, shifts the shake inward so it swings 0 to 2x away from the edge instead of past it into empty black space which looks bad.
        // Sections too small to fit the full swing shake as normal, relying on the base layer's background tile to cover the gap
        static float GetShakenCoord(float center, float shakeOffset, float min, float max)
        {
            float amplitude = Math.Abs(shakeOffset);
            if (amplitude == 0 || max - min < amplitude * 2) return center + shakeOffset;
            return MyMath.Clamp(center, min + amplitude, max - amplitude) + shakeOffset;
        }

        public void Render()
        {
            if (enabled && !DevConsole.disableRendering)
            {
                section.Render(drawer);
            }
        }

        public Point GetShakeAmount()
        {
            Point totalShakePower = Point.Zero;
            foreach (CameraShakeComponent csc in section.cameraShakeComponents)
            {
                totalShakePower += csc.actor == followedActor ? csc.shakePower : csc.GetShakePowerAtPos(targetPos);
            }

            totalShakePower = new Point(MyMath.Clamp(totalShakePower.x, 0, 1), MyMath.Clamp(totalShakePower.y, 0, 1));

            return CameraShakeComponent.GetCamOffset(section.world, totalShakePower);
        }
    }
}
