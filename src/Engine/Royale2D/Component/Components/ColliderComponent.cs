using Shared;

namespace Royale2D
{
    public class ColliderComponent : Component
    {
        public List<Collider> globalColliders = [];
        public FdPoint queuedMoveAmount;
        public ColliderMoveStrategy moveStrategy;
        public List<GridCoords> gridCoords = [];    // Only used for ColliderGrid cached removals perf
        public long gridQueryStamp;     // Only used by ColliderGrid.GetColliderComponents to skip duplicates
        public bool disableWallCollider;
        public bool ignoreProjFlyOverTiles;
        // Hookable tiles still collide even if they're also proj fly over
        public bool collideWithHookableTiles;
        // Set while falling down a waterfall
        public bool ignoreWaterfallSlopeTiles;
        readonly NoAllocList<Collider> allColliders = new();
        readonly NoAllocList<Collider> frameColliders = new();
        readonly NoAllocList<Collider> wallColliders = new();
        readonly NoAllocList<Collider> otherAllColliders = new();
        readonly NoAllocList<Collider> tilesTouchingColliders = new();
        readonly NoAllocList<GridCoords> tileGridCoords = new();
        readonly NoAllocList<ColliderComponent> nearbyColliderComponents = new();
        public bool disableActorCollisionChecks;
        // Set by ProjMoveStrategy while flying above everything. No actor collisions either way, but unlike disabled it keeps moving
        public bool flyingAbove;
        // For actors that switch sprites (i.e. characters), globalColliders is fixed at construction, so the current sprite's global hitboxes
        // are otherwise never read. Off by default since the sprite constructor already copies its starting sprite's global hitboxes in
        public bool includeCurrentSpriteGlobalHitboxes;

        public ProjMoveStrategy? projMoveStrategy => moveStrategy as ProjMoveStrategy;
        public CharMoveStrategy? charMoveStrategy => moveStrategy as CharMoveStrategy;

        public ColliderComponent(Actor actor) : this(actor, false, false)
        {
        }

        // hitboxOverride replaces the sprite's global hitboxes, for actors whose sprites can come from map workspaces.
        // wallHitboxOverride sizes the wall collider separately, with the z collider keeping hitboxOverride's size
        public ColliderComponent(Actor actor, bool createZCollider = false, bool isDamager = false, bool isDamagable = false, bool isWallCollider = true,
            IntRect? hitboxOverride = null, IntRect? wallHitboxOverride = null) : base(actor)
        {
            if (hitboxOverride != null)
            {
                globalColliders.Add(new Collider(wallHitboxOverride ?? hitboxOverride.Value));
            }
            else
            {
                globalColliders.AddRange(actor.spriteInstance.sprite.hitboxes.Select(h => h.ToCollider()));
            }
            if (globalColliders.Count > 0)
            {
                var firstCollider = globalColliders.First();
                if (isWallCollider)
                {
                    // By convention, the first collider is made the wall collider
                    firstCollider.isWallCollider = isWallCollider;
                }
                // Shields block the attack box if there is one (so they block what they visibly touch), else the core box. The z collider
                // copies it at the drawn height, which the wall collider skips for some throws
                Collider blockableCollider = globalColliders.Count > 1 ? globalColliders[1] : firstCollider;
                if (createZCollider)
                {
                    blockableCollider = hitboxOverride != null ? new Collider(hitboxOverride.Value) : new Collider(blockableCollider.shape);
                    globalColliders.Add(blockableCollider);
                }
                blockableCollider.isBlockable = true;
            }
            
            // By convention, if the sprite representing a projectile has 2 global colliders, the second is made the damager/damagable
            // This is for use cases where the wall collision box must be a different size than the attack box
            if (globalColliders.Count > 1)
            {
                globalColliders[1].isDamager = isDamager;
                globalColliders[1].isDamagable = isDamagable;
            }
            else if (globalColliders.Count > 0)
            {
                globalColliders[0].isDamager = isDamager;
                globalColliders[0].isDamagable = isDamagable;
            }

            moveStrategy = new NormalMoveStrategy(this);
        }

        public ColliderComponent(Actor actor, List<Collider> colliders) : base(actor)
        {
            globalColliders.AddRange(colliders);
            moveStrategy = new NormalMoveStrategy(this);
        }

