using SFML.Graphics;
using Shared;
using System.Text.Json.Serialization;

namespace Royale2D
{
    public class TileData
    {
        // SHARED FIELDS
        public int id;
        public TileHitboxMode hitboxMode;
        public string tags = "";
        public IntPoint imageTopLeftPos;
        public string imageFileName = null!;

        // Only used by pathfinding, the tileset should be "primed" on launch for first use
        public TileClumpTypeForNav tileClumpTypeForNav;

        // END SHARED FIELDS

        [JsonIgnore] public Collider? collider;
        [JsonIgnore] public TileAnimation? tileAnimation;
        [JsonIgnore] public List<string> tagsList = null!;
        [JsonIgnore] public bool hasPitTag;
        [JsonIgnore] public bool hasPitEntranceTag;
        [JsonIgnore] public bool hasWaterTag;
        [JsonIgnore] public bool hasNoPathTag;
        [JsonIgnore] public bool hasProjFlyOverTag;
        [JsonIgnore] public bool hasHookableTag;
        [JsonIgnore] public bool hasWaterfallSlopeTag;
        [JsonIgnore] public bool hasLedgeTag;
        [JsonIgnore] public bool hasBotHazardTag;
        [JsonIgnore] public bool isTransparent;
        // Bit y * 8 + x is set if that pixel isn't fully transparent
        [JsonIgnore] public ulong opaqueMask;
        // Downhill direction from a slope tag, zero if none
        [JsonIgnore] public IntPoint slopeDir;

        // A single digit tag 2-9 (i.e. "swater,2") picks numbered variants of tile driven sprites, i.e. wade_water2. 0 if none. See Assets.GetTileSpriteName
        [JsonIgnore] public int spriteVariant;

        // A ledge's number tag, overriding the drop measured from the tiles past it. 0 if none
        [JsonIgnore] public int customLedgeTiles;

        public Texture texture = null!;

        public TileData(TileHitboxMode hitboxMode, string tags)
        {
            this.hitboxMode = hitboxMode;
            this.tags = tags ?? "";
            InitRuntimeFields();
        }

        public void InitRuntimeFields()
        {
            tags ??= "";
            collider = GetCollider(hitboxMode);
            tagsList = this.tags.Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries).ToList();
            hasPitTag = HasTag(TileTag.Pit);
            hasPitEntranceTag = HasTag(TileTag.PitEntrance);
            hasWaterTag = HasTag(TileTag.Water);
            hasNoPathTag = HasTag(TileTag.NoPath);
            hasProjFlyOverTag = HasTag(TileTag.ProjFlyOver);
            hasHookableTag = HasTag(TileTag.Hookable);
            hasWaterfallSlopeTag = HasTag(TileTag.WaterfallSlope);
            hasBotHazardTag = HasTag(TileTag.Spikes) || HasTag(TileTag.Cactus);
            slopeDir = GetSlopeDir();
            hasLedgeTag = GetHasLedgeTag();
            int? numberTag = TileTag.GetNumber(tagsList);
            spriteVariant = numberTag >= 2 && numberTag <= 9 ? numberTag.Value : 0;
            customLedgeTiles = TileTag.GetCustomLedgeTiles(tagsList);
        }

        public static Collider? GetCollider(TileHitboxMode hitboxMode)
        {
            int x1 = 0;
            int y1 = 0;
            int x2 = 8;
            int y2 = 8;
            if (hitboxMode == TileHitboxMode.FullTile)
            {
                IntRect colliderRect = new IntRect(x1, y1, x2, y2);
                return new Collider(colliderRect);
            }
            else if (hitboxMode == TileHitboxMode.DiagBotLeft)
            {
                IntIrt colliderIrt = new IntIrt(new IntPoint(x1, y2), 8, IrtDir.BottomLeft);
                return new Collider(colliderIrt);
            }
            else if (hitboxMode == TileHitboxMode.DiagBotRight)
            {
                IntIrt colliderIrt = new IntIrt(new IntPoint(x2, y2), 8, IrtDir.BottomRight);
                return new Collider(colliderIrt);
            }
            else if (hitboxMode == TileHitboxMode.DiagTopLeft)
            {
                IntIrt colliderIrt = new IntIrt(new IntPoint(x1, y1), 8, IrtDir.TopLeft);
                return new Collider(colliderIrt);
            }
            else if (hitboxMode == TileHitboxMode.DiagTopRight)
            {
                IntIrt colliderIrt = new IntIrt(new IntPoint(x2, y1), 8, IrtDir.TopRight);
                return new Collider(colliderIrt);
            }

            return null;
        }

