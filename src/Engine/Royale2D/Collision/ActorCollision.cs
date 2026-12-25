namespace Royale2D
{
    public struct ActorCollision
    {
        const int OverlapNudgeThreshold = 5;

        public ActorColliderInstance mine;
        public ActorColliderInstance other;
        public long sqeuDistance;
        public string debugString = "";
        public bool filtered;
        // IsBlock and IsHit, cached by ColliderComponent.ResolveBlocksVsHits for its nested loops. Only valid there
        public bool cachedIsBlock;
        public bool cachedIsHit;

        public ActorCollision(ActorColliderInstance mine, ActorColliderInstance other)
        {
            this.mine = mine;
            this.other = other;

            sqeuDistance = mine.collider.shape.SqeuDistanceTo(other.collider.shape);

#if DEBUG
            // This can change as time goes on due to references to actors. To make it static and represent the collision as it happened frozen in time, need to set the string in ctor
            // debugString = "Mine: " + mine.GetWorldShape().ToString() + "\n" + "Theirs: " + other.GetWorldShape().ToString();
            //debugString = "Mine: " + mine.debugString + ",Theirs:" + other.debugString;
#endif
        }

        public FdPoint GetIntersectCenter()
        {
            IntShape myShape = mine.collider.GetActorWorldShape(mine.actor);
            IntShape otherShape = other.collider.GetActorWorldShape(other.actor);

            if (myShape.IsRect() && otherShape.IsRect())
            {
                return MySpatial.GetRectIntersectCenter(myShape.GetRect(), otherShape.GetRect()).ToFdPoint();
            }
            return FdPoint.Zero;
        }

        public NudgeData GetNudgeData(FdPoint originalMoveAmount)
        {
            IntPoint nudgeDir = IntPoint.Zero;
            bool splitXY = false;
            bool isDiagOnRect = false;
            bool useSpeedOfOne = false;

            if (!BlockMovement())
            {
                return new NudgeData(nudgeDir, splitXY, 0, false, isDiagOnRect, false, useSpeedOfOne);
            }

            IntShape myShape = mine.GetWorldShape();
            IntShape otherShape = other.GetWorldShape();
            if (!myShape.IsRect() || !otherShape.IsRect())
            {
                return new NudgeData(nudgeDir, splitXY, 0, false, isDiagOnRect, false, useSpeedOfOne);
            }

            if (originalMoveAmount.x != 0 && originalMoveAmount.y != 0)
            {
                nudgeDir = new IntPoint(originalMoveAmount.x.sign, originalMoveAmount.y.sign);
                splitXY = true;
                isDiagOnRect = true;
            }
            else
            {
                int overlapX = myShape.GetOverlapX(otherShape);
                int overlapY = myShape.GetOverlapY(otherShape);
                IntPoint myCenter = myShape.Center();
                IntPoint otherCenter = otherShape.Center();

                if (overlapX >= 0 && overlapX <= OverlapNudgeThreshold && originalMoveAmount.x == 0 && originalMoveAmount.y != 0)
                {
                    nudgeDir.x = myCenter.x < otherCenter.x ? -1 : 1;
                    useSpeedOfOne = true;
                }
                else if (overlapY >= 0 && overlapY <= OverlapNudgeThreshold && originalMoveAmount.y == 0 && originalMoveAmount.x != 0)
                {
                    nudgeDir.y = myCenter.y < otherCenter.y ? -1 : 1;
                    useSpeedOfOne = true;
                }
            }

            return new NudgeData(nudgeDir, splitXY, 1, false, isDiagOnRect, false, useSpeedOfOne);
        }

        public override string ToString()
        {
            return debugString;
        }

        public bool BlockMovement()
        {
            if (IsAlliedCharacterWallCollision())
            {
                return false;
            }

            if (mine.actor is Character && mine.collider.isWallCollider && other.collider.isWallCollider &&
               (other.actor is Npc || other.actor is ShopItem || (other.actor is CaneBlock block && block.liftableComponent.CanBeLifted())))
            {
                return true;
            }

            if (mine.actor.GetComponent<ShieldableComponent>() is ShieldableComponent sc)
            {
                if (sc.ShieldBlockType(this) > 0)
                {
                    return true;
                }
            }

            return false;
        }

        public bool IsAlliedCharacterWallCollision()
        {
            return mine.actor is Character mineChar &&
                   other.actor is Character otherChar &&
                   mineChar != otherChar &&
                   mine.collider.isWallCollider &&
                   other.collider.isWallCollider &&
                   mineChar.IsAlliedWith(otherChar);
        }

        // A character's sword attack stopped by another character's sword or shield. Whether it beats a hit on the blocker that same frame
        // depends on overlap (see ColliderComponent.SortAndFilterActorCollisions), and once it does it lasts the rest of the attack (see DamagerComponent)
        public bool IsMeleeBlock()
        {
            // Someone already hit can't block, otherwise the swing that hit them could still clash off their shield or sword on a later frame
            if (other.actor is Character defender && defender.damagableComponent.hurtInvulnTime > 0) return false;
            return IsSwordClash() || IsShieldBlock() || IsBodyBlock();
        }

        // A sword hitting the body of a character whose state blocks hits (i.e. frozen), which clangs off like a shield block from any direction
        public bool IsBodyBlock()
        {
            return mine.collider.isDamager && other.collider.isDamagable && other.actor is Character defender && defender.charState.blocksHits &&
                mine.actor is Character attacker && attacker != defender && mine.collider.HasTag("sword");
        }

        // Blocks need the attacking sword and the opposing sword or shield to face each other, see BlockDirTable
        public bool IsSwordClash()
        {
            return IsMeleeBlockPair() && other.collider.HasTag("sword") && mine.actor is Character attacker && other.actor is Character defender &&
                BlockDirTable.FaceEachOther(attacker.GetSwordBlockDir(), defender.GetSwordBlockDir());
        }

        public bool IsShieldBlock()
        {
            if (!IsMeleeBlockPair(allowFist: true) || !other.collider.HasTag("shield") || mine.actor is not Character attacker || other.actor is not Character defender)
            {
                return false;
            }
            BlockDir swordDir = attacker.GetSwordBlockDir();
            // A spin's sword points every way, so it's blocked like a projectile flying from the spinner to the defender
            if (swordDir == BlockDir.Any) return defender.ShieldBlocksTravel(defender.pos - attacker.pos);
            return BlockDirTable.FaceEachOther(swordDir, defender.GetShieldBlockDir());
        }

        // A melee block, or a projectile stopped by a shield. Weighed against hits on the same victim in ColliderComponent.SortAndFilterActorCollisions
        public bool IsBlock()
        {
            if (!other.collider.isBlocker) return false;
            if (IsMeleeBlock()) return true;
            return mine.collider.isBlockable && mine.actor.GetComponent<ShieldableComponent>() is ShieldableComponent sc && sc.ShieldBlockType(this) > 0;
        }

        public bool IsHit()
        {
            return mine.collider.isDamager && IsBodyHit();
        }

        public int GetOverlapArea()
        {
            IntShape myShape = mine.GetWorldShape();
            IntShape otherShape = other.GetWorldShape();
            if (!myShape.IsRect() || !otherShape.IsRect()) return 0;
            return MySpatial.GetIntersectArea(myShape.GetRect(), otherShape.GetRect());
        }

        // Overlap as a share of my own box, in thousandths. Lets a small box's block be weighed fairly against a big box's hit
        public int GetOverlapPermille()
        {
            if (!mine.collider.shape.IsRect()) return 0;
            IntRect myRect = mine.collider.shape.GetRect();
            int myArea = myRect.w * myRect.h;
            return myArea > 0 ? GetOverlapArea() * 1000 / myArea : 0;
        }

        // A sword hitting the hurtbox, or the shield from the side or back. The shield sticks out past the hurtbox,
        // so without this, sword hits that only touch an unblocking shield would do nothing
        public bool IsBodyHit()
        {
            if (other.collider.isDamagable) return !IsBodyBlock();
            return IsMeleeBlockPair(allowFist: true) && other.collider.HasTag("shield") && !IsShieldBlock();
        }

        // Cheap flag checks first, since this runs on every collision a character's attack makes.
        // Punches are blocked by shields but don't clash with swords
        bool IsMeleeBlockPair(bool allowFist = false)
        {
            return mine.collider.isDamager && mine.collider.isBlocker && other.collider.isBlocker &&
                mine.actor is Character && other.actor is Character && mine.actor != other.actor &&
                (mine.collider.HasTag("sword") || (allowFist && mine.collider.HasTag("fist")));
        }

        public bool IsAlliedDamagerCollision()
        {
            if (!mine.collider.isDamager) return false;
            if (other.actor is not Character victim) return false;

            // A character's own damager colliders (sword, hammer) are always theirs, even before an attack state sets the DamagerComponent's attacker
            Character? attacker = mine.actor as Character ?? mine.actor.GetComponent<DamagerComponent>()?.attacker;
            if (attacker == null || attacker == victim || !attacker.IsAlliedWith(victim)) return false;
            if (mine.actor is MagicPowderProj && victim.bunnyComponent.CanAllyPowderUnbunnify() && other.collider.isDamagable) return false;

            bool meltsAlly = victim.charState is FrozenState && other.collider.isDamagable && mine.actor.GetComponent<DamagerComponent>() is DamagerComponent dc && victim.IsMeltedBy(dc.damager);
            return !meltsAlly;
        }

        public int CompareToSort(ActorCollision otherCollision)
        {
            // If two damagers connect at once on the same enemy, such as master sword swing + the sword beam, the one with the higher damage wins
            if (other.actor == otherCollision.other.actor)
            {
                if (mine.actor.GetComponent<DamagerComponent>() is DamagerComponent myDc && otherCollision.mine.actor.GetComponent<DamagerComponent>() is DamagerComponent otherDc)
                {
                    // We actually don't filter here. We want the second collision to still connect (but deal no damage)
                    return myDc.damager.damage.CompareTo(otherDc.damager.damage);
                }
            }
            return 0;
        }

        public bool EqualTo(ActorCollision otherActorCollision)
        {
            return mine.actor == otherActorCollision.mine.actor && 
                   other.actor == otherActorCollision.other.actor &&
                   mine.collider.EqualTo(otherActorCollision.mine.collider) &&
                   other.collider.EqualTo(otherActorCollision.other.collider);
        }
    }
}
