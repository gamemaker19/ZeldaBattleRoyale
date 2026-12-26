using Shared;

namespace Royale2D
{
    // This move strategy handles character-specific movement logic, like tile nudging (both for diagonal tiles and square tile edges) and ledge jumping
    public class CharMoveStrategy : ColliderMoveStrategy
    {
        public const int LedgeJumpFrameRequirement = 30;
        const int MaxExtraLedgeJumpTiles = 3;
        const int MinLedgeEdgeOverlapPixels = 2;
        const int BotLedgePushGapToleranceFrames = 10;

        public Character character;
        TileInstance? lastLedgeHit;
        int lastLedgeHitFrames;
        int botLedgeGapFrames;
        // Ledge tiles already checked during the bot's current ledge contact, forgotten once it touches none
        readonly HashSet<(WorldSectionLayer layer, int i, int j)> botCheckedLedges = [];
        bool loggedBotStuckInTile;
        readonly NoAllocList<TileCollision> ledgeJumpTileCollisions = new(8);
        readonly NoAllocList<Collider> ledgeWallColliders = new(4);

        public CharMoveStrategy(ColliderComponent colliderComponent, Character character) : base(colliderComponent) 
        {
            this.character = character;
        }

        public override void ApplyMove(FdPoint moveAmount)
        {
            using var moveTileCollisionsContext = moveTileCollisions.Use();
            List<TileCollision> moveTileCollisionsResults = moveTileCollisionsContext.list;
            using var moveActorCollisionsContext = moveActorCollisions.Use();
            List<ActorCollision> moveActorCollisionsResults = moveActorCollisionsContext.list;
            using var scratchTileCollisionsContext = scratchTileCollisions.Use();
            List<TileCollision> scratchTileCollisionsResults = scratchTileCollisionsContext.list;
            using var scratchActorCollisionsContext = scratchActorCollisions.Use();
            List<ActorCollision> scratchActorCollisionsResults = scratchActorCollisionsContext.list;
            Fd nudgeSpeed = character.lastMoveData.nudgeSpeed;
            Fd diagonalNudgeSpeed = character.lastMoveData.diagonalNudgeSpeed;
            Fd? maxVerticalNudgeSpeed = character.lastMoveData.maxVerticalNudgeSpeed;
            FdPoint inputMoveAmount = character.lastMoveData.inputMoveAmount;
            // Forced movement nudges along walls too, in the direction of the input and push combined. Ledge jumps still only go by input
            FdPoint pushMoveAmount = character.pushMoveAmount;
            FdPoint nudgeMoveAmount = inputMoveAmount + pushMoveAmount;
            if (pushMoveAmount.IsNonZero())
            {
                nudgeSpeed = Fd.Max(nudgeSpeed, Fd.Max(pushMoveAmount.x.abs, pushMoveAmount.y.abs));
                diagonalNudgeSpeed = Fd.Max(diagonalNudgeSpeed, 1);
            }

            FdPoint posBeforeMove = actor.pos;
            MoveIncremental(moveTileCollisionsResults, moveActorCollisionsResults, moveAmount, true);

            bool didNudge = false;
            if (character.IsBotOrTakeover()) TaintUnjumpableTouchedLedges(moveTileCollisionsResults);

            // Nudge check
            if (moveTileCollisionsResults.Count > 0 || moveActorCollisionsResults.Count > 0)
            {
                bool checkNudge = nudgeSpeed != 0 || diagonalNudgeSpeed != 0;
                NudgeData? nullableNudgeData = checkNudge ? GetBestNudgeData(moveTileCollisionsResults, moveActorCollisionsResults, nudgeMoveAmount) : null;
                FdPoint posBeforeNudge = actor.pos;
                if (nullableNudgeData != null)
                {
                    NudgeData nudgeData = nullableNudgeData.Value;
                    IntPoint nudgeDir = nudgeData.dir;

                    FdPoint nudgeDirFd = new FdPoint(nudgeDir.x * nudgeSpeed.abs, nudgeDir.y * nudgeSpeed.abs);
                    if (nudgeData.useSpeedOfOne) nudgeDirFd = new FdPoint(nudgeDir.x, nudgeDir.y);
                    if (nudgeData.useDiagSpeed)
                    {
                        // Whole pixels along slopes, except speeds under one (i.e. swimming), which would round down to no nudge at all
                        Fd diagonalNudgeStep = diagonalNudgeSpeed >= 1 ? Fd.New(diagonalNudgeSpeed.intVal) : diagonalNudgeSpeed;
                        nudgeDirFd = new FdPoint(nudgeDir.x * diagonalNudgeStep, nudgeDir.y * diagonalNudgeStep);
                    }
                    if (maxVerticalNudgeSpeed is Fd maxY && nudgeDirFd.y.abs > maxY)
                    {
                        nudgeDirFd.y = maxY * nudgeDirFd.y.sign;
                    }

                    // The move may have already gone partway the nudge's way before colliding, i.e. holding up right along a top left diagonal wall.
                    // Nudge only the rest of the way, or the two stack and go faster than either alone, giving an unintended speed boost along diagonal walls
                    FdPoint movedAmount = posBeforeNudge - posBeforeMove;
                    nudgeDirFd = new FdPoint(GetRemainingNudge(nudgeDirFd.x, movedAmount.x), GetRemainingNudge(nudgeDirFd.y, movedAmount.y));

                    // FYI we may need to fire events for these MoveIncremental collisions too, otherwise we could miss some
                    // Once we do that make sure there are no dup collision events raised
                    if (!nudgeData.splitXY)
                    {
                        MoveIncremental(scratchTileCollisionsResults, scratchActorCollisionsResults, nudgeDirFd, false);

                        // A slope nudge under a pixel (i.e. swimming) can cross a pixel on one axis but not the other, since shapes use whole
                        // pixels, which is a straight step into the slope that fails the whole nudge, every frame. The axis away from it still works
                        if (nudgeData.useDiagSpeed && actor.pos == posBeforeNudge)
                        {
                            MoveIncremental(scratchTileCollisionsResults, scratchActorCollisionsResults, new FdPoint(nudgeDirFd.x, 0), false);
                            MoveIncremental(scratchTileCollisionsResults, scratchActorCollisionsResults, new FdPoint(0, nudgeDirFd.y), false);
                        }
                    }
                    else
                    {
                        MoveIncremental(scratchTileCollisionsResults, scratchActorCollisionsResults, new FdPoint(nudgeDirFd.x, 0), false);
                        MoveIncremental(scratchTileCollisionsResults, scratchActorCollisionsResults, new FdPoint(0, nudgeDirFd.y), false);
                    }

                    if (posBeforeNudge != actor.pos)
                    {
                        didNudge = true;
                    }
                }
            }

            // Ledge jump check
            TileInstance? oldLastLedgeHit = lastLedgeHit;
            TileInstance? ledgeHit = GetLastLedgeHit(moveTileCollisionsResults, inputMoveAmount);
            bool continuesLedgePush;
            if (character.IsBotOrTakeover())
            {
                continuesLedgePush = UpdateBotLedgePush(oldLastLedgeHit, ledgeHit);
            }
            else
            {
                lastLedgeHit = ledgeHit;
                continuesLedgePush = character.charState.canLedgeJump && oldLastLedgeHit != null && ledgeHit != null && oldLastLedgeHit.Equals(ledgeHit);
            }

            if (continuesLedgePush)
            {
                lastLedgeHitFrames++;
                if (lastLedgeHitFrames >= LedgeJumpFrameRequirement)
                {
                    var ledgeJumpState = new LedgeJumpState(character, lastLedgeHit!.Value, GetBodyLedgeHeight(lastLedgeHit.Value), character.charState);
                    if (ledgeJumpState.ledgeHeight > 0 && CanUseLedgeJumpDest(ledgeJumpState))
                    {
                        // A roll ends and jumps from idle, so the jump looks like a walk off and lands idle
                        if (character.charState is RollState && character.ChangeState(new IdleState(character)))
                        {
                            // The jump freezes the current sprite, which would still be the roll's
                            character.RefreshSprite();
                            ledgeJumpState = new LedgeJumpState(character, lastLedgeHit.Value, ledgeJumpState.ledgeHeight, character.charState) { destPos = ledgeJumpState.destPos };
                        }
                        character.ChangeState(ledgeJumpState);
                    }
                    else if (character.section.TaintLedge(lastLedgeHit.Value))
                    {
                        TileInstance ledge = lastLedgeHit.Value;
                        character.bot.BotLog($"Tainted ledge in {ledge.layer.section.name} at {ledge.i},{ledge.j} after failed jump attempt.");
                        if (character.IsBotOrTakeover()) ReplanAroundTaintedLedge(ledge, "was just tainted");
                    }
                    lastLedgeHitFrames = 0;
                    lastLedgeHit = null;
                    botLedgeGapFrames = 0;
                }
            }
            else if (!character.IsBotOrTakeover())
            {
                lastLedgeHitFrames = 0;
            }

            foreach (TileCollision collision in moveTileCollisionsResults)
            {
                TileCollision newCollision = collision;
                newCollision.didNudge = didNudge;
                actor.OnTileCollision(newCollision);
            }

            colliderComponent.SortAndFilterActorCollisions(moveActorCollisionsResults);
            foreach (ActorCollision actorCollision in moveActorCollisionsResults)
            {
                actor.OnActorCollision(actorCollision);

                // Soft collision with other characters
                if (character.charState.softCollidable && actorCollision.other.actor is Character otherChar && actorCollision.mine.collider.isWallCollider && actorCollision.other.collider.isWallCollider)
                {
                    FdPoint pushAmount = GetSoftCollisionPushAmount(character.GetCenterPos(), otherChar.GetCenterPos());
                    // FYI we may need to fire events for these MoveIncremental collisions too, otherwise we could miss some
                    // Once we do that make sure there are no dup collision events raised
                    MoveIncremental(scratchTileCollisionsResults, scratchActorCollisionsResults, new FdPoint(pushAmount.x, 0), false);
                    MoveIncremental(scratchTileCollisionsResults, scratchActorCollisionsResults, new FdPoint(0, pushAmount.y), false);
                }
            }
        }

