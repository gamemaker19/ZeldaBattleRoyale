namespace Royale2D
{
    public class CaneOfSomariaState : CharState
    {
        // Only making the block costs magic, splitting it is free
        public const int MagicCost = 4;

        bool makeBlock;
        InventoryItem? item;

        // Bots use the first cane
        public static int GetMagicCost(Character character)
        {
            int slot = character.inventory.GetFirstItemSlot(ItemType.caneOfSomaria);
            InventoryItem? cane = slot >= 0 ? character.inventory.items[slot] : null;
            return cane != null && character.GetCaneBlock(cane) != null ? 0 : MagicCost;
        }

        public CaneOfSomariaState(Character character) : base(character)
        {
            baseSpriteName = "char_cane";
            softCollidable = true;
            idleOnAnimEnd = true;
            item = character.inventory.selectedItem;
            makeBlock = item != null && character.GetCaneBlock(item) == null;
            if (makeBlock)
            {
                enterSound = "cane";
                magicCost = MagicCost;
            }
            else
            {
                character.PlaySound("sword beam");
            }
            enterVoiceSound = "somaria";
        }

        public override void Update()
        {
            base.Update();

            FdPoint? poi = character.GetFirstPOIOrNull();
            if (poi != null && !once && item != null)
            {
                once = true;
                if (makeBlock)
                {
                    character.AddCaneBlock(new CaneBlock(character, item, poi.Value));
                }
                else
                {
                    character.SplitCaneBlock(item);
                }
            }
        }

        public override bool CanChangeFrom(CharState oldState)
        {
            return oldState is IdleState;
        }
    }
}
