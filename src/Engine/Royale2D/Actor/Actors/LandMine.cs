using Shared;

namespace Royale2D
{
    // A hammered bomb. A grounded enemy of the owner stepping on it starts it flashing, then it blows up, sparing allies of the owner (not the owner).
    // An enemy landing on it from a ledge jump sets it off at once. The owner and allies see it outlined green.
    // The fuse is long enough to back out of the blast after stepping on it, but too short to walk on through it, so mines slow people down instead of sealing off chokes
    public class LandMine : Actor
    {
        const int FuseFrames = 22;
        // An enemy rolling into it cuts the fuse down to this, so rolling past a mine barely gets caught by the blast
        const int RollFuseFrames = 12;
        int fuseFrames = FuseFrames;
        // Per owner. Pounding one more sets off the oldest, so a hammer can't carpet an area in them
        const int MaxPlaced = 8;
        // A character's hurtbox and feet are off center, and this makes the blast as hard to clear walking in any direction
        const int BlastOffsetY = -3;

        public Character owner;
        public ColliderComponent colliderComponent;
        bool isFlashing;
        int flashFrames;

        // Characters touching it when it was made, who can't set it off until they step off it
        readonly List<Character> ignoredChars = new();
        readonly List<ActorCollision> scratchCollisions = new();

        FdPoint blastPos => pos.AddXY(0, BlastOffsetY);

        public LandMine(Actor creator, Character owner, FdPoint pos) : base(creator, pos, "land_mine")
        {
            colliderComponent = AddComponent(new ColliderComponent(this));
            // Below every actor and shadow, see LayerOffsetGroundFx
            zLayerOffset = ZIndex.LayerOffsetGroundFx;
            renderYOverride = int.MinValue;
            this.owner = owner;

            GetTouchingChars(ignoredChars);
        }

        public override Character? GetOwnerCharacter()
        {
            return owner;
        }

        // Unlike other actors your own get the ally outline too, since they're the ones you can walk over
        public override OutlineStyle? GetOutlineStyle()
        {
            return IsFriendly(world.specCharacter) ? OutlineStyle.Get(Colors.AllyColor) : null;
        }

        bool IsFriendly(Character character)
        {
            return character == owner || (world.match.settings.isTeams && character.IsAlliedWith(owner));
        }

        public static LandMine Place(Actor creator, Character owner, FdPoint pos)
        {
            // Flashing ones are already on their way out, so they don't count
            owner.landMines.RemoveAll(mine => mine.isDestroyed || mine.isFlashing);
            if (owner.landMines.Count >= MaxPlaced)
            {
                owner.landMines[0].StartFuse();
                owner.landMines.RemoveAt(0);
            }

            LandMine landMine = new LandMine(creator, owner, pos);
            owner.landMines.Add(landMine);
            return landMine;
        }

        // Where a bomb hammered in at pos buries its mine: right there if the whole mine is on ground that takes one. Otherwise it's snapped
        // to the tiles, pulling it out of a wall or other ground it juts a little into. Null if that doesn't fit either
        public static FdPoint? GetPlacePos(WorldSectionLayer layer, FdPoint pos)
        {
            if (CanPlaceAt(layer, pos)) return pos;
            FdPoint snappedPos = SnapToTiles(pos);
            return CanPlaceAt(layer, snappedPos) ? snappedPos : null;
        }

        // Lines the mine up with the tiles: centered on a tile edge across, so its 14px fit within two tiles, and filling one tile down
        static FdPoint SnapToTiles(FdPoint pos)
        {
            int x = (pos.x.intVal + 4) / 8 * 8;
            int y = pos.y.intVal / 8 * 8 + 4;
            return new FdPoint(x, y);
        }

