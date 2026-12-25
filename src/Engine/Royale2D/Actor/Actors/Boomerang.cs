namespace Royale2D
{
    public class Boomerang : Actor
    {
        const int Speed = 3;
        const int MagicSpeed = 4;
        static readonly Fd ReturnAccel = Fd.New(0.075f);
        static readonly Fd MinOutboundSpeed = Fd.New(0, 50);

        public VelComponent velComponent;
        public Character owner;
        public InventoryItem item;
        public bool isMagical;
        public FdPoint returnDir;
        public bool returnToThrower;
        public bool reversedDir = false;
        public Actor? fetchedActor;
        readonly Fd maxSpeed;

        public ColliderComponent colliderComponent;
        public DamagerComponent damagerComponent;

        public Boomerang(Character owner, InventoryItem item, FdPoint unitVel, bool isMagical) :
            base(owner, owner.pos, isMagical ? "boomerang_throw_red" : "boomerang_throw")
        {
            this.owner = owner;
            this.item = item;
            this.isMagical = isMagical;

            int speed = isMagical ? MagicSpeed : Speed;
            // if (!isMagical) shader = Global.shaders["replaceRedBlue"];

            maxSpeed = speed;
            FdPoint vel = unitVel * speed;
            returnDir = (vel * -1).Normalized();

            colliderComponent = AddComponent(new ColliderComponent(this, false, true));
            // Turning back stops it from hitting walls, which must not affect others in flight
            colliderComponent.UnshareColliders();
            colliderComponent.ChangeMoveStrategy(new ProjMoveStrategy(colliderComponent, Debug.main?.projFlyAboveOffLedges == true));
            damagerComponent = AddComponent(new DamagerComponent(this, DamagerType.boomerang, owner));
            velComponent = AddComponent(new VelComponent(this, vel));
            AddComponent(new ShieldableComponent(this, owner, false, velComponent));
        }

        // How far it flies out before turning back, if it doesn't hit anything
        public static int GetMaxTravelDistance(bool isMagical)
        {
            return GetOutboundDistance(isMagical ? MagicSpeed : Speed);
        }

        static int GetOutboundDistance(Fd speed)
        {
            Fd distance = 0;
            while (speed >= MinOutboundSpeed)
            {
                distance += speed;
                speed -= ReturnAccel;
            }
            return distance.intVal;
        }

        public override void Update()
        {
            base.Update();
            if (fetchedActor != null)
            {
                fetchedActor.pos = pos;
            }

            FdPoint ownerPos = owner.GetRenderPos();
            if (reversedDir && pos.DistanceTo(ownerPos) < 5)
            {
                OnReturn();
                return;
            }
            if (reversedDir)
            {
                // Speed up while homing rather than keep adding returnDir, which slows it to a standstill once the owner is past it
                Fd speed = Fd.Min(velComponent.vel.Magnitude() + Fd.New(0.075f), maxSpeed);
                velComponent.vel = pos.DirToNormalized(ownerPos) * speed;
            }
            else
            {
                velComponent.vel += returnDir * ReturnAccel;
                if (velComponent.vel.Magnitude() < MinOutboundSpeed)
                {
                    Reverse();
                }
            }

            PlaySound("boomerang", true);
        }

        // The rest of the way out, since walls turn it back, then the way back to the owner
        public override void AddBotDanger(BotDangerZones botDangerZones)
        {
            IntRect hitbox = colliderComponent.GetColliderBoundingRect();
            IntRect rect;
            if (!reversedDir)
            {
                rect = BotDangerZones.GetSweptRect(this, hitbox, velComponent.vel, GetOutboundDistance(velComponent.vel.Magnitude()), true);
            }
            else
            {
                FdPoint ownerPos = owner.GetRenderPos();
                rect = BotDangerZones.GetSweptRect(this, hitbox, ownerPos - pos, pos.DistanceTo(ownerPos).intVal, false);
            }
            botDangerZones.Add(rect, damagerComponent);
        }

        public override void RenderUpdate()
        {
            base.RenderUpdate();
            if (isMagical)
            {
                SparkleParticle.SpawnTrail(this, "sword_sparkle", 5);
            }
        }

        public override void OnDamageDealt()
        {
            base.OnDamageDealt();
            Reverse();
        }

        public override void OnActorCollision(ActorCollision collision)
        {
            base.OnActorCollision(collision);

            Actor actor = collision.other.actor;
            if (actor is Character && actor == owner && reversedDir)
            {
                OnReturn();
            }
            else if (!reversedDir && actor is Collectable
                && Fetching.CanFetch(owner, this, damagerComponent, actor, velComponent.vel, GetOutboundDistance(velComponent.vel.Magnitude())))
            {
                Reverse();
                fetchedActor = actor;
            }
        }

        public override void OnTileCollision(TileCollision collision)
        {
            base.OnTileCollision(collision);
            if (!reversedDir && !collision.other.tileInstance.IsLedge())
            {
                Reverse();
                new Anim(this, pos, "particle_hookshot");
                PlaySound("tink");
            }
        }

        public void Reverse()
        {
            reversedDir = true;
            foreach (Collider c in colliderComponent.globalColliders)
            {
                c.isWallCollider = false;
            }
        }

        // Never destroyed by a block, even on the way back, so it always returns
        public override void OnShieldBlock()
        {
            if (!reversedDir)
            {
                Reverse();
            }
        }

        public void OnReturn()
        {
            owner.boomerangs.Remove(this);
            if (fetchedActor != null)
            {
                fetchedActor.pos = owner.pos;
            }
            DestroySelf();
        }
    }
}
