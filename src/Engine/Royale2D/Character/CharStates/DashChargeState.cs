namespace Royale2D
{
    public class DashChargeState : CharState
    {
        // How far ahead the dash is treated as dangerous. Once it starts, it's too fast to get out of the way of
        const int BotDangerLeadPixels = 64;

        int particleTime;

        public DashChargeState(Character character) : base(character)
        {
            baseSpriteName = "char_dash_charge";
            keepsCape = true;
            softCollidable = true;
            enterVoiceSound = "boots";
        }

        public override void Update()
        {
            base.Update();

            character.PlaySound("pegasus boots", true);

            if (!input.IsHeld(Control.Action))
            {
                character.ChangeState(new IdleState(character));
            }
            else if (character.IsAnimOver())
            {
                character.ChangeState(new DashState(character));
            }
        }

        // Only a sword makes the dash hurt
        public override void AddBotDanger(BotDangerZones botDangerZones)
        {
            if (character.inventory.GetSwordDashDamagerType() is DamagerType damagerType) AddDashLaneBotDanger(botDangerZones, character, damagerType);
        }

        // The lane ahead the dash is about to go down, also used while dashing
        public static void AddDashLaneBotDanger(BotDangerZones botDangerZones, Character character, DamagerType damagerType)
        {
            IntRect body = character.colliderComponent.GetWallColliderBoundingRect();
            botDangerZones.AddMelee(BotDangerZones.GetSweptRect(character, body, Helpers.DirToFdVec(character.dir), BotDangerLeadPixels, stopsAtWalls: true), character, damagerType);
        }

        public override void RenderUpdate()
        {
            base.RenderUpdate();

            particleTime++;
            if (particleTime >= 5)
            {
                particleTime = 0;
                once = !once;
                float xOnceOff = once ? 8 : 0;
                float xOff = 0;
                if (character.dir == Direction.Up) xOff = -4;
                else if (character.dir == Direction.Down) xOff = -4;
                else if (character.dir == Direction.Right) xOff = -9;
                else if (character.dir == Direction.Left) xOff = 0;
                Point origin = character.pos.ToFloatPoint().AddXY(xOnceOff + xOff, 10);
                SparkleParticle.Spawn(character, origin.ToFdPoint(), "dust");
            }
        }
    }
}