        // Colliders from sprite hitboxes are shared by every actor with that sprite (see Hitbox.ToCollider). An actor that changes their flags after
        // being created must call this first, or it changes them for all the others too, i.e. one boomerang turning back let the rest fly through walls.
        // Only done by the actors that need it, to not touch how every other actor collides
        public void UnshareColliders()
        {
            for (int i = 0; i < globalColliders.Count; i++)
            {
                globalColliders[i] = globalColliders[i].Clone();
            }
        }

        // Percentage of the wall collider's height/width treated as the actor's "base"/feet for tile-tag checks
        // (water/pit/tall grass/stairs/etc, see surfaceColliderInset* below). Applies to every actor with a
        // ColliderComponent - shared constants for now, not tuned per actor.
        const float SurfaceColliderTopInsetPercent = 0.5f;
        const float SurfaceColliderSideInsetPercent = 0.25f;

        public override void Update()
        {
            base.Update();
            UpdateSurfaceColliderInsets();
        }

        void UpdateSurfaceColliderInsets()
        {
            using var wallCollidersContext = wallColliders.Use();
            List<Collider> wallCollidersResults = wallCollidersContext.list;
            GetWallColliders(wallCollidersResults);
            Collider? wallCollider = wallCollidersResults.FirstOrDefault();
            if (wallCollider != null && wallCollider.shape.IsRect())
            {
                IntRect rect = wallCollider.shape.GetRect();
                surfaceColliderInsetTop = (int)(rect.h * SurfaceColliderTopInsetPercent);
                surfaceColliderInsetLeft = (int)(rect.w * SurfaceColliderSideInsetPercent);
                surfaceColliderInsetRight = (int)(rect.w * SurfaceColliderSideInsetPercent);
            }
        }

        public override void PostUpdate()
        {
            base.PostUpdate();
            moveStrategy.ApplyMove(queuedMoveAmount);
            queuedMoveAmount = FdPoint.Zero;
        }

        // Disabled components skip PostUpdate, so a queued move would otherwise be applied on re-enable, from a position that's stale by then
        protected override void OnDisabled()
        {
            queuedMoveAmount = FdPoint.Zero;
        }

        // QueueMove is called manually, the applymove functions are called in PostUpdate automatically
        public void QueueMove(FdPoint moveAmount)
        {
            queuedMoveAmount += moveAmount;
        }

        public override void Render(Drawer drawer)
        {
            using var allCollidersContext = allColliders.Use();
            List<Collider> allCollidersResults = allCollidersContext.list;
            if (Debug.main?.showHitboxes == true)
            {
                GetAllColliders(allCollidersResults);
                foreach (Collider collider in allCollidersResults)
                {
                    var colliderInstance = new ActorColliderInstance(collider, this);
                    // Hurtboxes green and attack boxes red, since the wall collider is bigger than the hurtbox and easy to mistake for it
                    SFML.Graphics.Color color = collider.isDamagable ? Colors.DebugGreen : collider.isDamager ? Colors.DebugRed : Colors.DebugBlue;
                    drawer.DrawPolygon(colliderInstance.GetWorldShape().GetPoints(), color, true, ZIndex.UIGlobal);
                }
            }
        }

        public void ChangeMoveStrategy(ColliderMoveStrategy moveStrategy)
        {
            this.moveStrategy = moveStrategy;
            ignoreProjFlyOverTiles = moveStrategy is ProjMoveStrategy;
        }

        // Smallest overlap (px^2) a melee block needs to count, so grazing a sword or shield does nothing. Not applied to projectiles,
        // whose hitboxes can be smaller than this
        const int MinMeleeBlockOverlapArea = 8;
        // The hit wins if hitShare * 100 > blockShare * this. Below 100 favors hits, above 100 favors blocks
        const int HitWinsOverlapPercent = 100;