        // This is more efficient for opening doors when you exit buildings, as it avoids an extra tile collision check,
        // but relies on movement, so in theory could run into 1-frame corner cases where door doesn't open. If becomes problem, fix
        protected override void OnBeforeMoveTileCollisions(List<TileCollision> tileCollisions)
        {
            LogBotStuckInTileIfNeeded(tileCollisions);

            foreach (TileCollision collision in tileCollisions)
            {
                TileClumpInstance? tileClumpInstance = collision.other.GetTileClumpInstance(TileClumpTags.Door);
                if (tileClumpInstance != null)
                {
                    character.OpenDoor(tileClumpInstance.Value);
                    return;
                }
            }
        }

        protected override void OnBeforeMoveTileCollisionsCleared()
        {
            loggedBotStuckInTile = false;
        }

        void LogBotStuckInTileIfNeeded(List<TileCollision> tileCollisions)
        {
            if (loggedBotStuckInTile || !character.player.isBot || tileCollisions.Count == 0)
            {
                return;
            }

            loggedBotStuckInTile = true;
            TileInstance tileInstance = tileCollisions[0].other.tileInstance;
            character.bot.BotLog($"Stuck colliding inside tile. section={tileInstance.layer.section.name}, coords={tileInstance.i},{tileInstance.j}, hitboxMode={tileInstance.hitboxMode}, behaviorNode={character.bot.behaviorNode?.GetType().Name ?? "None"}, charState={character.charState.GetType().Name}.");
        }

