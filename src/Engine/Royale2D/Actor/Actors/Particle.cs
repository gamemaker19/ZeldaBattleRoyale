using Shared;

namespace Royale2D
{
    public abstract class Particle
    {
        public Point point;
        public SpriteInstance spriteInstance;
        public ZIndex zIndex;
        public float alpha;
        public bool isDestroyed;
        // Followed by where it's drawn, so a host up in the air (ZComponent) carries the particle up with it, which draws just over the host
        public Actor? host;
        private WorldSection? hostSection;
        private FdPoint hostRenderPos;

        protected Particle(string spriteName)
        {
            spriteInstance = new SpriteInstance(spriteName);
        }

        protected void Init(Point point, ZIndex zIndex, float alpha = 1, Actor? host = null)
        {
            this.point = point;
            this.zIndex = zIndex;
            this.alpha = alpha;
            this.host = host;
            hostSection = host?.section;
            if (host != null)
            {
                hostRenderPos = host.GetRenderPos();
                this.zIndex = host.GetRenderZIndex(ZIndex.DrawboxOffsetHostedParticle);
            }
            isDestroyed = false;
            spriteInstance.Reset();
        }

        public virtual void Update()
        {
            if (host != null)
            {
                if (host.section != hostSection)
                {
                    isDestroyed = true;
                    return;
                }

                FdPoint newHostRenderPos = host.GetRenderPos();
                point += (newHostRenderPos - hostRenderPos).ToFloatPoint();
                hostRenderPos = newHostRenderPos;
                zIndex = host.GetRenderZIndex(ZIndex.DrawboxOffsetHostedParticle);
            }

            spriteInstance.Update();
        }

        public virtual void Render(Drawer drawer)
        {
            if (isDestroyed) return;
            spriteInstance.Render(drawer, point.x, point.y, zIndex, alpha: alpha);
        }

        // The Particles option thins decorative particles to about a quarter on Low and skips them on Off. Uses non-netcode-safe random,
        // fine since particles never affect game state
        protected static bool IsHiddenByOption()
        {
            return Options.main.particles switch
            {
                ParticleSetting.Off => true,
                ParticleSetting.Low => Helpers.RandomRange(0, 3) != 0,
                _ => false,
            };
        }

        protected static ZIndex GetZIndex(Actor creator, Point point)
        {
            return creator.GetRenderZIndex(overrideYPos: (int)point.y);
        }

        protected static ZIndex GetZIndex(WorldSection section, Point point)
        {
            return new ZIndex(section.baseLayerIndex, ZIndex.LayerOffsetActor, (int)point.y, 0);
        }
    }

    public class SparkleParticle : Particle
    {
        private SparkleParticle(string spriteName) : base(spriteName)
        {
        }

        // Only heavy, purely decorative sparkles pass thinnedByOption, so the Particles option never hides ones that show something
        public static SparkleParticle? Spawn(Actor creator, FdPoint point, string spriteName, Actor? host = null, bool thinnedByOption = false)
        {
            if (thinnedByOption && IsHiddenByOption()) return null;
            SparkleParticle particle = creator.world.particlePool.TryGet<SparkleParticle>(spriteName) ?? new SparkleParticle(spriteName);
            Point floatPoint = point.ToFloatPoint();
            particle.Init(floatPoint, GetZIndex(creator, floatPoint), host: host);
            creator.section.particleEffects.Add(particle);
            return particle;
        }

        public static SparkleParticle Spawn(WorldSection section, FdPoint point, string spriteName, Actor? host = null)
        {
            SparkleParticle particle = section.world.particlePool.TryGet<SparkleParticle>(spriteName) ?? new SparkleParticle(spriteName);
            Point floatPoint = point.ToFloatPoint();
            particle.Init(floatPoint, GetZIndex(section, floatPoint), host: host);
            section.particleEffects.Add(particle);
            return particle;
        }

