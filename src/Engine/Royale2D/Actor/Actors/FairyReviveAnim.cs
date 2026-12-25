namespace Royale2D
{
    // Spirals up around the character it revived while fading out
    public class FairyReviveAnim : Anim
    {
        const int Duration = 90;
        const int RiseHeight = 28;
        // Radius shrinks from start to end in proportion to how far it has risen
        const int StartRadius = 15;
        const int EndRadius = 5;
        // Spin speed ramps linearly between these. Averaging 12 gives 3 full turns over the duration
        const int StartDegreesPerFrame = 6;
        const int EndDegreesPerFrame = 18;
        const int StartYOffset = -4;
        // Fully opaque until this frame, then fades out linearly by the end
        const int FadeStartFrame = 60;

        Character character;
        int time;
        // Hidden until it comes out, for revives that use several fairies at once
        int delayFramesLeft;

        public FairyReviveAnim(Character character, int delayFrames = 0) :
            base(character, character.GetCenterPos(), "fairy", new AnimOptions { host = character, framesToLive = Duration + delayFrames, renderFxAbove = true })
        {
            this.character = character;
            delayFramesLeft = delayFrames;
            visible = delayFrames == 0;
            UpdateSpiralPos();
        }

        public override void Update()
        {
            base.Update();
            if (isDestroyed) return;
            if (delayFramesLeft > 0)
            {
                delayFramesLeft--;
                UpdateSpiralPos();
                if (delayFramesLeft == 0)
                {
                    visible = true;
                    PlaySound("fairy");
                }
                return;
            }
            time++;
            UpdateSpiralPos();
            if (time > FadeStartFrame)
            {
                alpha = 1 - ((time - FadeStartFrame) / (float)(Duration - FadeStartFrame));
            }
        }

        // Set fresh from the character's center each frame, so the spiral stays centered on them as they move
        void UpdateSpiralPos()
        {
            Fd angle = Fd.New(StartDegreesPerFrame * time) + (Fd.New((EndDegreesPerFrame - StartDegreesPerFrame) * time * time) / (2 * Duration));
            Fd sin = ParabolicSinD(angle);
            Fd cos = ParabolicSinD(angle + 90);
            // Rise accelerates: starts at rest and ends twice as fast as a steady rise would
            Fd rise = Fd.New(RiseHeight * time * time) / (Duration * Duration);
            Fd radius = Fd.New(StartRadius) - (rise * (StartRadius - EndRadius) / RiseHeight);
            // Starts at the front of the orbit (x centered), heading left. Squashed vertically so the circle reads as orbiting in the top-down view,
            // and shifted up by its half height so the start pos stays at StartYOffset
            Fd x = -sin * radius;
            Fd y = StartYOffset + ((cos - 1) * radius / 2) - rise;
            pos = character.GetCenterPos() + new FdPoint(x, y);
            // Faces the way it's moving: x is -sin, so it heads left while cos is positive
            xDir = cos > 0 ? -1 : 1;
        }

        // Sine shaped wave made of parabolas: constant acceleration toward the center that flips as it crosses it,
        // instead of a spring-like pull that scales with distance. Integer math on the hundredths so it stays netcode safe
        static Fd ParabolicSinD(Fd degrees)
        {
            int p = ((degrees.GetInternalVal() % 36000) + 36000) % 36000;
            int sign = 1;
            if (p >= 18000)
            {
                p -= 18000;
                sign = -1;
            }
            long val = 4L * p * (18000 - p) * Fd.IntScale / (18000L * 18000);
            return Fd.FromInternalVal(sign * (int)val);
        }
    }
}