        // When an attack touches a victim's blocker (sword or shield) and their body in the same frame, whichever it overlaps more wins and the
        // other is dropped. So a point blank shot buried in the hurtbox hits, and a blade resting on the shield is blocked. Overlaps are compared
        // as shares of each attacking box's own area, since the attacking boxes can differ in size
        void ResolveBlocksVsHits(List<ActorCollision> actorCollisions)
        {
            bool anyBlock = false;
            for (int i = 0; i < actorCollisions.Count; i++)
            {
                ActorCollision collision = actorCollisions[i];
                collision.cachedIsBlock = collision.IsBlock();
                anyBlock |= collision.cachedIsBlock;
                actorCollisions[i] = collision;
            }
            if (!anyBlock) return;

            for (int i = 0; i < actorCollisions.Count; i++)
            {
                ActorCollision collision = actorCollisions[i];
                collision.cachedIsHit = collision.IsHit();
                actorCollisions[i] = collision;
            }

            for (int i = 0; i < actorCollisions.Count; i++)
            {
                if (!actorCollisions[i].cachedIsBlock) continue;
                Actor victim = actorCollisions[i].other.actor;
                if (HasEarlierBlockOnVictim(actorCollisions, i, victim)) continue;

                int blockArea = 0;
                int blockShare = 0;
                int hitShare = 0;
                for (int j = 0; j < actorCollisions.Count; j++)
                {
                    ActorCollision collision = actorCollisions[j];
                    if (collision.other.actor != victim) continue;
                    if (collision.cachedIsBlock)
                    {
                        blockArea += collision.GetOverlapArea();
                        blockShare += collision.GetOverlapPermille();
                    }
                    else if (collision.cachedIsHit)
                    {
                        hitShare += collision.GetOverlapPermille();
                    }
                }

                bool isMelee = actor is Character;
                bool blockCounts = !isMelee || blockArea >= MinMeleeBlockOverlapArea;
                bool blockWins = blockCounts && hitShare * 100 <= blockShare * HitWinsOverlapPercent;

                for (int j = 0; j < actorCollisions.Count; j++)
                {
                    ActorCollision collision = actorCollisions[j];
                    if (collision.other.actor != victim) continue;
                    if (blockWins ? collision.cachedIsHit : collision.cachedIsBlock)
                    {
                        collision.filtered = true;
                        actorCollisions[j] = collision;
                    }
                }
            }
        }

        static bool HasEarlierBlockOnVictim(List<ActorCollision> actorCollisions, int index, Actor victim)
        {
            for (int i = 0; i < index; i++)
            {
                if (actorCollisions[i].other.actor == victim && actorCollisions[i].cachedIsBlock) return true;
            }
            return false;
        }

        public void SortAndFilterActorCollisions(List<ActorCollision> actorCollisions)
        {
            for (int i = 1; i < actorCollisions.Count; i++)
            {
                ActorCollision actorCollision = actorCollisions[i];
                int j = i - 1;

                while (j >= 0 && actorCollisions[j].CompareToSort(actorCollision) > 0)
                {
                    actorCollisions[j + 1] = actorCollisions[j];
                    j--;
                }

                actorCollisions[j + 1] = actorCollision;
            }

            ResolveBlocksVsHits(actorCollisions);

            int filteredCount = 0;
            for (int i = 0; i < actorCollisions.Count; i++)
            {
                if (!actorCollisions[i].filtered)
                {
                    actorCollisions[filteredCount] = actorCollisions[i];
                    filteredCount++;
                }
            }

            if (filteredCount < actorCollisions.Count)
            {
                actorCollisions.RemoveRange(filteredCount, actorCollisions.Count - filteredCount);
            }
        }

        #region core collision functions
        public void GetAllColliders(List<Collider> output)
        {
            output.Clear();
            output.AddRange(globalColliders);

            SpriteInstance spriteInstance = actor.spriteInstance;
            Sprite sprite = spriteInstance.sprite;
            // Nothing for the hidden tags to filter, so skip working them out (i.e. most field items and projectiles)
            if (sprite.frames[spriteInstance.frameIndex].hitboxes.Count == 0 && (!includeCurrentSpriteGlobalHitboxes || sprite.hitboxes.Count == 0)) return;

            using var frameCollidersContext = frameColliders.Use();
            List<Collider> frameCollidersResults = frameCollidersContext.list;
            using var tagsContext = actor.UseDrawboxTagsToHide();
            spriteInstance.GetFrameColliders(frameCollidersResults, tagsContext.list, includeCurrentSpriteGlobalHitboxes);
            output.AddRange(frameCollidersResults);
        }

        public void GetWallColliders(List<Collider> output)
        {
            using var allCollidersContext = allColliders.Use();
            List<Collider> allCollidersResults = allCollidersContext.list;
            output.Clear();
            if (disableWallCollider) return;

            GetAllColliders(allCollidersResults);
            foreach (Collider collider in allCollidersResults)
            {
                if (collider.isWallCollider)
                {
                    output.Add(collider);
                }
            }
        }

