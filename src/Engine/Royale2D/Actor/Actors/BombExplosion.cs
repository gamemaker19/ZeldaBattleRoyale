namespace Royale2D
{
    public class BombExplosion : Actor
    {
        public Character owner;

        public ColliderComponent colliderComponent;
        public DamagerComponent damagerComponent;

        public BombExplosion(Actor creator, Character owner, FdPoint pos, DamagerType damagerType = DamagerType.bomb, string spriteName = "bomb_explosion") : base(creator, pos, spriteName)
        {
            colliderComponent = AddComponent(new ColliderComponent(this, isDamager: true));
            damagerComponent = AddComponent(new DamagerComponent(this, damagerType, owner));
            AddComponent(new BlastComponent(this, damagerType, owner));
            this.owner = owner;
            PlaySound("bomb explode");
        }

        public override void AddBotDanger(BotDangerZones botDangerZones)
        {
            botDangerZones.Add(BotDangerZones.Expand(colliderComponent.GetColliderBoundingRect(), Bomb.BotDangerMargin), damagerComponent);
        }

        public override void Update()
        {
            base.Update();

            if (IsAnimOver())
            {
                DestroySelf();
                return;
            }
        }
    }
}
