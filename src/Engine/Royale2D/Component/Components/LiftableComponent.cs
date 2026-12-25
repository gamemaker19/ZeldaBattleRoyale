using Shared;

namespace Royale2D
{
    public class LiftableComponent : Component
    {
        public Fd throwSpeedForward;
        public Fd throwSpeedUp;    // "Up" as in the z direction, not the y direction
        public bool isHeavy;
        public bool needsGlove;
        public bool destroyOnContact;
        string fadeSpriteName = "";
        string fadeSoundName = "";
        public bool isLifted;
        public bool isThrown;
        // Falling after an interrupted carry. Unlike a throw it's harmless, but it still can't be lifted until it lands
        public bool isDropped;
        public FdPoint? customThrowVel;
        public bool flyOverProjFlyOverTiles = true;   // When thrown, like other projectiles
        public Character? lastThrower;
        ZComponent zComponent;
        VelComponent velComponent;
        ColliderComponent colliderComponent;
        // For ones that move on their own after landing (i.e. cuccos), which could otherwise land inside a wall after bouncing off it
        // and walk out its far side. Lands back at the last spot in the throw before the ground under it first touched a wall instead
        public bool landOutsideWalls;
        FdPoint lastClearGroundPos;
        // Stops tracking at the first wall, since it can sink into a wall before it bounces and pass clean through a thin one
        bool groundTouchedWall;
        const int MaxGroundNudge = 4;
        const int MaxLandingSnapBack = 24;
        static readonly FdPoint[] NudgeDirs = [new FdPoint(0, 1), new FdPoint(0, -1), new FdPoint(1, 0), new FdPoint(-1, 0)];
        readonly NoAllocList<TileCollision> tileCollisions = new(8);
        // It starts over the thrower's head, so thrown down it'd hit foes standing behind them. It can't hurt until it's clear
        const int DamagerDelayDistance = 0;
        public const int DownThrowDamagerDelayDistance = 16;
        bool damagerDelayed;
        int damagerDelayDistance;
        FdPoint throwStartPos;

        public bool CanDamage => isThrown && !damagerDelayed;

        public LiftableComponent(
            Actor actor, 
            ZComponent zComponent, 
            VelComponent velComponent,
            ColliderComponent colliderComponent,
            Fd throwSpeed, 
            Fd throwSpeedUp,
            bool destroyOnContact,
            bool isHeavy,
            string fadeSpriteName = "",
            string fadeSoundName = "") : base(actor)
        {
            this.zComponent = zComponent;
            this.velComponent = velComponent;
            this.colliderComponent = colliderComponent;
            this.throwSpeedForward = throwSpeed;
            this.throwSpeedUp = throwSpeedUp;
            this.destroyOnContact = destroyOnContact;
            this.isHeavy = isHeavy;
            this.fadeSpriteName = fadeSpriteName;
            this.fadeSoundName = fadeSoundName;
        }

        public override void Update()
        {
            base.Update();
            // The cliff face under a ledge isn't a wall it has to stay in front of, so keep tracking to the ground below. Otherwise the last clear
            // spot stays on top of the ledge, and landing in a wall past the cliff's base (i.e. a bush) sends it back up there
            if (IsOverLedgeDrop()) groundTouchedWall = false;
            if (landOutsideWalls && isThrown && !groundTouchedWall)
            {
                if (!IsGroundInWall()) lastClearGroundPos = actor.pos;
                else if (!IsOverLedgeDrop()) groundTouchedWall = true;
            }
            if (isThrown && damagerDelayed && (actor.pos - throwStartPos).Magnitude() >= damagerDelayDistance)
            {
                damagerDelayed = false;
                actor.EnableComponent<DamagerComponent>();
            }
            if ((isThrown || isDropped) && zComponent.HasLanded())
            {
                isThrown = false;
                isDropped = false;
                damagerDelayed = false;
            }
        }

        public bool CanBeLifted()
        {
            return !isLifted && !isThrown && !isDropped;
        }