        static Fd GetRemainingNudge(Fd nudge, Fd moved)
        {
            if (nudge == 0 || moved.sign != nudge.sign) return nudge;
            return Fd.Max(nudge.abs - moved.abs, 0) * nudge.sign;
        }

        NudgeData? GetBestNudgeData(List<TileCollision> tileCollisions, List<ActorCollision> actorCollisions, FdPoint moveAmount)
        {
            NudgeData? bestNudgeData = null;
            for (int i = 0; i < tileCollisions.Count; i++)
            {
                TileCollision tileCollision = tileCollisions[i];
                NudgeData nudgeData = tileCollision.GetNudgeData(moveAmount);
                bool ledgeContributesToJumpFrames = nudgeData.isLedge && CanUseLedge(tileCollision, moveAmount);

                if (nudgeData.dir.IsNonZero() && !ledgeContributesToJumpFrames && (bestNudgeData == null || nudgeData.priority > bestNudgeData.Value.priority))
                {
                    bestNudgeData = nudgeData;
                }
            }

            for (int i = 0; i < actorCollisions.Count; i++)
            {
                ActorCollision actorCollision = actorCollisions[i];
                NudgeData nudgeData = actorCollision.GetNudgeData(moveAmount);

                if (nudgeData.dir.IsNonZero() && (bestNudgeData == null || nudgeData.priority > bestNudgeData.Value.priority))
                {
                    bestNudgeData = nudgeData;
                }
            }

            return bestNudgeData;
        }

