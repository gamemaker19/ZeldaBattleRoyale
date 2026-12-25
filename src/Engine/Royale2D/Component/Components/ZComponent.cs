using Shared;

namespace Royale2D
{
    public class ZComponent : Component
    {
        public static readonly Fd Gravity = -Fd.New(0, 10);
        public static readonly Fd FallThroughStartZ = Fd.New(130, 0); // matches the drop height LandState uses for the character

        public Fd z;  // Higher/positive z = higher, above ground
        public Fd zVel;
        public Fd zAcc;
        public bool useGravity;
        public bool bounce;
        public bool bouncedGround;
        int time;
        bool playLandSound;
        Fd? customGravity;
        public bool useZForWallCollisions;
        // Every collider stays on the ground under it, whatever its height
        public bool collidesAtGround;
        // Once landed, slides downhill while touching a slope tile
        public bool slidesDownSlopes;
        static readonly Fd SlopeSlideSpeed = Fd.New(0, 15);

        public ZComponent(Actor actor, Fd startZ = default, bool useGravity = false, bool bounce = false, Fd zVel = default, Fd zAcc = default, bool playLandSound = false, Fd? customGravity = null) : base(actor)
        {
            this.actor = actor;
            this.z = startZ;
            this.zVel = zVel;
            this.zAcc = zAcc;
            this.useGravity = useGravity;
            this.bounce = bounce;
            this.playLandSound = playLandSound;
            this.customGravity = customGravity;
        }

        public override void Update()
        {
            base.Update();

            // This covers cases like planting a bomb right into the water
            if (!useGravity)
            {
                if (time == 3) CheckGroundHazards();
                time++;
            }

            MoveZAndGetDelta();

            if (slidesDownSlopes && !useGravity && HasLanded())
            {
                SlideDownSlope();
            }
        }

        // Moves pos directly since slope tiles are solid, so a collider move would just be blocked by the slope itself
        void SlideDownSlope()
        {
            if (actor.GetComponent<ColliderComponent>() is not ColliderComponent cc) return;
            IntPoint slopeDir = cc.GetTouchingSlopeDir();
            if (slopeDir.IsZero()) return;
            actor.pos += slopeDir.ToFdPoint().Normalized() * SlopeSlideSpeed;
        }

        public Fd GetZAcc()
        {
            return useGravity ? (customGravity ?? Gravity) : zAcc;
        }

        public override FdPoint GetRenderOffset()
        {
            return new FdPoint(0, -z);
        }

        public Fd MoveZAndGetDelta()
        {
            Fd prevZ = z;
            
            zVel += GetZAcc();
            z += zVel;
            var velComponent = actor.GetComponent<VelComponent>();

            if (useGravity)
            {
                // Fell and hit the ground
                if (prevZ > 0 && z <= 0)
                {
                    if (actor.TryInterceptLand())
                    {
                        return z - prevZ;
                    }

                    if (TryFallThroughPitEntrance())
                    {
                        return z - prevZ;
                    }

                    if (!CheckDestroyOnLand())
                    {
                        actor.OnLand();
                        if (playLandSound)
                        {
                            var cc = actor.GetComponent<ColliderComponent>();
                            if (cc?.IsInTileWithTag(TileTag.ShallowWater) == true)
                            {
                                actor.PlaySound("walk water");
                            }
                            else
                            {
                                actor.PlaySound("land");
                            }
                        }
                    }

                    if (bounce && !bouncedGround)
                    {
                        bouncedGround = true;
                        var wc = GetComponent<WadeComponent>();

                        // Landing on a wadable area, like tall grass or shallow water, should not bounce
                        if (!string.IsNullOrEmpty(wc?.GetWadeSpriteName()))
                        {
                            z = 0;
                            zVel = 0;
                            if (velComponent != null) velComponent.vel = FdPoint.Zero;
                        }
                        // This is the first bounce up
                        else
                        {
                            z = 1;
                            zVel /= -2;
                            if (velComponent != null) velComponent.vel *= Fd.New(0, 75);
                        }
                    }
                    // Don't bounce more than once, this is the last landing
                    else
                    {
                        z = 0;
                        zVel = 0;
                        if (velComponent != null) velComponent.vel = FdPoint.Zero;
                        useGravity = false;
                        // Back on the ground, so drop the one layer up rendering it may have picked up passing over a ledge
                        actor.renderOneLayerUp = false;
                    }
                }
                // Was already on ground to begin with
                else if (prevZ == 0 && z <= 0)
                {
                    z = 0;
                    zVel = 0;
                    useGravity = false;
                    if (velComponent != null) velComponent.vel = FdPoint.Zero;
                }
            }

            return z - prevZ;
        }

        // For an actor already on the ground, which never gets a landing to check this
        public void CheckGroundHazards()
        {
            if (!TryFallThroughPitEntrance()) CheckDestroyOnLand();
        }

        private bool CheckDestroyOnLand()
        {
            var cc = actor.GetComponent<ColliderComponent>();
            if (cc != null && actor is not Character)
            {
                if (cc.IsInTileWithTag(TileTag.Water, out TileData? waterTile))
                {
                    actor.PlaySound("walk water");
                    string splashSpriteName = Assets.GetTileSpriteName("splash_object", waterTile);
                    new Anim(actor, actor.pos, splashSpriteName);
                    Fish.TrySpawnFromThrow(actor, splashSpriteName);
                    actor.DestroySelf();
                    return true;
                }
                else if (cc.IsInTileWithTag(TileTag.Pit))
                {
                    actor.DestroySelf();
                    return true;
                }
            }
            return false;
        }

        // Non-Character actors landing on a pit tile covered by a "fall" entrance drop into the linked map
        // section instead of being destroyed, re-falling from above there just like the character does
        private bool TryFallThroughPitEntrance()
        {
            if (actor is Character) return false;

            var cc = actor.GetComponent<ColliderComponent>();
            if (cc == null || !cc.IsInTileWithTag(TileTag.Pit)) return false;

            Entrance? entrance = actor.world.entranceSystem.GetCollidingEntrance(cc);
            if (entrance == null || !entrance.fall || entrance.linkedEntrance == null) return false;
            Entrance linkedEntrance = entrance.linkedEntrance;

            actor.FallToLinkedSection(entrance, linkedEntrance);

            var velComponent = actor.GetComponent<VelComponent>();
            if (velComponent != null) velComponent.vel = FdPoint.Zero;

            z = FallThroughStartZ;
            zVel = default;
            useGravity = true;
            actor.renderAirborneAbove = true;
            actor.renderOneLayerUp = false;

            // Bounce once on arrival unless the actor breaks/shatters on any contact (e.g. lifted rocks/pots/bushes/signs)
            var liftable = actor.GetComponent<LiftableComponent>();
            if (liftable == null || !liftable.destroyOnContact)
            {
                bounce = true;
                bouncedGround = false;
            }

            return true;
        }

        public bool HasLanded()
        {
            return zVel <= 0 && z <= 0;
        }

        public bool IsRising()
        {
            return zVel > 0;
        }

        public void ResetBounce()
        {
            bouncedGround = false;
        }
    }
}
