using Shared;

namespace Royale2D
{
    public class CameraShakeComponent : Component
    {
        // 1 = full power, 0 = no shake
        public Point shakePower;
        public int shakeTime;

        public CameraShakeComponent(Actor actor) : base(actor)
        {
        }

        public override void Update()
        {
            base.Update();
            if (shakeTime > 0)
            {
                shakeTime--;
                if (shakeTime == 0)
                {
                    shakePower = Point.Zero;
                }
            }
        }

        public void Shake(float shakeX, float shakeY, int shakeTime = 15)
        {
            shakePower = new Point(shakeX, shakeY);
            this.shakeTime = shakeTime;
        }

        // Shakes the camera only while the source is within a classic screen around the listener (the camera's target, not its clamped center):
        // full power in the middle half, fading out to none at its edge. Seeing the screen shake without seeing what caused it looks odd,
        // so new shake sources should keep to this too. Fixed to the classic size, so a wider or zoomed out view doesn't shake from further away
        public Point GetShakePowerAtPos(Point listenerPos)
        {
            float xRatio = Math.Abs(actor.pos.x.floatVal - listenerPos.x) / Game.HalfClassicScreenW;
            float yRatio = Math.Abs(actor.pos.y.floatVal - listenerPos.y) / Game.HalfScreenH;
            float percent = MyMath.Clamp(2 * (1 - Math.Max(xRatio, yRatio)), 0, 1);
            return new Point(shakePower.x * percent, shakePower.y * percent);
        }

        public static Point GetCamOffset(World world, Point shakePower)
        {
            Point offset = Point.Zero;
            int shakeMag = 4;
            // Alternates per rendered frame, not per step, so the shake still shows when several steps run per rendered frame
            bool evenFrame = Game.frameCount % 2 == 0;
            if (shakePower.x > 0)
            {
                offset.x = evenFrame ? shakePower.x * shakeMag : -shakePower.x * shakeMag;
            }
            if (shakePower.y > 0)
            {
                offset.y = evenFrame ? shakePower.y * shakeMag : -shakePower.y * shakeMag;
            }
            return offset;
        }
    }
}
