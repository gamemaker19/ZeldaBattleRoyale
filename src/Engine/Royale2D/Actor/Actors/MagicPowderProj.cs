namespace Royale2D
{
    // Transforms what it touches, once per spray so two way transforms don't flip right back while the spray lingers
    public class MagicPowderProj : Projectile
    {
        readonly List<Actor> transformedActors = new(2);

        public MagicPowderProj(Character owner)
            : base(owner, "magic_powder_spray", "", "", speed: 0, range: Projectiles.DefaultRange, DamagerType.magicPowder, destroyOnHit: false, destroyOnAnimOver: true)
        {
            // Lights a bush it's sprayed on, like the lamp, but not grass
            if (baseLayer.GetTileClumpAt(pos, TileClumpTags.Bush) is TileClumpInstance bush)
            {
                baseLayer.TryIgniteTileClump(bush, owner);
            }
        }

        public override void OnActorCollision(ActorCollision collision)
        {
            base.OnActorCollision(collision);
            // Blocked by what it just hit, with the frame's other collisions still to come
            if (isDestroyed) return;

            Actor actor = collision.other.actor;
            if (actor.isDestroyed || transformedActors.Contains(actor)) return;
            if (actor is Character ally && ally != owner && ally.IsAlliedWith(owner))
            {
                // Turns bunnied allies back, and the allied hit itself is ignored, so it can't bunnify them
                if (!ally.bunnyComponent.CanAllyPowderUnbunnify()) return;
                ally.bunnyComponent.Unbunnify();
            }
            else if (!actor.TryPowderTransform()) return;

            transformedActors.Add(actor);
            var poof = new Anim(this, actor.GetRenderPos(), "cape_poof", new AnimOptions { soundName = "cape on" });
            poof.zLayerOffset = ZIndex.LayerOffsetActorAbove;
        }
    }
}
