using Shared;

namespace Royale2D
{
    public class BombosState : CharState
    {
        // Frames after the cast animation before explosions start, ignored without the flame spiral.
        // 177 recreates the game-accurate flames, 1 second pause, then explosions
        public static int explosionDelayFrames = 120;

        const int FlameInterval = 7;
        const int FlameMaxRadius = 80;
        const int ExplosionInterval = 4;
        const int MaxBombPairs = 30;
        public const int ExplosionRadius = 128;
        // Short by the distance to a blast's corner, since its hitbox is square, so no part of a blast passes ExplosionRadius and bots clearing that circle are actually safe
        const int MaxBlastCenterRadius = ExplosionRadius - 23;
        public const int MagicCost = 8;
        // Explosions always start clustered around the caster and spread out linearly to the full radius, timed from the first blast.
        // This gives opponents a chance to run instead of getting picked off at the edge
        const int StartExplosionRadius = 16;
        const int FullRadiusFrames = 60;

        int flameAngle;
        int flameRadius;
        int bombsSpawned;
        int phaseStartTime = -1;

        public BombosState(Character character) : base(character)
        {
            baseSpriteName = "char_bombos";
            disableFlipX = true;
            magicCost = MagicCost;
            enterSound = "medallion";
            enterVoiceSound = "bombos";
            enterSoundTiedToState = true;
            superArmor = true;
        }

        public override void Update()
        {
            base.Update();

            if (phaseStartTime < 0)
            {
                if (!character.IsAnimOver()) return;
                phaseStartTime = time;
            }
            int phaseTime = time - phaseStartTime;

            bool flamesDone = !PlaytestFlags.BombosFlameSpiral || flameRadius >= FlameMaxRadius;
            if (!flamesDone)
            {
                PlayStateSound("fire", true);
                if (phaseTime > 0 && phaseTime % FlameInterval == 0)
                {
                    SpawnFlame();
                }
            }

            int explosionTime = phaseTime - (PlaytestFlags.BombosFlameSpiral ? explosionDelayFrames : 0);
            if (explosionTime >= 0 && explosionTime % ExplosionInterval == 0 && bombsSpawned < MaxBombPairs)
            {
                int radius = MyMath.Lerp(StartExplosionRadius, MaxBlastCenterRadius, explosionTime, FullRadiusFrames);
                SpawnExplosion(radius);
                SpawnExplosion(radius);
                character.PlaySound("bomb explode", throttleFrames: ExplosionInterval);
                bombsSpawned++;
            }

            if (flamesDone && bombsSpawned >= MaxBombPairs)
            {
                Complete();
            }
        }

        public override void AddBotDanger(BotDangerZones botDangerZones)
        {
            botDangerZones.AddMedallion(character, ExplosionRadius, DamagerType.bombosExplosion);
        }

        void SpawnFlame()
        {
            FdPoint basePos = character.pos.AddXY(0, 25);
            FdPoint flamePos = new FdPoint(NetcodeSafeMath.CosD(flameAngle) * flameRadius, NetcodeSafeMath.SinD(flameAngle) * flameRadius);
            new Anim(character, basePos + flamePos, "bombos_flame", new AnimOptions { renderFxAbove = true, damagerType = DamagerType.bombosFlame, attacker = character });
            flameRadius += 5;
            flameAngle += 40;
        }

        public override void Render(Drawer drawer)
        {
            base.Render(drawer);
            RenderSpellRadius(drawer, ExplosionRadius, new SFML.Graphics.Color(255, 0, 0));
        }

        void SpawnExplosion(int radius)
        {
            // Rejection sampling keeps the spread uniform within the circle
            int randX, randY;
            do
            {
                randX = character.rng.RandomRange(-radius, radius);
                randY = character.rng.RandomRange(-radius, radius);
            }
            while (randX * randX + randY * randY > radius * radius);
            new Anim(character, character.pos + new FdPoint(randX, randY), "bombos_bomb", new AnimOptions { renderFxAbove = true, damagerType = DamagerType.bombosExplosion, attacker = character, isBlast = true });
        }

        public override string GetChangeToError()
        {
            if (character.inventory.SwordLevel() == 0)
            {
                return "Bombos requires a sword";
            }
            return base.GetChangeToError();
        }

        public override bool CanChangeFrom(CharState oldState)
        {
            return oldState is IdleState;
        }
    }
}
