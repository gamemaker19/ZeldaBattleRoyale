namespace Royale2D
{
    // After being hurt by an enemy: the magic mirror to get away when low on health, otherwise the Byrna ring or else the cape.
    // Overrides whatever the BN pressed, since getting out of danger comes first. See TakeOffProtectionReflex for taking them off
    public class DefensiveReflex : BotReflex
    {
        const int HurtRecentlyFrames = 120;

        public DefensiveReflex(Bot bot) : base(bot)
        {
        }

        // Compared this way round since the frame is int.MinValue until the first hit, which would overflow the subtraction
        public static bool WasHurtRecently(Character character, int frames = HurtRecentlyFrames)
        {
            return character.damagableComponent.lastHitByEnemyFrame > character.world.frameNum - frames;
        }

        public override bool TryAddInputs(BehaviorInputs inputs)
        {
            if (!WasHurtRecently(character) || character.charState is not IdleState || bot.behaviorNode is BattleBusBN) return false;

            int slot = GetDefensiveItemSlot();
            if (slot < 0) return false;

            inputs.Clear();
            inputs.pressed.Add(Control.GetSelectItemControl(slot));
            inputs.pressed.Add(Control.Item);
            return true;
        }

        int GetDefensiveItemSlot()
        {
            Inventory inventory = character.inventory;
            if (BotItemInfos.IsLowOnHealth(character) && inventory.GetFirstSelectableItemSlot(ItemType.magicMirror) is int mirrorSlot && mirrorSlot >= 0
                && character.CanUseItem(ItemType.magicMirror) && MagicMirrorState.TryGetWarpDestination(character, out _, out _))
            {
                return mirrorSlot;
            }

            // Pressing either again with it up would take it off
            if (!character.CanUseItems() || character.bryanaRing != null || character.magicCapeOn || character.magic.value < CaneOfBryanaState.MagicCost) return -1;

            int bryanaSlot = inventory.GetFirstSelectableItemSlot(ItemType.caneOfBryana);
            return bryanaSlot >= 0 ? bryanaSlot : inventory.GetFirstSelectableItemSlot(ItemType.cape);
        }
    }
}
