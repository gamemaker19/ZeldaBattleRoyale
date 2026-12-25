namespace Royale2D
{
    public class ReadBookBNEligibility
    {
        readonly Bot bot;

        Character character => bot.character;

        public ReadBookBNEligibility(Bot bot)
        {
            this.bot = bot;
        }

        // Cheap enough to check every time. Only for bots whose every attack runs on magic they don't have, with no enemy around
        public bool IsEligible(out ReadBookBN? readBookBN)
        {
            readBookBN = null;
            if (bot.behaviorNode is ReadBookBN current)
            {
                readBookBN = current;
                return true;
            }

            if (character.inventory.GetFirstSelectableItemSlot(ItemType.bookOfMudora) == -1 || bot.inventoryManager.HasAttackingWeapon() || !BotItemInfos.UsesMagic(character)
                || !character.CanUseItem(ItemType.bookOfMudora) || character.charState is SwimState || ReadBookBN.ShouldStopReading(bot))
            {
                return false;
            }

            readBookBN = new ReadBookBN(bot);
            return true;
        }
    }

    // Reads the Book of Mudora over and over until magic is full. ClearBlockingStateReflex turns the pages
    public class ReadBookBN : BehaviorNode
    {
        // Long enough to wait out a hurt or other state that blocks item use, short enough to not get stuck on it
        const int MaxFramesToOpen = 180;
        const int EnemyRange = 160;

        int framesToOpen;

        public ReadBookBN(Bot bot) : base(bot)
        {
        }

        // Reading can't be done while moving, so it's only worth it with no enemy around and safe from the storm through the next shrink
        public static bool ShouldStopReading(Bot bot)
        {
            Character character = bot.character;
            return character.magic.GetTargetValue() >= character.magic.maxValue || character.bunnyComponent.IsUnderStormEffect()
                || !MoveToStormCenterBN.IsInNextSafeZone(bot) || CancelCrystalBreakReflex.IsEnemyWithin(bot, EnemyRange);
        }

        public override BehaviorInputs Update()
        {
            inputs.Clear();

            if (ShouldStopReading(bot))
            {
                if (character.charState is ReadBookState) inputs.pressed.Add(Control.Attack);
                status = BehaviorStatus.Done;
                return inputs;
            }

            if (character.charState is ReadBookState)
            {
                framesToOpen = 0;
                return inputs;
            }

            framesToOpen++;
            if (framesToOpen > MaxFramesToOpen)
            {
                status = BehaviorStatus.Aborted;
                return inputs;
            }

            if (character.charState is not IdleState)
            {
                return inputs;
            }

            int slot = character.inventory.GetFirstSelectableItemSlot(ItemType.bookOfMudora);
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