        // Main means using the main collider only (usually only one of these)
        public void GetMainActorCollisions(List<ActorCollision> output, FdPoint moveAmount)
        {
            using var wallCollidersContext = wallColliders.Use();
            List<Collider> wallCollidersResults = wallCollidersContext.list;
            output.Clear();
            GetWallColliders(wallCollidersResults);
            GetActorCollisions(output, moveAmount, wallCollidersResults);
        }

        public void GetAllActorCollisions(List<ActorCollision> output, FdPoint moveAmount)
        {
            using var allCollidersContext = allColliders.Use();
            List<Collider> allCollidersResults = allCollidersContext.list;
            output.Clear();
            GetAllColliders(allCollidersResults);
            GetActorCollisions(output, moveAmount, allCollidersResults);
        }

        // Wall to wall overlaps with field items and shop items only, bypassing disableActorCollisionChecks. Field items set that flag so their
        // own ballistic movement never gets blocked/nudged by other actors, but they still need to find what they overlap to softly push apart
        // from while at rest. Skipping every other actor and collider keeps a crowd standing in a pile of items
        // from multiplying the search. maxOverlaps stops the whole search once that many overlaps are found (see GetActorCollisions)
        public void GetSoftPushWallOverlaps(List<ActorCollision> output, int maxOverlaps)
        {
            using var allCollidersContext = allColliders.Use();
            List<Collider> allCollidersResults = allCollidersContext.list;
            output.Clear();
            GetAllColliders(allCollidersResults);
            GetActorCollisions(output, FdPoint.Zero, allCollidersResults, ignoreDisableActorCollisionChecksFlag: true, maxOverlaps, softPushWallsOnly: true);
        }

        static bool IsSoftPushTarget(Actor other)
        {
            return other is FieldItem || other is ShopItem;
        }

        // Main means using the main collider only (usually only one of these)
        public void GetMainTileCollisions(List<TileCollision> output, FdPoint moveAmount)
        {
            using var wallCollidersContext = wallColliders.Use();
            List<Collider> wallCollidersResults = wallCollidersContext.list;
            output.Clear();
            GetWallColliders(wallCollidersResults);
            GetTileCollisions(output, moveAmount, wallCollidersResults);
        }

        // Shared by every collider component. Main thread only
        static readonly NoAllocList<TileCollision> SlopeCurrentTileCollisions = new(8);
        static readonly NoAllocList<TileCollision> SlopeMoveTileCollisions = new(8);

        // For actors that drift out of tiles they overlap. On a cliff (slopes and ledges) they can drift anywhere along it, but not into
        // or deeper into other walls. Never blocks one that's only in other walls, or it'd be stuck there
        public bool IsCliffDriftBlocked(FdPoint moveAmount)
        {
            using var currentTileCollisionsContext = SlopeCurrentTileCollisions.Use();
            List<TileCollision> currentTileCollisions = currentTileCollisionsContext.list;
            GetMainTileCollisions(currentTileCollisions, FdPoint.Zero);
            bool isOnCliff = false;
            foreach (TileCollision tileCollision in currentTileCollisions)
            {
                if (tileCollision.other.tileInstance.tileData.IsCliff()) isOnCliff = true;
            }
            if (!isOnCliff) return false;

            using var moveTileCollisionsContext = SlopeMoveTileCollisions.Use();
            List<TileCollision> moveTileCollisions = moveTileCollisionsContext.list;
            GetMainTileCollisions(moveTileCollisions, moveAmount);
            IntRect rect = GetWallColliderBoundingRect();
            foreach (TileCollision tileCollision in moveTileCollisions)
            {
                TileInstance tile = tileCollision.other.tileInstance;
                if (tile.tileData.IsCliff()) continue;

                bool alreadyTouching = false;
                foreach (TileCollision current in currentTileCollisions)
                {
                    if (current.other.tileInstance.Equals(tile)) alreadyTouching = true;
                }
                // Twice the distance between centers, to stay in whole pixels
                Fd dx = (tile.j * 16) + 8 - (rect.x1 + rect.x2);
                Fd dy = (tile.i * 16) + 8 - (rect.y1 + rect.y2);
                if (!alreadyTouching || (dx * moveAmount.x) + (dy * moveAmount.y) > 0) return true;
            }
            return false;
        }

