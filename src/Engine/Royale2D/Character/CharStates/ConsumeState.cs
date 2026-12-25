namespace Royale2D
{
    // Stands still while holding the item key to eat a hold to use item, see PlaytestFlags.ConsumeAnim. Releasing, changing the selected item or
    // getting hit cancels it
    public class ConsumeState : CharState
    {
        readonly InventoryItem consumedItem;
        readonly string drawboxTag;
        // Counts the press that started this
        int heldFrames = 1;

        public ConsumeState(Character character, InventoryItem consumedItem) : base(character)
        {
            this.consumedItem = consumedItem;
            drawboxTag = consumedItem.itemType switch
            {
                ItemType.bottledFish => "fish",
                ItemType.bottledCookedFish => "cookedFish",
                _ => "heartPiece",
            };
            baseSpriteName = "char_consume";
            softCollidable = true;
            enterVoiceSound = "eat";
            canEnterAsBunny = consumedItem.item.usableAsBunny;
        }

        public override void Update()
        {
            base.Update();

            if (character.inventory.selectedItem != consumedItem || !input.IsHeld(Control.Item))
            {
                ChangeState(new IdleState(character));
                return;
            }

            heldFrames++;
            if (heldFrames >= PlaytestFlags.ConsumeFrames)
            {
                ChangeState(new IdleState(character));
                character.inventory.UseSelectedItem(Control.Item);
            }
            else if (character.IsMainChar())
            {
                character.world.hud.SetHoldToUseAlert(heldFrames, PlaytestFlags.ConsumeFrames);
            }
        }

        public override void OnEnter()
        {
            base.OnEnter();
            character.tagsToHide.Remove(drawboxTag);
        }

        public override void OnExit()
        {
            base.OnExit();
            character.tagsToHide.Add(drawboxTag);
        }
    }
}
