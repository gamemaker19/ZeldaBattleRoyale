namespace Royale2D
{
    // Eats a mushroom to turn back when transformed. Its protection would end with a second one (transforming the bot again), hence the cooldown
    public class EatMushroomReflex : BotReflex
    {
        const int CooldownFrames = 30;
        // The press lands next frame, so a transformation about to wear off could end first, and the mushroom would transform the bot instead
        const int MinBunnyFramesLeft = 3;

        readonly BotCooldown cooldown;

        public EatMushroomReflex(Bot bot) : base(bot)
        {
            cooldown = new BotCooldown(bot, CooldownFrames);
        }

        public override bool TryAddInputs(BehaviorInputs inputs)
        {
            if (character.bunnyComponent.bunnyTime < MinBunnyFramesLeft || character.charState is not IdleState || !character.CanUseItem(ItemType.mushroom)
                || !cooldown.IsReady() || bot.behaviorNode is BattleBusBN)
            {
                return false;
            }

            int slot = character.inventory.GetFirstSelectableItemSlot(ItemType.mushroom);
            if (slot < 0) return false;

            inputs.pressed.Clear();
            inputs.pressed.Add(Control.GetSelectItemControl(slot));
            inputs.pressed.Add(Control.Item);
            cooldown.MarkChecked();
            bot.BotLog($"Eating a mushroom with {character.bunnyComponent.bunnyTime} transformed frames left");
            return true;
        }
    }
}