        public void Lift()
        {
            isLifted = true;

            zComponent.useGravity = false;
            zComponent.ResetBounce();
            colliderComponent.disabled = true;

            actor.DisableComponent<WadeComponent>();
            actor.DisableComponent<ShadowComponent>();
        }

        // For when carrying is interrupted (i.e. hurt, killed, falling) rather than a deliberate throw. Falls straight down from where
        // it's held to the carrier's ground position, harmlessly. A throw's height math assumes the object is held above that ground
        // position, which isn't true mid ledge jump or during the lift animation, and sent auto-throws flying much too far
        public void Drop(Character character)
        {
            isLifted = false;
            isDropped = true;
            character.parentComponent.RemoveChild(actor, false);
            colliderComponent.disabled = false;
            actor.renderOneLayerUp = false;
            actor.zLayerOffset = ZIndex.LayerOffsetActor;

            zComponent.useGravity = true;
            zComponent.zVel = 0;
            zComponent.useZForWallCollisions = false;
            zComponent.z = Fd.Max(0, character.pos.y - actor.pos.y);
            actor.pos.y += zComponent.z;
            // Interrupted before being raised (i.e. early in the lift anim) leaves it at z = 0, which ZComponent treats as already grounded
            // and never lands, so it'd never get destroyed. Keep it barely airborne so it always goes through a real landing
            zComponent.z = Fd.Max(zComponent.z, Fd.New(0, 1));
            velComponent.vel = FdPoint.Zero;

            actor.EnableComponent<WadeComponent>();
            actor.EnableComponent<ShadowComponent>();
        }

        public void Throw(Character character, IntPoint unitDir)
        {
            isLifted = false;
            isThrown = true;

            lastThrower = character;
            actor.PlaySound("throw");
            character.parentComponent.RemoveChild(actor, false);
            colliderComponent.disabled = false;
            actor.renderOneLayerUp = false;
            var projMoveStrategy = new ProjMoveStrategy(colliderComponent);
            colliderComponent.ChangeMoveStrategy(projMoveStrategy);
            if (!flyOverProjFlyOverTiles) colliderComponent.ignoreProjFlyOverTiles = false;

            zComponent.useGravity = true;      
            zComponent.zVel = throwSpeedUp;
            zComponent.z = character.pos.y - actor.pos.y;

            actor.pos.y += zComponent.z;
            groundTouchedWall = false;

            zComponent.useZForWallCollisions = UsesZForWallCollisions(unitDir.y);
            // A cucco's ground collider pokes past the thrower's, so thrown by someone against a wall it started overlapping it.
            // It ignores walls until clear of them, which it never was flying along that wall, so it passed through the walls ahead
            if (landOutsideWalls) TryNudgeGroundOutOfWall();
            lastClearGroundPos = actor.pos;
            if (unitDir.y >= 0)
            {
                projMoveStrategy.CheckHitWallLastFrame();
            }

            velComponent.vel = new FdPoint(throwSpeedForward * unitDir.x, throwSpeedForward * unitDir.y);

            damagerDelayDistance = unitDir.y > 0 ? DownThrowDamagerDelayDistance : DamagerDelayDistance;
            damagerDelayed = damagerDelayDistance > 0;
            throwStartPos = actor.pos;
            if (!damagerDelayed) actor.EnableComponent<DamagerComponent>();
            actor.EnableComponent<WadeComponent>();
            actor.EnableComponent<ShadowComponent>();

            // Thrown up, it starts at its held position above the thrower's head, which can already be past a wall the thrower is pressed against.
            // It bounces back from the thrower's side instead (or breaks there), colliding at the shadow since the drawn position is past the wall
            if (unitDir.y < 0 && projMoveStrategy.HitsWallBelow(zComponent.z, velComponent.vel))
            {
                zComponent.useZForWallCollisions = false;
                projMoveStrategy.BounceBack();
                projMoveStrategy.CheckHitWallLastFrame();
                CheckDestroy();
            }
        }

