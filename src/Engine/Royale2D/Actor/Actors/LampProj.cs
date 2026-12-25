namespace Royale2D
{
    public class LampProj : Projectile
    {
        public LampProj(Character owner, FdPoint overridePos)
            : base(owner, "lamp_flame", "", "fire", speed: 0, range: Projectiles.DefaultRange, DamagerType.lamp, destroyOnHit: false, destroyOnAnimOver: true, overridePos: overridePos)
        {
        }

        public override void OnActorCollision(ActorCollision collision)
        {
            base.OnActorCollision(collision);
            if (!isDestroyed && collision.other.actor is FieldItem { isDestroyed: false } fieldItem) fieldItem.TryCook();
        }
    }
}
