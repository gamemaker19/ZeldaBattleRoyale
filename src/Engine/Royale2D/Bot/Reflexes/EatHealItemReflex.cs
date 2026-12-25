namespace Royale2D
{
    // Eats a bottled fish when low. Eats a heart piece when it wouldn't overheal, either to deny it to a master sword user targeting the bot or, for bots with the
    // habit, when low with no other healing to fall back on. Eating takes holding the item key, which any hit interrupts, so it only starts with no enemy close.
    // The bot keeps moving as its BN wants (unless eating roots it), but holds off on attacking until it's done
    public class EatHealItemReflex : BotReflex
    {
        const int CooldownFrames = 30;
        const int EatsWhenLowChancePercent = 50;
        const int HumanTargetingRange = 128;
        // About how far an enemy closing in gets before the hold is done
        const int MinEnemyRange = 64;
        // Past the hold itself, for the delay before inputs take effect
        static readonly int MaxEatFrames = PlaytestFlags.ConsumeFrames + 10;

        readonly BotCooldown cooldown;
        // Not character.rng, see EvadeStormBNEligibility.GetRng for why
        readonly bool eatsWhenLow = Random.Shared.Next(100) < EatsWhenLowChancePercent;

        InventoryItem? eatingItem;
        int eatingItemStartQuantity;
        int eatStartHealth;
        int eatStartFrame;
        int lastEatUpdateFrame;

        public EatHealItemReflex(Bot bot) : base(bot)
        {
            cooldown = new BotCooldown(bot, CooldownFrames);
        }

        public override bool TryAddInputs(BehaviorInputs inputs)
        {
            if (eatingItem != null)
            {
                if (CanKeepEating(eatingItem, inputs))
                {
                    AddHoldInputs(inputs);
                    return true;
                }
                eatingItem = null;
                cooldown.MarkChecked();
                return false;
            }

            // Using an item takes the cape off
            if (!CanEatNow(inputs) || character.magicCapeOn || !cooldown.IsReady()) return false;

            return TryEat(inputs, ItemType.bottledCookedFish, Items.BottledCookedFishHeal)
                || TryEat(inputs, ItemType.bottledFish, Items.BottledFishHeal)
                || TryEat(inputs, ItemType.heartPiece, Items.HeartPieceHeal);
        }

        // CombatBN can press on every idle frame, so waiting for a free frame would mean never eating in a fight
        bool CanEatNow(BehaviorInputs inputs)
        {
            return (inputs.pressed.Count == 0 || bot.behaviorNode is CombatBN) && character.charState is IdleState or ConsumeState && bot.behaviorNode is not DodgeBN and not BattleBusBN;
        }

        bool CanKeepEating(InventoryItem item, BehaviorInputs inputs)
        {
            // A gap means a higher priority reflex fired, which let go of the item key
            if (bot.updateFrame != lastEatUpdateFrame + 1 || !CanEatNow(inputs)) return false;
            bool isEaten = !character.inventory.items.Contains(item) || item.quantity < eatingItemStartQuantity;
            bool wasHit = character.health.value < eatStartHealth;
            return !isEaten && !wasHit && world.frameNum - eatStartFrame <= MaxEatFrames;
        }

        void AddHoldInputs(BehaviorInputs inputs)
        {
            inputs.pressed.Clear();
            inputs.held.Add(Control.Item);
            lastEatUpdateFrame = bot.updateFrame;
        }

        bool TryEat(BehaviorInputs inputs, ItemType itemType, int healAmount)
        {
            if (!character.CanUseItem(itemType)) return false;
            int slot = character.inventory.GetFirstSelectableItemSlot(itemType);
            if (slot < 0 || healthAfterPendingHeal + healAmount > character.health.maxValue) return false;

            bool wantsToEat = itemType == ItemType.heartPiece ? WantsToEatHeartPieceWhenLow() || IsTargetedByMasterSwordUser() : IsLow();
            if (!wantsToEat || CancelCrystalBreakReflex.IsEnemyWithin(bot, MinEnemyRange)) return false;

            eatingItem = character.inventory.items[slot]!;
            eatingItemStartQuantity = eatingItem.quantity;
            eatStartHealth = character.health.value;
            eatStartFrame = world.frameNum;
            AddHoldInputs(inputs);
            inputs.pressed.Add(Control.GetSelectItemControl(slot));
            inputs.pressed.Add(Control.Item);
            bot.BotLog($"Eating {itemType} at {character.health.value}/{character.health.maxValue} health");
            return true;
        }

        int healthAfterPendingHeal => character.health.value + Math.Max(character.health.amountToAdd, 0);

        bool IsLow()
        {
            return healthAfterPendingHeal <= character.health.maxValue / 2;
        }

        bool IsTargetedByMasterSwordUser()
        {
            return world.masterSwordTracker.GetMinimapShownHolder() is Character holder && IsTargetedBy(holder);
        }

        // A human has no target to read, so being close enough is the best sign of one
        bool IsTargetedBy(Character other)
        {
            if (other.IsBotOrTakeover()) return other.bot.behaviorNode is CombatBN combatBN && combatBN.target == character;
            return other.section == character.section && !character.IsAlliedWith(other) && other.pos.DistanceTo(character.pos) <= HumanTargetingRange;
        }

        bool WantsToEatHeartPieceWhenLow()
        {
            return eatsWhenLow && IsLow() && !HasHealingItem();
        }

        bool HasHealingItem()
        {
            Inventory inventory = character.inventory;
            return inventory.HasItem(ItemType.redPotion) || inventory.HasItem(ItemType.bluePotion) || inventory.HasItem(ItemType.bottledFairy);
        }
    }
}