        // Rendering only (uses non-netcode-safe random), call from RenderUpdate()
        public static void SpawnTrail(Actor actor, string spriteName, int spread, int spawnChancePercent = 50)
        {
            if (actor.isDestroyed || Helpers.RandomRange(0, 99) >= spawnChancePercent) return;

            Point offset = new Point(Helpers.RandomRange(-spread, spread), Helpers.RandomRange(-spread, spread));
            Spawn(actor, actor.pos + offset.ToFdPoint(), spriteName, thinnedByOption: true);
        }

        public override void Update()
        {
            base.Update();
            if (isDestroyed) return;

            if (spriteInstance.IsAnimOver())
            {
                isDestroyed = true;
            }
        }
    }

    public class TwilightParticle : Particle
    {
        private const string SpriteName = "particle_twilight";
        private const float AlphaDecreasePerFrame = 1f / 60f;
        private static readonly Point velocity = new Point(0, -0.42f);

        private TwilightParticle() : base(SpriteName)
        {
        }

        public static TwilightParticle? Spawn(WorldSection section, FdPoint point, Actor? host = null)
        {
            if (IsHiddenByOption()) return null;
            TwilightParticle particle = section.world.particlePool.TryGet<TwilightParticle>(SpriteName) ?? new TwilightParticle();
            Point floatPoint = point.ToFloatPoint();
            particle.Init(floatPoint, GetZIndex(section, floatPoint), host: host);
            section.particleEffects.Add(particle);
            return particle;
        }

        public override void Update()
        {
            base.Update();
            if (isDestroyed) return;

            point += velocity;
            alpha -= AlphaDecreasePerFrame;
            if (alpha <= 0)
            {
                alpha = 0;
                isDestroyed = true;
            }
        }
    }

    // Rises and fades while swaying side to side
    public class RisingParticle : Particle
    {
        const int Lifetime = 70;
        const float MinRiseSpeed = 0.3f;
        const float MaxRiseSpeed = 0.5f;
        const float MaxDriftSpeed = 0.1f;
        const float SwayAmplitude = 4;
        const float SwayPeriod = 40;

        Point basePoint;
        Point vel;
        int age;
        int startSwayDir;
        float swayPhase;

        RisingParticle(string spriteName) : base(spriteName)
        {
        }

        // Uses non-netcode-safe random, fine since particles never affect game state
        public static RisingParticle Spawn(Actor creator, FdPoint point, string spriteName)
        {
            RisingParticle particle = creator.world.particlePool.TryGet<RisingParticle>(spriteName) ?? new RisingParticle(spriteName);
            Point floatPoint = point.ToFloatPoint();
            // Uses the creator's depth rather than the note's own y, which is above the creator and would sort it behind them
            particle.Init(floatPoint, creator.GetRenderZIndex(ZIndex.DrawboxOffsetMusicNote));
            particle.basePoint = floatPoint;
            particle.vel = new Point(RandomFloat(-MaxDriftSpeed, MaxDriftSpeed), -RandomFloat(MinRiseSpeed, MaxRiseSpeed));
            particle.age = 0;
            particle.startSwayDir = Helpers.RandomRange(0, 1) == 0 ? -1 : 1;
            particle.swayPhase = RandomFloat(0, MathF.PI / 2);
            creator.section.particleEffects.Add(particle);
            return particle;
        }

        static float RandomFloat(float min, float max)
        {
            return min + ((max - min) * Helpers.RandomRange(0, 100) / 100f);
        }

        public override void Update()
        {
            base.Update();
            if (isDestroyed) return;

            age++;
            basePoint += vel;
            // The sway is offset by a random phase so it doesn't start centered on every note. Starting no further than a quarter cycle in keeps startSwayDir meaningful
            float sway = startSwayDir * SwayAmplitude * (MathF.Sin(swayPhase + (age * MathF.Tau / SwayPeriod)) - MathF.Sin(swayPhase));
            point = new Point(basePoint.x + sway, basePoint.y);
            alpha = 1 - ((float)age / Lifetime);
            if (age >= Lifetime)
            {
                alpha = 0;
                isDestroyed = true;
            }
        }
    }

