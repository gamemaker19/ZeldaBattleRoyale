namespace Royale2D
{
    public class UsePotionBNEligibility
    {
        readonly Bot bot;

        public UsePotionBNEligibility(Bot bot)
        {
            this.bot = bot;
        }

        // Cheap enough to check every time, so dumb bots use it too. Checked after CombatBN since drinking mid-fight leaves the bot open
        public bool IsEligible(out UsePotionBN? usePotionBN)
        {
            usePotionBN = null;
            if (bot.behaviorNode is UsePotionBN current)
            {
                usePotionBN = current;
                return true;
            }

            ItemType? potion = GetPotionToUse(bot.character);
            if (potion == null)
            {
                return false;
            }

            usePotionBN = new UsePotionBN(bot, potion.Value);
            return true;
        }

        // Blue only when both are low, so it isn't spent when a red or green would do
        static ItemType? GetPotionToUse(Character character)
        {
            bool lowOnHealth = BotItemInfos.IsLowOnHealth(character);
            bool lowOnMagic = BotItemInfos.IsLowOnMagic(character);
            Inventory inventory = character.inventory;

            if (lowOnHealth && lowOnMagic && inventory.HasItem(ItemType.bluePotion)) return ItemType.bluePotion;
            if (lowOnHealth)
            {
                if (inventory.HasItem(ItemType.redPotion)) return ItemType.redPotion;
                if (inventory.HasItem(ItemType.bluePotion)) return ItemType.bluePotion;
            }
            if (lowOnMagic)
            {
                if (inventory.HasItem(ItemType.greenPotion)) return ItemType.greenPotion;
                if (inventory.HasItem(ItemType.bluePotion)) return ItemType.bluePotion;
            }
            return null;
        }
    }

    public class UsePotionBN : BehaviorNode
    {
        // Long enough to wait out a hurt or other state that blocks item use, short enough to not get stuck on it
        const int MaxFrames = 180;

        readonly ItemType potion;
        bool drinking;
        int elapsedFrames;

        public UsePotionBN(Bot bot, ItemType potion) : base(bot)
        {
            this.potion = potion;
        }

        public override BehaviorInputs Update()
        {
            inputs.Clear();

            // Before the timeout, which is only for getting to drink, so a long drink isn't cut short
            if (character.charState is PotionState)
            {
                drinking = true;
                return inputs;
            }

            elapsedFrames++;
            if (elapsedFrames > MaxFrames)
            {
                status = BehaviorStatus.Aborted;
                return inputs;
            }

            if (drinking)
            {
                status = BehaviorStatus.Done;
                return inputs;
            }

            if (character.charState is not IdleState)
            {
                return inputs;
            }

            int slot = character.inventory.GetFirstSelectableItemSlot(potion);
            if (slot == -1)
            {
                status = BehaviorStatus.Aborted;
                return inputs;
            }

            inputs.pressed.Add(Control.GetSelectItemControl(slot));
            inputs.pressed.Add(Control.Item);
            return inputs;
        }
    }
}