        // ABOT: bots sometimes take very long to jump down ledges. Leniency hides the cause rather than fixing it. Suspects: zero-input
        // frames while a repath query is pending (node skips, shortcuts, stuck recompute, combat/item target refresh), diagonal steering
        // sliding along the ledge, soft collision with other bots, attack states, online predicted-pos steering jitter
        // Bots keep their ledge push through short gaps (no contact, or a state that can't ledge jump) and across any tile of the same
        // ledge, so pathing hiccups and small slides don't restart the jump timer. Returns whether this frame counts toward the jump
        bool UpdateBotLedgePush(TileInstance? oldLedgeHit, TileInstance? ledgeHit)
        {
            if (ledgeHit == null || !character.charState.canLedgeJump)
            {
                botLedgeGapFrames++;
                if (botLedgeGapFrames > BotLedgePushGapToleranceFrames)
                {
                    lastLedgeHit = null;
                    lastLedgeHitFrames = 0;
                }
                return false;
            }

            botLedgeGapFrames = 0;
            lastLedgeHit = ledgeHit;
            if (oldLedgeHit == null || !IsSameLedge(oldLedgeHit.Value, ledgeHit.Value))
            {
                lastLedgeHitFrames = 0;
                return false;
            }

            return true;
        }

        // ABOT: rather than finding out a ledge can't be jumped only after a full push, bots check any ledge they touch or graze from its
        // high side, whichever way they're moving, and taint it right away if it drops here but the landing is blocked. Tainted ledges
        // are then walls to bots. Each tile is checked once per contact. A path planned before the taint (or cached over a ledge another bot
        // tainted) still heads over it, so being blocked by a tainted ledge replans, or the bot keeps getting nudged off it and steering back
        void TaintUnjumpableTouchedLedges(List<TileCollision> tileCollisions)
        {
            bool touchesLedge = false;
            foreach (TileCollision tileCollision in tileCollisions)
            {
                TileInstance ledge = tileCollision.other.tileInstance;
                if (!ledge.IsLedge()) continue;
                touchesLedge = true;
                if (botCheckedLedges.Contains((ledge.layer, ledge.i, ledge.j))) continue;

                IntPoint ledgeDir = ledge.GetLedgeDir();
                if (ledgeDir.IsZero() || !IsOnLedgeHighSide(tileCollision, ledgeDir) || !HasLedgeEdgeOverlap(tileCollision, ledgeDir)) continue;

                botCheckedLedges.Add((ledge.layer, ledge.i, ledge.j));
                if (IsLedgeTainted(ledge))
                {
                    ReplanAroundTaintedLedge(ledge, "is tainted");
                }
                else if (IsLedgeLandingBlocked(ledge) && ledge.layer.section.TaintLedge(ledge))
                {
                    character.bot.BotLog($"Tainted ledge in {ledge.layer.section.name} at {ledge.i},{ledge.j} on touch, since its landing is blocked from here.");
                    ReplanAroundTaintedLedge(ledge, "was just tainted");
                }
            }

            if (!touchesLedge) botCheckedLedges.Clear();
        }

        void ReplanAroundTaintedLedge(TileInstance ledge, string reason)
        {
            if (character.bot.behaviorNode?.GetCurrentPathData() is not GridCoordsPathData pathData) return;
            character.bot.BotLog($"Blocked by ledge at {ledge.i},{ledge.j} in {ledge.layer.section.name}, which {reason}. Replanning with live A*");
            pathData.RequestLiveRecompute();
        }

        // No drop under the body here isn't a failed jump, since another tile of the same ledge may have it (the real jump uses the highest)
        bool IsLedgeLandingBlocked(TileInstance ledge)
        {
            int ledgeHeight = GetBodyLedgeHeight(ledge);
            return ledgeHeight > 0 && !CanUseLedgeJumpDest(new LedgeJumpState(character, ledge, ledgeHeight, character.charState));
        }

        // The side a jump starts from, i.e. above a ledge that drops down. Touching it from the low side says nothing about the jump
        static bool IsOnLedgeHighSide(TileCollision tileCollision, IntPoint ledgeDir)
        {
            IntPoint myCenter = tileCollision.mine.GetWorldShape().Center();
            IntPoint ledgeCenter = tileCollision.other.GetWorldShape().Center();
            return (myCenter.x - ledgeCenter.x) * ledgeDir.x + (myCenter.y - ledgeCenter.y) * ledgeDir.y < 0;
        }