        // maxSoftPushWallCollisions stops the search once that many wall to wall overlaps with field or shop items are found, so the collisions
        // are the first ones found rather than every one, and not the nearest. Big piles of dropped items otherwise made every item check every
        // other item in the pile each frame, quadratic in the pile's size
        void GetActorCollisions(List<ActorCollision> output, FdPoint moveAmount, List<Collider> collidersToUse, bool ignoreDisableActorCollisionChecksFlag = false,
            int maxSoftPushWallCollisions = int.MaxValue, bool softPushWallsOnly = false)
        {
            using var otherAllCollidersContext = otherAllColliders.Use();
            List<Collider> otherAllCollidersResults = otherAllCollidersContext.list;
            using var nearbyColliderComponentsContext = nearbyColliderComponents.Use();
            List<ColliderComponent> nearbyColliderComponentsResults = nearbyColliderComponentsContext.list;
            output.Clear();
            if (disabled || (disableActorCollisionChecks && !ignoreDisableActorCollisionChecksFlag)) return;

            int maxCharToCharCollisions = 0;
            int maxCharToFieldItemCollisions = 0;
            int softPushWallCollisions = 0;

            foreach (Collider collider in collidersToUse)
            {
                if (softPushWallCollisions >= maxSoftPushWallCollisions) break;
                if (softPushWallsOnly && !collider.isWallCollider) continue;
                var mine = new ActorColliderInstance(collider, this, moveAmount);
                IntShape myWorldShape = mine.GetWorldShape();
                if (!myWorldShape.IsRect()) break;
                IntRect myWorldRect = myWorldShape.GetRect();

                actor.section.colliderGrid.GetColliderComponents(nearbyColliderComponentsResults, myWorldRect, actor.section);
                foreach (ColliderComponent otherCC in nearbyColliderComponentsResults)
                {
                    if (softPushWallCollisions >= maxSoftPushWallCollisions) break;
                    if (otherCC == this) continue;
                    if (softPushWallsOnly && !IsSoftPushTarget(otherCC.actor)) continue;
                    otherCC.GetAllColliders(otherAllCollidersResults);
                    foreach (Collider otherCollider in otherAllCollidersResults)
                    {
                        if (softPushWallsOnly && !otherCollider.isWallCollider) continue;
                        var other = new ActorColliderInstance(otherCollider, otherCC);
                        ActorCollision? collision = mine.CheckActorCollision(other, myWorldShape, ref maxCharToCharCollisions, ref maxCharToFieldItemCollisions);
                        if (collision != null)
                        {
                            if (collision.Value.IsAlliedDamagerCollision() || collision.Value.IsAlliedCharacterWallCollision())
                            {
                                continue;
                            }
                            output.Add(collision.Value);
                            if (IsSoftPushTarget(otherCC.actor) && collider.isWallCollider && otherCollider.isWallCollider && ++softPushWallCollisions >= maxSoftPushWallCollisions) break;
                        }
                    }
                }
            }

            output.StableSort((c1, c2) => c1.sqeuDistance.CompareTo(c2.sqeuDistance));
        }

        public void GetTileCollisions(List<TileCollision> output, FdPoint moveAmount, List<Collider> collidersToUse)
        {
            using var tileGridCoordsContext = tileGridCoords.Use();
            List<GridCoords> tileGridCoordsResults = tileGridCoordsContext.list;
            output.Clear();
            if (disabled) return;

            foreach (Collider collider in collidersToUse)
            {
                var mine = new ActorColliderInstance(collider, this, moveAmount);
                IntShape myWorldShape = mine.GetWorldShape();
                if (!myWorldShape.IsRect()) break;
                IntRect myWorldRect = myWorldShape.GetRect();

                // Tile check
                WorldSectionLayer layerToCheck = actor.baseLayer;
                Helpers.GetOverlappingGridCoords(tileGridCoordsResults, layerToCheck.tileGrid, myWorldRect, 8);
                foreach (GridCoords gridCoord in tileGridCoordsResults)
                {
                    TileInstance? tileInstance = layerToCheck.GetTileInstance(gridCoord.i, gridCoord.j);
                    if (tileInstance == null) continue;

                    Collider? tileCollider = tileInstance.Value.collider;
                    if (tileCollider != null)
                    {
                        var other = new TileColliderInstance(tileCollider, tileInstance.Value);
                        TileCollision? collision = mine.CheckTileCollision(other);
                        if (collision != null)
                        {
                            output.Add(collision.Value);
                        }
                    }
                }
            }

            output.StableSort((c1, c2) => c1.sqeuDistance.CompareTo(c2.sqeuDistance));
        }