        // Every tile the mine's sprite covers is diggable or land mine buryable
        static bool CanPlaceAt(WorldSectionLayer layer, FdPoint pos)
        {
            IntRect spriteRect = Assets.GetSprite("land_mine").frames[0].rect;
            int x1 = pos.x.intVal - spriteRect.w / 2;
            int y1 = pos.y.intVal - spriteRect.h / 2;
            if (x1 < 0 || y1 < 0) return false;
            int x2 = x1 + spriteRect.w - 1;
            int y2 = y1 + spriteRect.h - 1;
            for (int i = y1 / 8; i <= y2 / 8; i++)
            {
                for (int j = x1 / 8; j <= x2 / 8; j++)
                {
                    TileData? tileData = layer.GetTileInstance(i, j)?.tileData;
                    if (tileData == null || (!tileData.HasTag(TileTag.Diggable) && !tileData.HasTag(TileTag.LandMineBuryable))) return false;
                }
            }
            return true;
        }

        public override void Update()
        {
            base.Update();
            if (isFlashing)
            {
                flashFrames++;
                if (flashFrames >= fuseFrames) Explode();
                return;
            }
            if (ignoredChars.Count == 0) return;

            colliderComponent.GetMainActorCollisions(scratchCollisions, FdPoint.Zero);
            for (int i = ignoredChars.Count - 1; i >= 0; i--)
            {
                if (!IsTouching(ignoredChars[i], scratchCollisions)) ignoredChars.RemoveAt(i);
            }
        }

        public override void OnActorCollision(ActorCollision collision)
        {
            base.OnActorCollision(collision);
            if (isDestroyed || !IsSteppingCollision(collision, out Character? character)) return;
            if (IsFriendly(character!) || ignoredChars.Contains(character!)) return;
            if (character!.GetComponent<ZComponent>() is ZComponent zc && zc.z > 0) return;

            if (!isFlashing) StartFuse();
            if (character.charState is RollState) fuseFrames = Math.Min(fuseFrames, flashFrames + RollFuseFrames);
        }

        static readonly List<ActorCollision> landingCollisions = new();

        // A ledge jump landing sets the character down without a move, so it never collides with the mine the usual way
        public static void SetOffLandedOn(Character character)
        {
            character.colliderComponent.GetMainActorCollisions(landingCollisions, FdPoint.Zero);
            foreach (ActorCollision collision in landingCollisions)
            {
                if (collision.other.actor is not LandMine mine || mine.isDestroyed) continue;
                if (mine.IsFriendly(character) || mine.ignoredChars.Contains(character)) continue;
                mine.Explode();
            }
        }

        void Explode()
        {
            DestroySelf(() =>
            {
                new BombExplosion(this, owner, blastPos, DamagerType.landMine);
            });
        }

        void StartFuse()
        {
            isFlashing = true;
            baseSpriteName = "land_mine_flash";
        }

        public override void AddBotDanger(BotDangerZones botDangerZones)
        {
            if (!isFlashing) return;

            IntRect blastRect = Assets.GetSprite("bomb_explosion").hitboxes[0].rect;
            botDangerZones.Add(BotDangerZones.Expand(blastRect.Clone(blastPos.x.intVal, blastPos.y.intVal), Bomb.BotDangerMargin), owner, DamagerType.landMine);
        }

        void GetTouchingChars(List<Character> output)
        {
            colliderComponent.GetMainActorCollisions(scratchCollisions, FdPoint.Zero);
            foreach (ActorCollision collision in scratchCollisions)
            {
                if (IsSteppingCollision(collision, out Character? character) && !output.Contains(character!)) output.Add(character!);
            }
        }

        static bool IsTouching(Character character, List<ActorCollision> collisions)
        {
            foreach (ActorCollision collision in collisions)
            {
                if (IsSteppingCollision(collision, out Character? other) && other == character) return true;
            }
            return false;
        }

        // Only a character's body wall collider counts, and not while it's non-solid (i.e. ledge jumping)
        static bool IsSteppingCollision(ActorCollision collision, out Character? character)
        {
            character = collision.other.actor as Character;
            return character != null && collision.other.collider.isWallCollider && !character.colliderComponent.disableWallCollider;
        }
    }
}
