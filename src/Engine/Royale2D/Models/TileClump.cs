using Shared;

using System.Text.Json.Serialization;

namespace Royale2D
{
    public class TileClump
    {
        public int[,] tileIds = null!;
        public string name = "";
        public string properties = "";
        public string tags = "";
        public string transformTileClumpNameCsv = "";

        public string transformClumpName = "";
        // Support a few alternate clumps to transform into
        public string transformClumpName2 = "";
        public string transformClumpName3 = "";
        public string transformClumpName4 = "";

        public string transformSound = "";
        public string liftSprite = "";
        public string breakSound = "";
        public string breakSprite = "";
        [JsonIgnore] public DamagerType liftDamagerType = DamagerType.sword1;
        [JsonIgnore] public bool isHeavy;
        // From the name (case sensitive), i.e. TreeNoAppleNoBee. Trees without apples drop hearts instead, which never swarm
        [JsonIgnore] public bool noApple;
        [JsonIgnore] public bool noBee;
        // Picks numbered variants of the convention break sprite (i.e. grass_break2), like wade_grass. See Assets.GetTileSpriteName
        [JsonIgnore] TileData? breakSpriteVariantTile;

        public List<TileClumpSubsectionModel> subsections = [];
        [JsonIgnore] public List<string> tagsList = [];
        // Cracked walls, and rock piles hiding an entrance: which cells are walkable once open, since the open clump usually keeps solid edges.
        // Null if unknown
        [JsonIgnore] public bool[,]? walkableOnceOpened;

        public int rows => tileIds.GetLength(0);
        public int cols => tileIds.GetLength(1);

        public void Init(Dictionary<int, TileData> tileDatas)
        {
            if (transformTileClumpNameCsv.IsSet())
            {
                string[] pieces = transformTileClumpNameCsv.Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);
                transformClumpName = pieces[0];
                transformClumpName2 = pieces.SafeGet(1) ?? "";
                transformClumpName3 = pieces.SafeGet(2) ?? "";
                transformClumpName4 = pieces.SafeGet(3) ?? "";
            }

            AutoSetFieldsFromNamingConventions(tileDatas);
            ParseFromProperties();
        }

        // Needs every clump loaded, since it reads the clump this one transforms into
        public void InitWalkableOnceOpened(Dictionary<string, TileClump> tileClumps, Dictionary<int, TileData> tileDatas)
        {
            bool isRockPile = HasTag(TileClumpTags.RockPile);
            if (!isRockPile && !HasTag(TileClumpTags.CrackedWall) && !HasTag(TileClumpTags.SuperCrackedWall)) return;
            if (!tileClumps.TryGetValue(isRockPile ? transformClumpName2 : transformClumpName, out TileClump? opened) || opened.rows != rows || opened.cols != cols) return;

            walkableOnceOpened = new bool[rows, cols];
            for (int i = 0; i < rows; i++)
            {
                for (int j = 0; j < cols; j++)
                {
                    walkableOnceOpened[i, j] = tileDatas.TryGetValue(opened.tileIds[i, j], out TileData? tile) && tile.hitboxMode == TileHitboxMode.None;
                }
            }
        }

        public string GetBreakSpriteName() => Assets.GetTileSpriteName(breakSprite, breakSpriteVariantTile);

