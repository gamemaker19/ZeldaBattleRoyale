namespace Royale2D
{
    public class LampState : CharState
    {
        public const int MagicCost = 2;

        public LampState(Character character) : base(character)
        {
            baseSpriteName = "char_idle";
            softCollidable = true;
            idleOnAnimEnd = true;
            magicCost = MagicCost;
            enterVoiceSound = "lamp";
        }

        public static IntPoint GetFlameOffset(Direction dir)
        {
            return dir switch
            {
                Direction.Left => new IntPoint(-15, 0),
                Direction.Right => new IntPoint(15, 0),
                Direction.Up => new IntPoint(0, -15),
                _ => new IntPoint(0, 15),
            };
        }

        public override void Update()
        {
            base.Update();

            if (!once)
            {
                once = true;
                IntPoint flameOffset = GetFlameOffset(character.dir);
                FdPoint flamePos = character.pos.AddXY(flameOffset.x, flameOffset.y);
                Projectile proj = Projectiles.CreateLampProj(character, flamePos);
                character.PlaySound("fire");

                TileClumpInstance? flammableClump = character.baseLayer.GetTileClumpAt(flamePos, TileClumpTags.Flammable);
                if (flammableClump != null && !TileFire.WouldHit(flammableClump.Value, character))
                {
                    character.baseLayer.TryIgniteTileClump(flammableClump.Value, character);
                }
            }
            if (time > 15)
            {
                character.ChangeState(new IdleState(character));
            }
        }

        public override bool CanChangeFrom(CharState oldState)
        {
            return oldState is IdleState;
        }
    }
}
