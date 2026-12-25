using Shared;

namespace Royale2D
{
    public class WanderComponent : Component
    {
        ColliderComponent colliderComponent;
        public FdPoint dest;
        public FdPoint origin;
        public int maxStrayDist;
        public int pauseTime;
        public int timeToPause;
        public bool isPaused;
        public int moveDist;
        public Fd speed;
        readonly NoAllocList<TileCollision> tileCollisions = new(8);
        FdPoint posBeforeMove;
        bool movedLastUpdate;

        public FdPoint moveAmount => (dest - actor.pos).Normalized() * speed;

        public WanderComponent(Actor actor, ColliderComponent colliderComponent, Fd? speed = null, int moveDist = 20, int timeToPause = 0, int maxStrayDist = 10000, FdPoint? initDir = null) : base(actor)
        {
            this.moveDist = moveDist;
            this.timeToPause = timeToPause;
            this.maxStrayDist = maxStrayDist;
            this.speed = speed ?? 1;
            this.colliderComponent = colliderComponent;
            origin = actor.pos;

            if (initDir?.IsNonZero() == true)
            {
                SetDest(actor.pos + initDir.Value.Normalized() * moveDist);
            }
            else
            {
                SetNextMovePos();
            }
        }

        public override void Update()
        {
            base.Update();

            if (!isPaused)
            {
                // Blocked without a tile collision, i.e. by an NPC or shop item
                if (movedLastUpdate && actor.pos == posBeforeMove)
                {
                    OnDestReached();
                    return;
                }

                posBeforeMove = actor.pos;
                movedLastUpdate = true;
                // Every move collides while overlapping a wall (i.e. spawned in one), so drift out of it ignoring walls instead,
                // except off a cliff into one
                if (!IsInWall()) actor.IncPos(moveAmount);
                else if (!colliderComponent.IsCliffDriftBlocked(moveAmount)) actor.pos += moveAmount;
                bool reachedDest = actor.pos.DistanceTo(dest) < speed * 2;
                if (reachedDest)
                {
                    OnDestReached();
                }
            }
            else if (isPaused)
            {
                pauseTime++;
                if (pauseTime >= timeToPause)
                {
                    pauseTime = 0;
                    isPaused = false;
                    SetNextMovePosHelper();
                }
            }
        }

        public override void OnTileCollision(TileCollision collision)
        {
            base.OnTileCollision(collision);
            OnDestReached();
        }

        public void OnDestReached()
        {
            movedLastUpdate = false;
            if (timeToPause > 0)
            {
                isPaused = true;
            }
            else
            {
                SetNextMovePosHelper();
            }
        }

        // Tries a few random destinations for one that isn't blocked. If none are found, the next tile collision tries again
        public void SetNextMovePosHelper()
        {
            movedLastUpdate = false;
            bool inWall = IsInWall();
            using var tileCollisionsContext = tileCollisions.Use();
            List<TileCollision> tileCollisionsResults = tileCollisionsContext.list;
            for (int i = 0; i < 20; i++)
            {
                // Strayed too far, every move back toward the origin can be blocked (i.e. it went around an obstacle), so wander from here instead
                if (i == 10) origin = actor.pos;
                SetNextMovePos();
                if (inWall)
                {
                    if (!colliderComponent.IsCliffDriftBlocked(moveAmount)) break;
                    continue;
                }

                colliderComponent.GetMainTileCollisions(tileCollisionsResults, moveAmount);
                if (tileCollisionsResults.Count == 0) break;
            }
        }

        bool IsInWall()
        {
            using var tileCollisionsContext = tileCollisions.Use();
            List<TileCollision> tileCollisionsResults = tileCollisionsContext.list;
            colliderComponent.GetMainTileCollisions(tileCollisionsResults, FdPoint.Zero);
            return tileCollisionsResults.Count > 0;
        }

        public void SetNextMovePos()
        {
            int startX = -moveDist;
            int endX = moveDist;
            int startY = -moveDist;
            int endY = moveDist;

            if (actor.pos.x - origin.x > maxStrayDist) endX = 0;
            else if (actor.pos.x - origin.x < -maxStrayDist) startX = 0;
            if (actor.pos.y - origin.y > maxStrayDist) endY = 0;
            else if (actor.pos.y - origin.y < -maxStrayDist) startY = 0;

            int randX = actor.rng.RandomRange(startX, endX);
            int randY = actor.rng.RandomRange(startY, endY);

            SetDest(actor.pos.AddXY(randX, randY));
        }

        void SetDest(FdPoint newDest)
        {
            dest = newDest;
            if (dest.x < actor.pos.x) actor.xDir = -1;
            else if (dest.x >= actor.pos.x) actor.xDir = 1;
        }
    }
}