        public IntRect GetColliderBoundingRect()
        {
            using var allCollidersContext = allColliders.Use();
            List<Collider> allCollidersResults = allCollidersContext.list;
            GetAllColliders(allCollidersResults);
            return GetBoundingRect(allCollidersResults);
        }

        // Bounding rect of this frame's damaging colliders, i.e. a swung sword. False if there are none
        public bool TryGetDamagerBoundingRect(out IntRect rect)
        {
            using var allCollidersContext = allColliders.Use();
            List<Collider> allCollidersResults = allCollidersContext.list;
            GetAllColliders(allCollidersResults);
            allCollidersResults.RemoveAll(collider => !collider.isDamager);
            rect = allCollidersResults.Count > 0 ? GetBoundingRect(allCollidersResults) : default;
            return allCollidersResults.Count > 0;
        }

        // Bounding rect of this frame's damagable colliders. False if there are none
        public bool TryGetDamagableBoundingRect(out IntRect rect)
        {
            using var allCollidersContext = allColliders.Use();
            List<Collider> allCollidersResults = allCollidersContext.list;
            GetAllColliders(allCollidersResults);
            allCollidersResults.RemoveAll(collider => !collider.isDamagable);
            rect = allCollidersResults.Count > 0 ? GetBoundingRect(allCollidersResults) : default;
            return allCollidersResults.Count > 0;
        }

        // Bounding rect of only the wall collider(s), i.e. what GetMainActorCollisions/GetMainTileCollisions actually check against
        public IntRect GetWallColliderBoundingRect()
        {
            using var wallCollidersContext = wallColliders.Use();
            List<Collider> wallCollidersResults = wallCollidersContext.list;
            GetWallColliders(wallCollidersResults);
            return GetBoundingRect(wallCollidersResults);
        }

        IntRect GetBoundingRect(List<Collider> colliders)
        {
            int x1 = int.MaxValue;
            int y1 = int.MaxValue;
            int x2 = int.MinValue;
            int y2 = int.MinValue;
            foreach (Collider collider in colliders)
            {
                IntShape actorWorldShape = collider.GetActorWorldShape(actor);

                using var pointContext = actorWorldShape.UsePoints();
                foreach (IntPoint point in pointContext.list)
                {
                    if (point.x < x1) x1 = point.x;
                    if (point.y < y1) y1 = point.y;
                    if (point.x > x2) x2 = point.x;
                    if (point.y > y2) y2 = point.y;
                }
            }

            return new IntRect(x1, y1, x2, y2);
        }

        #endregion

        #region in tile with tag checks
        // Shrinks the wall collider inward by these amounts when checking tile tags (water/pit/tall grass/stairs/etc)
        // via IsInTileWithTag, e.g. so an actor's base/feet can be checked instead of its full wall collider -
        // without adding a new collider to globalColliders, so it never affects normal wall/actor collision.
        // insetTop/Left/Right are recomputed automatically every Update() from SurfaceColliderTopInsetPercent/
        // SurfaceColliderSideInsetPercent; insetBottom defaults to 0 (unchanged) and is there for an actor to
        // opt into an asymmetric inset if ever needed.
        public int surfaceColliderInsetLeft;
        public int surfaceColliderInsetRight;
        public int surfaceColliderInsetTop;
        public int surfaceColliderInsetBottom;
        Collider? cachedSurfaceCollider;
        IntRect cachedSurfaceColliderSourceRect;
        int cachedSurfaceColliderInsetLeft;
        int cachedSurfaceColliderInsetRight;
        int cachedSurfaceColliderInsetTop;
        int cachedSurfaceColliderInsetBottom;

