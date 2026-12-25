namespace Royale2D
{
    // Crosses the section once and pays whoever shoots it first. Later arrows fly through
    public class ShootingTarget : Actor
    {
        static readonly Fd Speed = 1;

        readonly DamagableComponent damagableComponent;
        readonly ParentComponent parentComponent;

        public ShootingTarget(WorldSection section, FdPoint pos) : base(section, pos, "shooting_target")
        {
            AddComponent(new ColliderComponent(this, isDamagable: true, isWallCollider: false));
            damagableComponent = AddComponent(new DamagableComponent(this));
            parentComponent = AddComponent(new ParentComponent(this));
        }

        public override bool CanBeHurtBy(Damager damager, Character? attacker)
        {
            return damager.isArrow;
        }

        public override void Update()
        {
            base.Update();
            pos += new FdPoint(-Speed, 0);
            if (pos.x <= 0) DestroySelf();
        }

        public override void OnDamageReceived(Damager damager, Character? attacker, ActorColliderInstance? attackerAci)
        {
            damagableComponent.disabled = true;
            if (attacker?.IsDying() == false) attacker.inventory.CollectItem(new InventoryItem(ItemType.blueRupee));
            if (attackerAci?.actor is Projectile arrow) arrow.StickInto(parentComponent);
        }
    }
}
