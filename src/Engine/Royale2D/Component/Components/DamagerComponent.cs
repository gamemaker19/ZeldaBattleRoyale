namespace Royale2D
{
    public class DamagerComponent : Component
    {
        public DamagerType damagerType;
        public Character? attacker; // This is not always the same as the component's actor, which has the actual hitboxes. It is the character that initiated the damage and will get kill credit, if any

        List<Actor>? meleeBlockers;  // Characters that blocked this attack, which it can no longer damage
        // Knockback hits grant no invuln, so each victim is only knocked back once per attack
        List<Actor>? knockedBack;

        public Damager damager => Damagers.damagers[damagerType];

        public DamagerComponent(Actor actor, DamagerType damagerType, Character? attacker) : base(actor)
        {
            this.damagerType = damagerType;
            this.attacker = attacker;
        }

        public override void OnActorCollision(ActorCollision collision)
        {
            base.OnActorCollision(collision);

            if (disabled) return;
            if (collision.IsMeleeBlock())
            {
                AddMeleeBlocker(collision.other.actor);
                return;
            }
            if (!collision.mine.collider.isDamager || !collision.IsBodyHit()) return;
            if (meleeBlockers != null && meleeBlockers.Contains(collision.other.actor)) return;
            if (actor.GetComponent<ShieldableComponent>()?.IsOnBlockerCooldown(collision.other.actor) == true) return;

            // By convention, the attacker is always the one initiating the collision check
            ApplyDamageFromActorCollision(collision.mine, collision.other);
        }

        public void ClearMeleeBlockers()
        {
            meleeBlockers?.Clear();
        }

        public void AddMeleeBlocker(Actor blocker)
        {
            meleeBlockers ??= new(2);
            if (!meleeBlockers.Contains(blocker)) meleeBlockers.Add(blocker);
        }

        private void ApplyDamageFromActorCollision(ActorColliderInstance attackerAci, ActorColliderInstance victimAci)
        {
            if (victimAci.actor.GetComponent<DamagableComponent>() is DamagableComponent dc)
            {
                Damager damager = this.damager;
                if (damager.knockback && knockedBack?.Contains(victimAci.actor) == true) return;
                bool appliedDamage = dc.ApplyDamage(damager, attacker, attackerAci);
                if (appliedDamage)
                {
                    if (damager.knockback)
                    {
                        knockedBack ??= new(2);
                        knockedBack.Add(victimAci.actor);
                    }
                    actor.OnDamageDealt();
                }
                else
                {
                    actor.OnDamageRejected(victimAci.actor);
                }
            }
        }
    }
}