        public TileData GetRenderTile() => tileAnimation?.currentTile ?? this;

        public bool HasTag(string tag)
        {
            return tagsList.Contains(tag);
        }

        IntPoint GetSlopeDir()
        {
            if (HasTag(TileTag.SlopeLeft)) return new IntPoint(-1, 0);
            if (HasTag(TileTag.SlopeRight)) return new IntPoint(1, 0);
            if (HasTag(TileTag.SlopeUp)) return new IntPoint(0, -1);
            if (HasTag(TileTag.SlopeDown)) return new IntPoint(0, 1);
            if (HasTag(TileTag.SlopeUpLeft)) return new IntPoint(-1, -1);
            if (HasTag(TileTag.SlopeUpRight)) return new IntPoint(1, -1);
            if (HasTag(TileTag.SlopeDownLeft)) return new IntPoint(-1, 1);
            if (HasTag(TileTag.SlopeDownRight)) return new IntPoint(1, 1);
            return IntPoint.Zero;
        }

        public bool HasLedgeTag() => hasLedgeTag;

        public bool IsCliff() => hasLedgeTag || !slopeDir.IsZero() || HasTag(TileTag.LedgeHeightContributor);

        bool GetHasLedgeTag()
        {
            return HasTag(TileTag.LedgeLeft)
                || HasTag(TileTag.LedgeRight)
                || HasTag(TileTag.LedgeUp)
                || HasTag(TileTag.LedgeDown)
                || HasTag(TileTag.LedgeUpLeft)
                || HasTag(TileTag.LedgeUpRight)
                || HasTag(TileTag.LedgeDownLeft)
                || HasTag(TileTag.LedgeDownRight);
        }

        public bool LedgeMatchesMoveDir(FdPoint moveAmount)
        {
            if (HasTag(TileTag.LedgeLeft)) return moveAmount.x < 0;
            if (HasTag(TileTag.LedgeRight)) return moveAmount.x > 0;
            if (HasTag(TileTag.LedgeUp)) return moveAmount.y < 0;
            if (HasTag(TileTag.LedgeDown)) return moveAmount.y > 0;
            if (HasTag(TileTag.LedgeUpLeft)) return moveAmount.x <= 0 && moveAmount.y <= 0 && (moveAmount.x < 0 || moveAmount.y < 0);
            if (HasTag(TileTag.LedgeUpRight)) return moveAmount.x >= 0 && moveAmount.y <= 0 && (moveAmount.x > 0 || moveAmount.y < 0);
            if (HasTag(TileTag.LedgeDownLeft)) return moveAmount.x <= 0 && moveAmount.y >= 0 && (moveAmount.x < 0 || moveAmount.y > 0);
            if (HasTag(TileTag.LedgeDownRight)) return moveAmount.x >= 0 && moveAmount.y >= 0 && (moveAmount.x > 0 || moveAmount.y > 0);
            return false;
        }

        // Projectiles treat a slope going downhill as a ledge. Characters only use real ledge tags
        public bool SlopeMatchesMoveDir(FdPoint moveAmount)
        {
            return (slopeDir.x * moveAmount.x.sign) + (slopeDir.y * moveAmount.y.sign) > 0;
        }

        public bool HasAnyTag(List<string> tagsList)
        {
            for (int i = 0; i < tagsList.Count; i++)
            {
                if (HasTag(tagsList[i]))
                {
                    return true;
                }
            }

            return false;
        }

        public bool CanLand()
        {
            return hitboxMode == TileHitboxMode.None && !HasTag(TileTag.Water);
        }

        public bool IsDiagonalHitbox()
        {
            return hitboxMode == TileHitboxMode.DiagBotLeft || hitboxMode == TileHitboxMode.DiagBotRight || hitboxMode == TileHitboxMode.DiagTopLeft || hitboxMode == TileHitboxMode.DiagTopRight;
        }
    }
}
