using Shared;

namespace Royale2D
{
    public class ShovelState : CharState
    {
        public const int DigBlockTiles = 2;
        const string DirtDrawboxTag = "dirt";
        const int DigFrameIndex = 2;
        // Dig pos offset from the character's center, x flipped by facing
        public const int DigOffsetX = 8;
        public const int DigOffsetY = 4;
        static readonly Fd PickupSpeed = Fd.New(0.75f);
        static readonly Fd PickupZVel = Fd.New(1.5f);

        public ShovelState(Character character) : base(character)
        {
            baseSpriteName = "char_shovel";
            banPickups = true;
            idleOnAnimEnd = true;
            enterVoiceSound = "dig";
        }

        public override void Update()
        {
            base.Update();

            if (character.frameIndex >= DigFrameIndex && !once)
            {
                once = true;
                FdPoint digPos = GetDigPos(character);
                if (TryDig(digPos))
                {
                    character.tagsToHide.Remove(DirtDrawboxTag);
                }
                else
                {
                    character.PlaySound("tink");
                    new Anim(character, digPos, "hammer_hit");
                }
            }
        }

        public override void OnExit()
        {
            base.OnExit();
            if (!character.tagsToHide.Contains(DirtDrawboxTag)) character.tagsToHide.Add(DirtDrawboxTag);
        }

        public static FdPoint GetDigPos(Character character)
        {
            return character.GetCenterPos().AddXY(DigOffsetX * character.xDir, DigOffsetY);
        }

        // The top left tile coords of the 16x16 aligned 2x2 grid containing the dig pos
        public static GridCoords GetDigBlockCoords(FdPoint digPos)
        {
            int digBlockPixels = DigBlockTiles * 8;
            return new GridCoords(digPos.y.intVal / digBlockPixels * DigBlockTiles, digPos.x.intVal / digBlockPixels * DigBlockTiles);
        }

        public static FdPoint GetDigBlockCenter(GridCoords digBlockCoords)
        {
            return new FdPoint((digBlockCoords.j * 8) + (DigBlockTiles * 4), (digBlockCoords.i * 8) + (DigBlockTiles * 4));
        }

        public static bool IsDigBlockDiggable(WorldSectionLayer layer, GridCoords digBlockCoords)
        {
            for (int i = digBlockCoords.i; i < digBlockCoords.i + DigBlockTiles; i++)
            {
                for (int j = digBlockCoords.j; j < digBlockCoords.j + DigBlockTiles; j++)
                {
                    if (layer.GetTileInstance(i, j)?.tileData.HasTag(TileTag.Diggable) != true) return false;
                }
            }

            return true;
        }

        bool TryDig(FdPoint digPos)
        {
            WorldSectionLayer layer = character.baseLayer;
            GridCoords digBlockCoords = GetDigBlockCoords(digPos);
            if (!IsDigBlockDiggable(layer, digBlockCoords)) return false;

            int i1 = digBlockCoords.i;
            int j1 = digBlockCoords.j;

            int spriteVariant = layer.tileGrid[i1, j1].spriteVariant;
            string clumpName = spriteVariant == 0 ? "RockSmallBase" : $"RockSmall{spriteVariant}Base";
            if (!layer.tileClumps.TryGetValue(clumpName, out TileClump? clump) || clump.rows != 2 || clump.cols != 2)
            {
                Helpers.Assert(false, $"Shovel: tile clump {clumpName} doesn't exist or isn't 2x2", throwOnFailureInDebug: true);
                return false;
            }

            var clumpInstance = new TileClumpInstance(clump, i1, j1);
            for (int k = 0; k < 2; k++)
            {
                for (int l = 0; l < 2; l++)
                {
                    layer.TransformTile(i1 + k, j1 + l, clump.tileIds[k, l], clumpInstance);
                }
            }

            character.PlaySound("dig");

            FdPoint pickupPos = GetDigBlockCenter(digBlockCoords);
            FdPoint facingDir = new FdPoint(character.xDir, 0);
            if (character.section.digSpots.Remove(digBlockCoords))
            {
                InventoryItem item = character.world.itemRarityChart.CreateChestItem(character, rareOrHigher: false);
                var fieldItem = new FieldItem(character.section, pickupPos, item, facingDir * PickupSpeed, launchUp: true);
                fieldItem.zComponent.zVel = PickupZVel;
                character.PlaySound("secret");
                return true;
            }

            Actor? pickup = character.section.CreateRandomPickup(pickupPos, true, initDir: facingDir, nothingPercent: PickupRarityChart.ShovelNothingPercent);
            if (pickup is Collectable collectable)
            {
                collectable.zComponent.zVel = PickupZVel;
                collectable.AddComponent(new VelComponent(collectable, facingDir * PickupSpeed));
            }
            if (pickup != null)
            {
                character.PlaySound("zol");
            }

            return true;
        }
    }
}
