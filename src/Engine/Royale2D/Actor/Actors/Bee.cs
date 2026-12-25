namespace Royale2D
{
    // Wanders like a fairy until a character comes near, then darts in and out at them. A bee released from a bottle
    // belongs to its releaser's alliance: it only goes after enemies, follows its releaser otherwise, and allies can't hurt it
    public class Bee : Actor
    {
        const int LifetimeFrames = 30 * 60;
        const int FadeFrames = 60;
        const int PrimeFrames = 60;
        // Longer for wild bees, so whoever revealed one has time to react before it attacks
        const int WildPrimeFrames = 120;
        const int SpawnInvulnFrames = 20;
        // Longer for wild bees, so slashing at the bush or pot they came out of doesn't kill them right away
        const int WildSpawnInvulnFrames = 60;
        public const int AggroRange = 64;
        const int LeashRange = 112;
        const int EntranceFollowRange = 96;
        const int DartOutDist = 32;
        static readonly Fd PrimeSpeed = Fd.New(0, 50);
        // Between the bottled drift and the dart speeds
        static readonly Fd WanderSpeed = 1;
        static readonly Fd DartInSpeed = 2;
        static readonly Fd DartOutSpeed = Fd.New(1, 50);
        static readonly Fd WildPrimeSpeed = Fd.New(0, 75);

        public bool isDead;
        public readonly Character? owner;
        Anim? enemyExplosion;
        int time;
        FdPoint primeDir;
        FdPoint prevPos;
        FdPoint lastMove;
        FdPoint fadeVel;
        Character? target;
        bool dartingIn;
        FdPoint dartOffset;
        // Set while flying to where its owner went through an entrance, to follow them out the other side
        FdPoint? entrancePos;
        WorldSection? entranceExitSection;
        FdPoint entranceExitPos;

        public ColliderComponent colliderComponent;
        DamagerComponent damagerComponent;
        DamagableComponent damagableComponent;
        WanderComponent wanderComponent;
        ShadowComponent shadowComponent;

        bool isWild => owner == null;
        bool isPriming => time <= (isWild ? WildPrimeFrames : PrimeFrames);
        // A bottled bee drifts out slowly in a straight line, while a wild one wanders slower until it primes
        bool isSlowPriming => isPriming && !isWild;
        bool isFading => time >= LifetimeFrames;
        bool isSpawnInvuln => time <= (owner == null ? WildSpawnInvulnFrames : SpawnInvulnFrames);

        public Bee(WorldSection section, FdPoint pos, Character? owner, FdPoint? initDir = null) : base(section, pos, "bee")
        {
            this.owner = owner;
            colliderComponent = AddComponent(new ColliderComponent(this, true, true, true));
            shadowComponent = AddComponent(new ShadowComponent(this, ShadowType.Small));
            AddComponent(new ZComponent(this, 9));
            damagerComponent = AddComponent(new DamagerComponent(this, owner != null ? DamagerType.bee : DamagerType.neutralBee, owner));
            damagableComponent = AddComponent(new DamagableComponent(this));
            // PreUpdate sets these each frame, but a bee spawned mid-frame (i.e. from a bush cut by a spin) can still be hit before its first one
            damagerComponent.disabled = true;
            damagableComponent.disabled = true;
            wanderComponent = AddComponent(new WanderComponent(this, colliderComponent, speed: owner == null ? WildPrimeSpeed : WanderSpeed, maxStrayDist: 20, initDir: initDir));

            if (initDir?.IsNonZero() == true)
            {
                primeDir = initDir.Value.Normalized();
            }
            else
            {
                Fd angle = rng.RandomRange(0, 359);
                primeDir = new FdPoint(NetcodeSafeMath.CosD(angle), NetcodeSafeMath.SinD(angle));
            }
            prevPos = pos;
            lastMove = primeDir;
        }

        public override bool CanBeHurtBy(Damager damager, Character? attacker)
        {
            return CanBeHurtBy(attacker);
        }

        public bool CanBeHurtBy(Character? attacker)
        {
            return owner == null || attacker == null || (attacker != owner && !attacker.IsAlliedWith(owner));
        }

        public bool IsHittable()
        {
            return !isDead && !isDestroyed && !isSpawnInvuln;
        }
        public override void PreUpdate()
        {
            base.PreUpdate();
            time++;

            if (pos != prevPos) lastMove = pos - prevPos;
            prevPos = pos;

            bool canAct = !isDead && !isPriming && !isFading;
            // An enemy coming near cuts the trip short, like it would interrupt following the owner
            if (entrancePos != null && (isDead || isFading || !IsOwnerAtEntranceExit() || (canAct && FindTarget() != null)))
            {
                EndEntranceFollow();
            }

            if (canAct && entrancePos == null)
            {
                UpdateTarget();
            }
            else
            {
                target = null;
            }

            damagerComponent.disabled = !canAct;
            // Briefly unhittable on spawn, so cutting the bush doesn't also kill the bee inside
            damagableComponent.disabled = isDead || isSpawnInvuln;
            wanderComponent.disabled = isDead || isFading || isSlowPriming || target != null || entrancePos != null;
            // A wild bee wanders slower while priming, so whoever revealed it has time to get away
            wanderComponent.speed = isWild && isPriming ? WildPrimeSpeed : WanderSpeed;
            // Flies over walls except when wandering, so it can't get stuck chasing someone or flying off
            colliderComponent.disableWallCollider = wanderComponent.disabled;
        }

        public override void Update()
        {
            base.Update();

            if (isDead)
            {
                UpdateDeath();
                return;
            }

            PlaySound("bee", dontPlayIfExists: true, owner: this);

            if (isFading)
            {
                UpdateFade();
            }
            else if (entrancePos is FdPoint dest)
            {
                FlyToEntrance(dest);
            }
            else if (isSlowPriming)
            {
                Move(primeDir * PrimeSpeed);
            }
            else if (target != null)
            {
                Harass(target);
            }
        }

        // The buzz is over a second long, so it would keep going after the bee is killed, caught or gone
        public void StopBuzz()
        {
            world.soundManager.StopSounds(this);
        }

        void UpdateDeath()
        {
            StopBuzz();
            frameSpeed = 0;
            colliderComponent.disabled = true;
            if (enemyExplosion == null)
            {
                enemyExplosion = new Anim(this, GetRenderPos(), "enemy_explosion", new AnimOptions { soundName = "enemy dies" });
                enemyExplosion.zLayerOffset = ZIndex.LayerOffsetActorAbove;
            }
            else if (enemyExplosion.frameIndex > 4 || enemyExplosion.isDestroyed)
            {
                DestroySelf();
            }
        }

        // Flies off in a fixed direction while fading out
        void UpdateFade()
        {
            int fadeTime = time - LifetimeFrames;
            if (fadeTime == 0)
            {
                fadeVel = (lastMove.IsZero() ? new FdPoint(xDir, 0) : lastMove.Normalized()) * WanderSpeed;
            }
            Move(fadeVel);
            alpha = 1 - (fadeTime / (float)FadeFrames);
            // Shadows can't fade, so it goes halfway through rather than staying solid until the bee vanishes
            if (fadeTime >= FadeFrames / 2) shadowComponent.disabled = true;
            if (fadeTime >= FadeFrames)
            {
                StopBuzz();
                DestroySelf();
            }
        }

        void UpdateTarget()
        {
            Character? prevTarget = target;
            if (target != null && (target == owner ? !CanFollowOwner() : (!CanHarass(target) || pos.DistanceTo(target.GetCenterPos()) > LeashRange)))
            {
                target = null;
            }

            if (target == null || target == owner)
            {
                Character? enemy = FindTarget();
                if (enemy != null) target = enemy;
                else if (target == null && CanFollowOwner()) target = owner;
            }

            if (target != prevTarget && target != null)
            {
                dartingIn = true;
                dartOffset = FdPoint.Zero;
            }
            else if (target == null && prevTarget != null)
            {
                wanderComponent.origin = pos;
                wanderComponent.SetNextMovePos();
            }
        }

        Character? FindTarget()
        {
            Character? best = null;
            Fd bestDist = 0;
            foreach (Character character in world.characters)
            {
                if (!IsEnemy(character) || !CanHarass(character)) continue;
                Fd dist = pos.DistanceTo(character.GetCenterPos());
                if (dist > AggroRange) continue;
                if (best == null || dist < bestDist)
                {
                    best = character;
                    bestDist = dist;
                }
            }
            return best;
        }

        // Not anyone others can't see, or the bee would give them away. Bush hiders are the exception: bees rat them out by design
        bool CanHarass(Character character)
        {
            return !character.isDestroyed && character.section == section && !character.IsDying() && !character.magicCapeOn
                && (character.charState.visible || character.IsHiddenInBush())
                // A dodge roll's intangibility is too brief to lose interest over. Its stings just miss
                && (!character.charState.IsIntangible() || character.charState is RollState);
        }

        // A released bee buzzes around its releaser while no enemy is near, unless that would give away their hiding bush
        bool CanFollowOwner()
        {
            return owner != null && CanHarass(owner) && !owner.IsHiddenInBush();
        }

        // A nearby bee that isn't attacking flies to where its owner went in, then comes out where they came out
        public void TryFollowOwnerThroughEntrance(Character character, FdPoint ownerEnterPos, WorldSection exitSection, FdPoint exitPos)
        {
            bool isAttacking = target != null && target != owner;
            if (owner != character || isDead || isDestroyed || isFading || isAttacking || pos.DistanceTo(ownerEnterPos) > EntranceFollowRange) return;

            entrancePos = ownerEnterPos;
            entranceExitSection = exitSection;
            entranceExitPos = exitPos;
        }

        bool IsOwnerAtEntranceExit()
        {
            return owner != null && !owner.isDestroyed && !owner.IsDying() && owner.section == entranceExitSection;
        }

        void FlyToEntrance(FdPoint dest)
        {
            FdPoint toDest = dest - pos;
            if (toDest.Magnitude() > DartInSpeed)
            {
                Move(toDest.Normalized() * DartInSpeed);
                return;
            }

            section.RemoveActor(this);
            pos = entranceExitPos;
            prevPos = pos;
            entranceExitSection!.AddActor(this);
            EndEntranceFollow();
        }

        void EndEntranceFollow()
        {
            entrancePos = null;
            entranceExitSection = null;
            wanderComponent.origin = pos;
            wanderComponent.SetNextMovePos();
        }

        bool IsEnemy(Character character)
        {
            return owner == null || (character != owner && !character.IsAlliedWith(owner));
        }

        // Darts into the target, then back out to a random spot around it, and repeats
        void Harass(Character target)
        {
            FdPoint dest = target.GetCenterPos() + dartOffset;
            Fd speed = dartingIn ? DartInSpeed : DartOutSpeed;
            FdPoint toDest = dest - pos;
            if (toDest.Magnitude() <= speed)
            {
                Move(toDest);
                ToggleDart();
            }
            else
            {
                Move(toDest.Normalized() * speed);
            }
        }

        void ToggleDart()
        {
            dartingIn = !dartingIn;
            if (dartingIn)
            {
                dartOffset = FdPoint.Zero;
            }
            else
            {
                Fd angle = rng.RandomRange(0, 359);
                dartOffset = new FdPoint(NetcodeSafeMath.CosD(angle), NetcodeSafeMath.SinD(angle)) * DartOutDist;
            }
        }

        void Move(FdPoint amount)
        {
            IncPos(amount);
            if (amount.x < 0) xDir = -1;
            else if (amount.x > 0) xDir = 1;
        }

        public override void OnDamageReceived(Damager damager, Character? attacker, ActorColliderInstance? attackerAci)
        {
            isDead = true;
        }

        public static void OnUseBottledBee(Character character)
        {
            FdPoint pos = character.GetCenterPos() + character.directionComponent.ForwardFdVec(12);
            new Bee(character.section, pos, character);
        }
    }
}