        // Grazing only a corner doesn't count, since the body isn't really over the ledge
        static bool HasLedgeEdgeOverlap(TileCollision tileCollision, IntPoint ledgeDir)
        {
            IntShape myShape = tileCollision.mine.GetWorldShape();
            IntShape otherShape = tileCollision.other.GetWorldShape();
            if (ledgeDir.x != 0 && myShape.GetOverlapY(otherShape) < MinLedgeEdgeOverlapPixels) return false;
            if (ledgeDir.y != 0 && myShape.GetOverlapX(otherShape) < MinLedgeEdgeOverlapPixels) return false;
            return true;
        }

        static bool IsLedgeTainted(TileInstance ledge)
        {
            return ledge.layer.section.IsLedgeTainted(new GridCoords(ledge.i, ledge.j));
        }

        static bool IsSameLedge(TileInstance a, TileInstance b)
        {
            IntPoint aDir = a.GetLedgeDir();
            IntPoint bDir = b.GetLedgeDir();
            return a.layer == b.layer && aDir.x == bDir.x && aDir.y == bDir.y;
        }

        bool CanUseLedgeJumpDest(LedgeJumpState ledgeJumpState)
        {
            using var ledgeJumpTileCollisionsContext = ledgeJumpTileCollisions.Use();
            List<TileCollision> ledgeJumpTileCollisionsResults = ledgeJumpTileCollisionsContext.list;
            character.colliderComponent.GetMainTileCollisions(ledgeJumpTileCollisionsResults, ledgeJumpState.destPos - character.pos);
            if (ledgeJumpTileCollisionsResults.Count == 0)
            {
                return true;
            }

            for (int extraTiles = 1; extraTiles <= MaxExtraLedgeJumpTiles; extraTiles++)
            {
                ledgeJumpState.ExtendJump(1);
                character.colliderComponent.GetMainTileCollisions(ledgeJumpTileCollisionsResults, ledgeJumpState.destPos - character.pos);
                if (ledgeJumpTileCollisionsResults.Count == 0)
                {
                    return true;
                }
            }

            return false;
        }

        TileInstance? GetLastLedgeHit(List<TileCollision> tileCollisions, FdPoint moveAmount)
        {
            TileInstance? tileInstanceToUse = null;

            // If multiple ledges are hit, use the highest one so a short or unusable tile can't block the jump, ties going to the closest
            int bestHeight = -1;
            Fd bestDist = Fd.MaxValue;
            foreach (TileCollision tileCollision in tileCollisions)
            {
                TileInstance tileInstance = tileCollision.other.tileInstance;
                if (!CanUseLedge(tileCollision, moveAmount)) continue;
                int height = GetBodyLedgeHeight(tileInstance);
                Fd dist = tileInstance.GetWorldCenterPos().ToFdPoint().DistanceTo(actor.pos);
                if (height > bestHeight || (height == bestHeight && dist < bestDist))
                {
                    bestHeight = height;
                    bestDist = dist;
                    tileInstanceToUse = tileInstance;
                }
            }

            return tileInstanceToUse;
        }

        int GetBodyLedgeHeight(TileInstance ledge)
        {
            using var wallCollidersContext = ledgeWallColliders.Use();
            List<Collider> wallCollidersResults = wallCollidersContext.list;
            character.colliderComponent.GetWallColliders(wallCollidersResults);
            foreach (Collider collider in wallCollidersResults)
            {
                IntShape shape = collider.GetActorWorldShape(actor);
                if (shape.IsRect()) return ledge.GetFootprintLedgeHeight(shape.GetRect());
            }

            IntPoint ledgeDir = ledge.GetLedgeDir();
            return ledge.GetTileLedgeHeight(ledgeDir.x, ledgeDir.y);
        }

        bool CanUseLedge(TileCollision tileCollision, FdPoint moveAmount)
        {
            TileInstance tileInstance = tileCollision.other.tileInstance;
            if (!tileInstance.IsLedge()) return false;
            if (!tileInstance.tileData.LedgeMatchesMoveDir(moveAmount)) return false;

            IntPoint ledgeDir = tileInstance.GetLedgeDir();
            if (ledgeDir.IsZero()) return false;

            // At an inside corner, a straight ledge can be touched from its end (i.e. a right ledge from below), which isn't pushing over it
            bool isStraight = ledgeDir.x == 0 || ledgeDir.y == 0;
            if ((isStraight || character.IsBotOrTakeover()) && !HasLedgeEdgeOverlap(tileCollision, ledgeDir)) return false;

            // A tainted ledge is a wall to bots, so they nudge off it instead of pushing to jump
            if (character.IsBotOrTakeover() && IsLedgeTainted(tileInstance)) return false;

            return true;
        }
    }
}