        public void RefreshTagsList()
        {
            tagsList = tags.Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries).ToList();
        }

        public bool HasTag(string tag)
        {
            return tagsList.Contains(tag);
        }

        public bool HasAnyTag(List<string> tagsToFind)
        {
            for (int i = 0; i < tagsToFind.Count; i++)
            {
                if (HasTag(tagsToFind[i]))
                {
                    return true;
                }
            }

            return false;
        }

        public bool CheckIfClumpMatches(TileData[,] otherTiles, int i, int j)
        {
            for (int k = 0; k < rows; k++)
            {
                for (int l = 0; l < cols; l++)
                {
                    if (i + k >= otherTiles.GetLength(0) || j + l >= otherTiles.GetLength(1))
                    {
                        return false;
                    }
                    if (tileIds[k, l] != otherTiles[i + k, j + l].id)
                    {
                        return false;
                    }
                }
            }
            return true;
        }

        public void ParseFromProperties()
        {
            properties.Split(new[] { "\r\n", "\n", "\r" }, StringSplitOptions.RemoveEmptyEntries).ToList().ForEach(property =>
            {
                string[] split = property.Split('=');
                string key = split[0];
                string value = split[1];
                switch (key)
                {
                    case "liftsprite":
                        liftSprite = value;
                        break;
                    case "breaksprite":
                        breakSprite = value;
                        breakSpriteVariantTile = null;
                        break;
                    case "damager":
                        liftDamagerType = Enum.Parse<DamagerType>(value);
                        break;
                    case "heavy":
                        isHeavy = bool.Parse(value);
                        break;
                }
            });
        }

        // Methods like these promote "convention over configuration", reducing configuration required of tile clumps in the editor.
        // However it's a hotly contested subject, and there is an argument explicit is better. We can always respect manual config
        // by IsSet() checks for some cases like liftables where there is more variation and only setting if it doesn't exist.
        public void AutoSetFieldsFromNamingConventions(Dictionary<int, TileData> tileDatas)
        {
            if (tags.Unset())
            {
                tags = TileClumpTags.GetTagsFromName(name);
            }
            RefreshTagsList();
            noApple = name.Contains("NoApple");
            noBee = name.Contains("NoBee");
            if (HasTag(TileClumpTags.Chest))
            {
                if (!transformClumpName.IsSet()) transformClumpName = name.TrimEndDigits() + "Open";
                transformSound = "chest open";
            }
            if (HasTag(TileClumpTags.Door))
            {
                if (!transformClumpName.IsSet()) transformClumpName = name.TrimEndDigits() + "Open";
                transformSound = "door open";
            }
            if (HasTag(TileClumpTags.CrackedWall) || HasTag(TileClumpTags.SuperCrackedWall))
            {
                if (!transformClumpName.IsSet()) transformClumpName = name.TrimEndDigits() + "Open";
            }
            if (HasTag(TileClumpTags.Liftable))
            {
                if (!transformClumpName.IsSet())
                {
                    transformClumpName = name + "Base";
                }
            }
            if (HasTag(TileClumpTags.Cuttable))
            {
                transformClumpName = name + "Base";
                breakSprite = "grass_break";
                breakSpriteVariantTile = tileDatas.GetValueOrDefault(tileIds[0, 0]);
            }
            if (HasTag(TileClumpTags.Bush))
            {
                breakSound = "grass destroyed";
            }
            if (HasTag(TileClumpTags.TallGrass))
            {
                breakSound = "grass destroyed";
            }
            if (!breakSound.IsSet())
            {
                breakSound = "rock break";
            }
        }
    }

    public class TileClumpTags
    {
        public const string Sign = "sign";
        public const string Stake = "stake";
        public const string Bush = "bush";
        public const string Pot = "pot";
        public const string Rock = "rock";
        public const string RockPile = "rockpile";
        public const string Chest = "chest";
        public const string Door = "door";
        public const string TallGrass = "tallgrass";
        public const string CrackedWall = "crackedwall";
        // Only super bombs break these
        public const string SuperCrackedWall = "supercrackedwall";
        public const string Cuttable = "cuttable";
        public const string Liftable = "liftable";
        public const string LiftableGlove1 = "liftableglove1";
        public const string LiftableGlove2 = "liftableglove2";
        public const string Bed = "bed";
        public const string Flammable = "flammable";
        // Dashing or rolling into these shakes out items or pickups. See ShakableTree
        public const string Tree = "tree";

        public static string GetTagsFromName(string name)
        {
            if (name.StartsWith("Bush") && !name.EndsWith("Base"))
            {
                return Bush + "," + Cuttable + "," + Liftable + "," + Flammable;
            }
            else if ((name.StartsWith("ChestSmall") || name.StartsWith("ChestBig")) && !name.EndsWith("Open"))
            {
                return Chest;
            }
            else if (name.StartsWith("Grass") && !name.EndsWith("Base"))
            {
                return TallGrass + "," + Cuttable + "," + Flammable;
            }
            else if (name.StartsWith("Door") && !name.EndsWith("Open"))
            {
                return Door;
            }
            else if (name.StartsWith("CW") && !name.EndsWith("Open"))
            {
                return CrackedWall + ",";
            }
            else if (name.StartsWith("SCW") && !name.EndsWith("Open"))
            {
                return SuperCrackedWall;
            }
            else if (name.StartsWith("Pot") && !name.EndsWith("Base"))
            {
                return Pot + "," + Liftable;
            }
            else if (name.StartsWith("Rock") && name.Contains("Gray") && !name.EndsWith("Base"))
            {
                return Rock + "," + Liftable + "," + LiftableGlove1;
            }
            else if (name.StartsWith("Rock") && name.Contains("Black") && !name.EndsWith("Base"))
            {
                return Rock + "," + Liftable + "," + LiftableGlove2;
            }
            else if (name.StartsWith("RockPile"))
            {
                return RockPile;
            }
            else if (name.StartsWith("Sign") && !name.EndsWith("Base"))
            {
                return Sign + "," + Liftable;
            }
            else if (name.StartsWith("Stake") && !name.EndsWith("Down"))
            {
                return Stake;
            }
            else if (name.StartsWith("Bed") && !name.EndsWith("Used"))
            {
                return Bed;
            }
            else if (name.StartsWith("Tree"))
            {
                return Tree;
            }
            return "";
        }
    }

    public struct TileClumpInstance
    {
        public TileClump tileClump;
        public int i1;
        public int j1;
        public int i2;
        public int j2;

        public TileClumpInstance(TileClump tileClump, int i1, int j1)
        {
            this.tileClump = tileClump;
            this.i1 = i1;
            this.j1 = j1;
            i2 = i1 + (tileClump.rows - 1);
            j2 = j1 + (tileClump.cols - 1);
        }

        public string GetKey()
        {
            return tileClump.name + ":" + i1 + "," + j1 + "," + i2 + "," + j2;
        }

        public int GetPixelWidth()
        {
            return 8 * (j2 - j1 + 1);
        }

        public int GetPixelHeight()
        {
            return 8 * (i2 - i1 + 1);
        }

        public int GetTileWidth()
        {
            return j2 - j1 + 1;
        }

        public int GetTileHeight()
        {
            return i2 - i1 + 1;
        }

        public FdPoint GetCenterPos()
        {
            return new FdPoint(
                8 * (j1 + ((j2 - j1 + 1) / 2)),
                8 * (i1 + ((i2 - i1 + 1) / 2))
            );
        }
    }
}