    // A piece of a burst crystal drop, blasting outward from its corner of the crystal while spinning and fading out
    public class CrystalPieceParticle : Particle
    {
        const int Lifetime = 40;
        const float BlastElevationDegrees = 33.75f;
        const int BlastSpreadDegrees = 15;
        const float MinSpeed = 3;
        const float MaxSpeed = 4.5f;
        const float Drag = 0.94f;
        const float MinSpinSpeed = 2;
        const float MaxSpinSpeed = 4;

        Point vel;
        float angle;
        float spinSpeed;
        int age;

        CrystalPieceParticle(string spriteName) : base(spriteName)
        {
        }

        // xDir and yDir are the piece's corner (i.e. -1, -1 for top left), which it blasts toward. Uses non-netcode-safe random, fine since
        // particles never affect game state. Ignores the Particles option, since the pieces are how the crystal visibly breaks
        public static CrystalPieceParticle Spawn(Actor creator, FdPoint point, string spriteName, int xDir, int yDir)
        {
            CrystalPieceParticle particle = creator.world.particlePool.TryGet<CrystalPieceParticle>(spriteName) ?? new CrystalPieceParticle(spriteName);
            particle.Init(point.ToFloatPoint(), creator.GetRenderZIndex(ZIndex.DrawboxOffsetPoof));
            // Off horizontal toward its corner, give or take a little so it never crosses over to the other half
            float elevation = (BlastElevationDegrees + Helpers.RandomRange(-BlastSpreadDegrees, BlastSpreadDegrees)) * MathF.PI / 180;
            float dirAngle = MathF.Atan2(yDir * MathF.Sin(elevation), xDir * MathF.Cos(elevation));
            float speed = MinSpeed + ((MaxSpeed - MinSpeed) * Helpers.RandomRange(0, 100) / 100f);
            particle.vel = new Point(MathF.Cos(dirAngle) * speed, MathF.Sin(dirAngle) * speed);
            particle.angle = 0;
            // Spins the way it's flying, so the left pieces turn counterclockwise
            particle.spinSpeed = xDir * (MinSpinSpeed + ((MaxSpinSpeed - MinSpinSpeed) * Helpers.RandomRange(0, 100) / 100f));
            particle.age = 0;
            creator.section.particleEffects.Add(particle);
            return particle;
        }

        public override void Update()
        {
            base.Update();
            if (isDestroyed) return;

            age++;
            point += vel;
            vel = new Point(vel.x * Drag, vel.y * Drag);
            angle += spinSpeed;
            alpha = 1 - ((float)age / Lifetime);
            if (age >= Lifetime)
            {
                alpha = 0;
                isDestroyed = true;
            }
        }

        public override void Render(Drawer drawer)
        {
            if (isDestroyed) return;
            spriteInstance.Render(drawer, point.x, point.y, zIndex, alpha: alpha, angle: angle);
        }
    }

    // Reuses finished particles, keyed by particle type and sprite. Owned by the world rather than static, so pooled particles, and the
    // actors and sections they still reference, go away with the match, and a burst in one match doesn't size the pools for the rest of the session
    public class ParticlePool
    {
        readonly Dictionary<(Type type, string spriteName), Stack<Particle>> pools = [];

        public T? TryGet<T>(string spriteName) where T : Particle
        {
            if (pools.TryGetValue((typeof(T), spriteName), out Stack<Particle>? pool) && pool.TryPop(out Particle? particle))
            {
                return (T)particle;
            }
            return null;
        }

        public void Return(Particle particle)
        {
            pools.GetOrCreate((particle.GetType(), particle.spriteInstance.spriteName), () => []).Push(particle);
        }
    }
}
