namespace Royale2D
{
    public struct AnimOptions
    {
        public string soundName = "";
        public int? framesToLive;
        public Direction? direction;
        public Actor? host;
        public float? fadeTime;
        public FdPoint? vel;
        public DamagerType? damagerType;
        public Character? attacker;
        // Requires damagerType and attacker
        public bool isBlast;
        public bool destroyOnAnimOver = true;
        public bool renderFxAbove;
        public AnimOptions() { }
    }

    public class Anim : Actor
    {
        public int? framesToLive;
        public float? fadeTime;
        Actor? host;
        WorldSection? hostSection;
        public FdPoint? vel;
        bool destroyOnAnimOver;

        private void ConstructorCode(AnimOptions animParams)
        {
            framesToLive = animParams.framesToLive;
            destroyOnAnimOver = animParams.destroyOnAnimOver;
            renderFxAbove = animParams.renderFxAbove;
            host = animParams.host;
            hostSection = host?.section;
            fadeTime = animParams.fadeTime;
            vel = animParams.vel;

            if (animParams.soundName != "")
            {
                PlaySound(animParams.soundName);
            }
            if (animParams.direction != null)
            {
                AddComponent(new DirectionComponent(this, animParams.direction.Value));
            }
            if (animParams.damagerType != null)
            {
                AddComponent(new ColliderComponent(this, isDamager: true));
                AddComponent(new DamagerComponent(this, animParams.damagerType.Value, animParams.attacker));
                if (animParams.isBlast) AddComponent(new BlastComponent(this, animParams.damagerType.Value, animParams.attacker!));
            }
        }

        // Big objects (i.e. big rocks) break into 4 copies of the break sprite in a 2x2 grid around their center, still only playing the sound once
        public static void CreateBreakGrid(Actor creator, FdPoint centerPos, string spriteName, string soundName, Direction? direction = null)
        {
            for (int i = 0; i < 4; i++)
            {
                Fd offsetX = Fd.New(i % 2 == 0 ? -8 : 8);
                Fd offsetY = Fd.New(i < 2 ? -8 : 8);
                new Anim(creator, centerPos.AddXY(offsetX, offsetY), spriteName, new AnimOptions
                {
                    direction = direction,
                    soundName = i == 0 ? soundName : "",
                });
            }
        }

        public Anim(Actor creator, FdPoint pos, string spriteName, AnimOptions? animParams = null) :
            base(creator, pos, spriteName)
        {
            ConstructorCode(animParams ?? new AnimOptions());
        }

        public Anim(WorldSection section, FdPoint pos, string spriteName, AnimOptions? animParams = null) :
            base(section, pos, spriteName)
        {
            ConstructorCode(animParams ?? new AnimOptions());
        }

        public override void Update()
        {
            base.Update();

            if (host != null)
            {
                if (host.section != hostSection)
                {
                    DestroyHelper();
                    return;
                }

                pos += host.deltaPos;
            }

            if (vel != null)
            {
                pos += vel.Value;
            }

            if (fadeTime != null)
            {
                alpha -= (1 / (fadeTime.Value * 60));
            }

            if (framesToLive != null)
            {
                framesToLive--;
                if (framesToLive <= 0)
                {
                    DestroyHelper();
                }
            }
            else if (destroyOnAnimOver && spriteInstance.IsAnimOver())
            {
                DestroyHelper();
            }
        }

        public void DestroyHelper()
        {
            DestroySelf();
        }
    }
}
