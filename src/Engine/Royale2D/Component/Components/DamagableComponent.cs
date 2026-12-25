namespace Royale2D
{
    public class DamagableComponent : Component
    {
        public const int MeltGraceFrames = 60;

        public Character? lastAttacker;
        // When another character last did damage, unlike lastAttacker, which also stays set through storm and other hazard damage
        public int lastHitByEnemyFrame = int.MinValue;
        public Dictionary<string, int> damageCooldowns = new Dictionary<string, int>();
        public int hurtInvulnTime;
        // Visual only, for damaging hits that don't grant invuln (i.e. storm)
        public int hurtFlashTime;
        // Fire that just thawed someone, or any other fire around them, can't burn them right away
        public int meltGraceTime;
        // If set, the actor can't attack, use items or throw for the rest of its invuln time, so the invuln can't be abused offensively
        bool invulnPreventsAttack;
        // Attack prevention without invuln, i.e. when an invuln cooldown blocks the invuln itself
        int attackPreventTime;
        public bool preventAttack => invulnPreventsAttack || attackPreventTime > 0;

        public DamagableComponent(Actor actor) : base(actor)
        {
        }

        public override void Update()
        {
            base.Update();
            if (hurtInvulnTime > 0)
            {
                hurtInvulnTime--;
                if (hurtInvulnTime == 0) invulnPreventsAttack = false;
            }
            if (attackPreventTime > 0) attackPreventTime--;
            if (hurtFlashTime > 0) hurtFlashTime--;
            if (meltGraceTime > 0) meltGraceTime--;
        }

        // Standard invuln for a character reappearing (uncloaking, leaving a hiding spot, arriving somewhere new), so neither side
        // can get a hit in before the other can react
        public const int RevealInvulnFrames = 30;

        public void StartAttackPreventingInvuln(int frames)
        {
            hurtInvulnTime = Math.Max(hurtInvulnTime, frames);
            invulnPreventsAttack = true;
        }

        public void PreventAttack(int frames)
        {
            attackPreventTime = Math.Max(attackPreventTime, frames);
        }

        // Zeroing hurtInvulnTime alone would leave attacking blocked forever, since that's only cleared as the invuln counts down
        public void ClearInvuln()
        {
            hurtInvulnTime = 0;
            invulnPreventsAttack = false;
            attackPreventTime = 0;
        }

        // recoilUnitVecOverride is for hits with no attacker hitbox to recoil away from, i.e. debug hits
        public bool ApplyDamage(Damager damager, Character? attacker, ActorColliderInstance? attackerAci, FdPoint? recoilUnitVecOverride = null)
        {
            if (!damager.selfDamage && attacker == actor) return false;
            if (damager.damagerType == DamagerType.cuccoSwarm && actor is Cucco) return false;
            if ((damager.damagerType == DamagerType.bee || damager.damagerType == DamagerType.neutralBee) && actor is not Character) return false;
            if (!actor.CanBeHurtBy(damager, attacker)) return false;
            // Ahead of the ally and invuln checks, since melting does no harm
            if (actor is Character frozen && frozen.IsMeltedBy(damager))
            {
                if (!frozen.CanReceiveHitNow(damager)) return false;
                frozen.world.damageResolver.QueueHit(new PendingHit { victim = frozen, damager = damager, attacker = attacker, melts = true });
                return true;
            }
            if (damager.meltsFrozen && meltGraceTime > 0) return false;
            if (actor is Character victim && attacker != null && attacker != victim && attacker.IsAlliedWith(victim)) return false;
            if (hurtInvulnTime > 0 && !Character.IsHazardDamage(damager.damagerType)) return false;
            if (damager.damageCooldown > 0)
            {
                if (damageCooldowns.ContainsKey(damager.name) && damageCooldowns[damager.name] > 0)
                {
                    damageCooldowns[damager.name]--;
                    return false;
                }
                else
                {
                    damageCooldowns[damager.name] = damager.damageCooldown;
                }
            }
            if (actor is Character chr)
            {
                if (!chr.CanReceiveHitNow(damager)) return false;
                QueueCharacterHit(chr, damager, attacker, attackerAci, recoilUnitVecOverride);
                return true;
            }

            lastAttacker = attacker ?? lastAttacker;
            actor.OnDamageReceived(damager, attacker, attackerAci);
            return true;
        }

        void QueueCharacterHit(Character victim, Damager damager, Character? attacker, ActorColliderInstance? attackerAci, FdPoint? recoilUnitVecOverride)
        {
            // Set now rather than when the hit resolves, so a second flinching hit later this frame is still blocked
            if (victim.GetFinalDamage(damager.damage) > 0)
            {
                if (damager.flinch) hurtInvulnTime = 60;
                else hurtFlashTime = 60;
            }

            FdPoint recoilUnitVec = recoilUnitVecOverride ?? FdPoint.Zero;
            if (recoilUnitVecOverride == null && damager.knockback && attacker != null)
            {
                // Away from the attacker, not the hitbox, so a punch that clips someone still shoves them directly away
                recoilUnitVec = attacker.pos == victim.pos ? Helpers.DirToFdVec(attacker.dir) : attacker.pos.DirToNormalized(victim.pos);
            }
            else if (recoilUnitVecOverride == null && attackerAci != null)
            {
                // Computed now since the attacker's hitbox may have moved or been destroyed by the time the hit resolves
                recoilUnitVec = attackerAci.Value.GetWorldShape().Center().ToFdPoint().DirToNormalized(victim.pos);
            }

            bool isHazard = Character.IsHazardDamage(damager.damagerType);
            victim.world.damageResolver.QueueHit(new PendingHit
            {
                victim = victim,
                damager = damager,
                attacker = attacker,
                recoilUnitVec = recoilUnitVec,
                selfInflicted = isHazard || attacker == null || attacker == victim,
            });
        }

        public override bool BlinksActorOut()
        {
            // Only the flicker stops on death. The invuln itself is left running since gameplay checks rely on it, i.e. not poking a corpse with a charged sword
            if (actor is Character character && character.IsDying()) return false;
            // Per rendered frame, not per step, so the flicker still shows when several steps run per rendered frame.
            // 2 on, 2 off rather than every frame, so a dropped or repeated frame can't keep the actor hidden on screen for a long stretch
            if (hurtInvulnTime > 0 || hurtFlashTime > 0) return Game.frameCount / 2 % 2 != 0;
            return false;
        }
    }
}
