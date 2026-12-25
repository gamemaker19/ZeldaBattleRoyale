namespace Royale2D
{
    public class BryanaRing : Actor
    {
        // Inset from the sprite's 48x48 frame, so only enemies well inside the sparkles' orbit get hit
        static readonly IntRect Hitbox = new IntRect(-20, -20, 20, 20);

        public Actor owner;
        readonly ColliderComponent colliderComponent;
        readonly DamagerComponent? damagerComponent;

        public BryanaRing(Character creator, FdPoint pos) :
            base(creator, pos, "bryana_ring")
        {
            this.owner = creator;
            if (PlaytestFlags.BryanaRingDamagesEnemies)
            {
                colliderComponent = AddComponent(new ColliderComponent(this, isDamager: true, isWallCollider: false, hitboxOverride: Hitbox));
                damagerComponent = AddComponent(new DamagerComponent(this, DamagerType.bryanaRing, creator));
            }
            else
            {
                colliderComponent = AddComponent(new ColliderComponent(this));
            }
        }

        public override void AddBotDanger(BotDangerZones botDangerZones)
        {
            if (damagerComponent != null)
            {
                botDangerZones.Add(colliderComponent.GetColliderBoundingRect(), damagerComponent);
            }
        }

        public override void Update()
        {
            base.Update();

            PlaySound("zol", true);

            /*
            angle += Global.spf * 1000;
            shaderSwapTime += Global.spf;
            if (shaderSwapTime > 0.1)
            {
                shaderSwapTime = 0;
                if (shader == null) shader = Global.shaders["replaceColorSpin"];
                else shader = null; ;
            }
            */
        }
    }
}