        // Launched off the ground (i.e. dashed or rolled into), flying and hurting like a throw
        public void Knock(Character character, FdPoint vel, Fd zVel)
        {
            isThrown = true;
            lastThrower = character;
            actor.PlaySound("throw");
            colliderComponent.ChangeMoveStrategy(new ProjMoveStrategy(colliderComponent));
            if (!flyOverProjFlyOverTiles) colliderComponent.ignoreProjFlyOverTiles = false;

            zComponent.useGravity = true;
            zComponent.ResetBounce();
            zComponent.zVel = zVel;
            zComponent.useZForWallCollisions = UsesZForWallCollisions(vel.y.sign);
            lastClearGroundPos = actor.pos;
            groundTouchedWall = false;

            velComponent.vel = vel;
            damagerDelayed = false;
            actor.EnableComponent<DamagerComponent>();
        }

        // Breakables collide with walls at the drawn position so they break where they visibly hit. Ones that bounce instead
        // (i.e. bombs, somaria blocks) collide at the shadow when thrown sideways. Ones that land outside walls (cuccos) always collide
        // at the shadow, so the walls they bounce off are the ones their ground is tracked against
        bool UsesZForWallCollisions(int yDir) => !landOutsideWalls && (destroyOnContact || yDir != 0);

        public void OnLiftAnimDone()
        {
            actor.zLayerOffset = ZIndex.LayerOffsetActorAbove;
        }

        public override void OnLand()
        {
            actor.zLayerOffset = ZIndex.LayerOffsetActor;
            // Landing on the cliff face under a ledge is fine, it makes its own way down from there. A last clear spot further back than a
            // bounce could carry it means tracking went wrong, and drifting out of the wall from here beats teleporting
            if (landOutsideWalls && isThrown && !IsOverLedgeDrop() && IsGroundInWall() && (actor.pos - lastClearGroundPos).Magnitude() <= MaxLandingSnapBack)
            {
                actor.pos = lastClearGroundPos;
            }
            CheckDestroy();
        }

        bool IsOverLedgeDrop() => colliderComponent.projMoveStrategy?.isOverLedgeDrop == true;

        void TryNudgeGroundOutOfWall()
        {
            if (!IsGroundInWall()) return;
            for (int dist = 1; dist <= MaxGroundNudge; dist++)
            {
                foreach (FdPoint dir in NudgeDirs)
                {
                    FdPoint offset = dir * dist;
                    if (IsGroundInWall(offset)) continue;
                    actor.pos += offset;
                    return;
                }
            }
        }

        // Whether its wall collider would overlap a wall (not a ledge) once on the ground
        bool IsGroundInWall(FdPoint offset = default)
        {
            using var tileCollisionsContext = tileCollisions.Use();
            List<TileCollision> tileCollisionsResults = tileCollisionsContext.list;
            FdPoint groundOffset = offset + (zComponent.useZForWallCollisions ? new FdPoint(0, zComponent.z) : FdPoint.Zero);
            colliderComponent.GetMainTileCollisions(tileCollisionsResults, groundOffset);
            foreach (TileCollision tileCollision in tileCollisionsResults)
            {
                if (!tileCollision.other.tileInstance.IsLedge()) return true;
            }
            return false;
        }

        public override void OnDamageDealt()
        {
            CheckDestroy();
        }

        public override void OnTileCollision(TileCollision collision)
        {
            CheckDestroy();
        }

        public void CheckDestroy()
        {
            if (!destroyOnContact)
            {
                return;
            }

            if (isHeavy)
            {
                DestroyInGrid();
            }
            else
            {
                actor.DestroySelf(fadeSpriteName, fadeSoundName);
            }
        }

        void DestroyInGrid()
        {
            actor.DestroySelf(() =>
            {
                if (fadeSpriteName == "")
                {
                    return;
                }

                Anim.CreateBreakGrid(actor, actor.GetRenderPos(), fadeSpriteName, fadeSoundName, actor.GetComponent<DirectionComponent>()?.direction);
            });
        }
    }
}