        Collider GetSurfaceCollider(Collider wallCollider)
        {
            bool hasInset = surfaceColliderInsetLeft != 0 || surfaceColliderInsetRight != 0 || surfaceColliderInsetTop != 0 || surfaceColliderInsetBottom != 0;
            if (!hasInset || !wallCollider.shape.IsRect()) return wallCollider;

            IntRect rect = wallCollider.shape.GetRect();
            bool cacheValid = cachedSurfaceCollider != null
                && cachedSurfaceCollider.isMultiSprite == wallCollider.isMultiSprite
                && rect.Equals(cachedSurfaceColliderSourceRect)
                && surfaceColliderInsetLeft == cachedSurfaceColliderInsetLeft
                && surfaceColliderInsetRight == cachedSurfaceColliderInsetRight
                && surfaceColliderInsetTop == cachedSurfaceColliderInsetTop
                && surfaceColliderInsetBottom == cachedSurfaceColliderInsetBottom;

            if (!cacheValid)
            {
                cachedSurfaceColliderSourceRect = rect;
                cachedSurfaceColliderInsetLeft = surfaceColliderInsetLeft;
                cachedSurfaceColliderInsetRight = surfaceColliderInsetRight;
                cachedSurfaceColliderInsetTop = surfaceColliderInsetTop;
                cachedSurfaceColliderInsetBottom = surfaceColliderInsetBottom;
                IntRect insetRect = new IntRect(
                    rect.x1 + surfaceColliderInsetLeft,
                    rect.y1 + surfaceColliderInsetTop,
                    rect.x2 - surfaceColliderInsetRight,
                    rect.y2 - surfaceColliderInsetBottom
                );
                cachedSurfaceCollider = new Collider(insetRect, isMultiSprite: wallCollider.isMultiSprite, isWallCollider: true);
            }
            return cachedSurfaceCollider!;
        }

        readonly string[] noAllocSingleTagArray = new string[1];
        public bool IsInTileWithTag(string tag)
        {
            noAllocSingleTagArray[0] = tag;
            return IsInTileWithTag(noAllocSingleTagArray, out _);
        }

        // firstTile is the first tile found with the tag, i.e. for its sprite variant
        public bool IsInTileWithTag(string tag, out TileData? firstTile)
        {
            noAllocSingleTagArray[0] = tag;
            return IsInTileWithTag(noAllocSingleTagArray, out firstTile);
        }

        public bool IsInTileWithTag(string[] tagsList)
        {
            return IsInTileWithTag(tagsList, out _);
        }

        // See Assets.GetTileSpriteName. The base sprite if not in a tile with the tag
        public string GetTileVariantSpriteName(string tag, string baseSpriteName)
        {
            IsInTileWithTag(tag, out TileData? tile);
            return Assets.GetTileSpriteName(baseSpriteName, tile);
        }

        // Any overlap of the wall collider with a tile's cell, whatever the tile's own hitbox. See IsInTileWithTag for mostly inside one
        public bool IsTouchingTileCellWithTag(string tag)
        {
            using var wallCollidersContext = wallColliders.Use();
            List<Collider> wallCollidersResults = wallCollidersContext.list;
            using var tileGridCoordsContext = tileGridCoords.Use();
            List<GridCoords> tileGridCoordsResults = tileGridCoordsContext.list;
            GetWallColliders(wallCollidersResults);
            Collider? collider = wallCollidersResults.FirstOrDefault();
            if (collider == null) return false;

            IntShape actorShape = collider.GetActorWorldShape(actor);
            if (!actorShape.IsRect()) return false;
            WorldSectionLayer layer = actor.baseLayer;
            IntRect rect = actorShape.GetRect();
            // Shrunk by a pixel so a cell only touched at the edge, i.e. flush against it, doesn't count
            Helpers.GetOverlappingGridCoords(tileGridCoordsResults, layer.tileGrid, new IntRect(rect.x1, rect.y1, rect.x2 - 1, rect.y2 - 1), 8);
            foreach (GridCoords gridCoord in tileGridCoordsResults)
            {
                if (layer.tileGrid[gridCoord.i, gridCoord.j].HasTag(tag)) return true;
            }
            return false;
        }

        public void GetTilesTouching(List<TileInstance> output, string colliderTags = "")
        {
            using var allCollidersContext = allColliders.Use();
            List<Collider> allCollidersResults = allCollidersContext.list;
            using var tilesTouchingCollidersContext = tilesTouchingColliders.Use();
            List<Collider> tilesTouchingCollidersResults = tilesTouchingCollidersContext.list;
            using var tileGridCoordsContext = tileGridCoords.Use();
            List<GridCoords> tileGridCoordsResults = tileGridCoordsContext.list;
            output.Clear();
            GetAllColliders(allCollidersResults);
            tilesTouchingCollidersResults.Clear();
            foreach (Collider collider in allCollidersResults)
            {
                if (colliderTags == "" || collider.tags != "" && collider.tags.Contains(colliderTags))
                {
                    tilesTouchingCollidersResults.Add(collider);
                }
            }

            foreach (Collider collider in tilesTouchingCollidersResults)
            {
                IntShape actorShape = collider.GetActorWorldShape(actor);
                if (!actorShape.IsRect()) continue;
                IntRect actorRect = actorShape.GetRect();

                Helpers.GetOverlappingGridCoords(tileGridCoordsResults, actor.baseLayer.tileGrid, actorRect, 8);
                foreach (GridCoords gridCoord in tileGridCoordsResults)
                {
                    TileInstance? tileInstance = actor.baseLayer.GetTileInstance(gridCoord.i, gridCoord.j);
                    if (tileInstance != null) output.Add(tileInstance.Value);
                }
            }
        }

        public bool IsInTileWithTag(string[] tagsList, out TileData? firstTile)
        {
            firstTile = null;
            using var wallCollidersContext = wallColliders.Use();
            List<Collider> wallCollidersResults = wallCollidersContext.list;
            using var tileGridCoordsContext = tileGridCoords.Use();
            List<GridCoords> tileGridCoordsResults = tileGridCoordsContext.list;
            GetWallColliders(wallCollidersResults);
            Collider? collider = wallCollidersResults.FirstOrDefault();
            if (collider == null) return false;
            collider = GetSurfaceCollider(collider);
            WorldSectionLayer layer = actor.baseLayer;

            IntShape actorShape = collider.GetActorWorldShape(actor);
            if (!actorShape.IsRect()) return false;
            IntRect actorRect = actorShape.GetRect();

            foreach (string tag in tagsList)
            {
                int totalArea = 0;
                TileData? firstTileWithTag = null;
                Helpers.GetOverlappingGridCoords(tileGridCoordsResults, layer.tileGrid, actorRect, 8);

                foreach (GridCoords gridCoord in tileGridCoordsResults)
                {
                    int i = gridCoord.i;
                    int j = gridCoord.j;
                    TileData tileData = layer.tileGrid[i, j];
                    if (tileData.HasTag(tag))
                    {
                        IntRect tileRect = new IntRect(j * 8, i * 8, (j + 1) * 8, (i + 1) * 8);
                        int area = MySpatial.GetIntersectArea(actorRect, tileRect);
                        totalArea += area;
                        firstTileWithTag ??= tileData;
                    }
                }

                if (totalArea > 0 && Fd.New(actorRect.area) / Fd.New(totalArea) <= Fd.New(2))
                {
                    firstTile = firstTileWithTag;
                    return true;
                }
            }

            return false;
        }

        // Downhill dir of the slope tile overlapping the actor's base the most, zero if none
        public IntPoint GetTouchingSlopeDir()
        {
            using var wallCollidersContext = wallColliders.Use();
            List<Collider> wallCollidersResults = wallCollidersContext.list;
            using var tileGridCoordsContext = tileGridCoords.Use();
            List<GridCoords> tileGridCoordsResults = tileGridCoordsContext.list;
            GetWallColliders(wallCollidersResults);
            Collider? collider = wallCollidersResults.FirstOrDefault();
            if (collider == null) return IntPoint.Zero;
            collider = GetSurfaceCollider(collider);
            WorldSectionLayer layer = actor.baseLayer;

            IntShape actorShape = collider.GetActorWorldShape(actor);
            if (!actorShape.IsRect()) return IntPoint.Zero;
            IntRect actorRect = actorShape.GetRect();

            IntPoint bestSlopeDir = IntPoint.Zero;
            int bestArea = 0;
            Helpers.GetOverlappingGridCoords(tileGridCoordsResults, layer.tileGrid, actorRect, 8);
            foreach (GridCoords gridCoord in tileGridCoordsResults)
            {
                IntPoint slopeDir = layer.tileGrid[gridCoord.i, gridCoord.j].slopeDir;
                if (slopeDir.IsZero()) continue;
                IntRect tileRect = new IntRect(gridCoord.j * 8, gridCoord.i * 8, (gridCoord.j + 1) * 8, (gridCoord.i + 1) * 8);
                int area = MySpatial.GetIntersectArea(actorRect, tileRect);
                if (area > bestArea)
                {
                    bestArea = area;
                    bestSlopeDir = slopeDir;
                }
            }

            return bestSlopeDir;
        }
        #endregion
    }
}
