namespace Royale2D
{
    // A one frame press layered over whatever the current BN is doing, i.e. taking a shot that lines up on its own.
    // Bot runs them after the BN in priority order, and the first one that fires wins
    public abstract class BotReflex
    {
        protected readonly Bot bot;
        protected Character character => bot.character;
        protected World world => bot.world;

        protected BotReflex(Bot bot)
        {
            this.bot = bot;
        }

        // Adds its presses to the BN's inputs and returns true if it fired this frame
        public abstract bool TryAddInputs(BehaviorInputs inputs);

        public static bool IsDirection(string control)
        {
            return control == Control.Left || control == Control.Right || control == Control.Up || control == Control.Down;
        }

        public static void RemoveDirections(BehaviorInputs inputs)
        {
            inputs.held.RemoveAll(IsDirection);
        }

        // Each axis -1, 0 or 1
        public static IntPoint GetHeldDir(BehaviorInputs inputs)
        {
            IntPoint dir = IntPoint.Zero;
            if (inputs.held.Contains(Control.Left)) dir.x = -1;
            else if (inputs.held.Contains(Control.Right)) dir.x = 1;
            if (inputs.held.Contains(Control.Down)) dir.y = 1;
            else if (inputs.held.Contains(Control.Up)) dir.y = -1;
            return dir;
        }
    }

    // Something lifted gets thrown right away, except an unarmed smart bot that lifts a bush, pot, rock or sign with an enemy around holds
    // onto it as a weapon to throw at them (BotWeapons.lifted), but only for a while, so it doesn't chase someone forever with a bush.
    // Not bombs or cuccos, which don't hurt on contact
    public class ClearBlockingStateReflex : BotReflex
    {
        const int MaxLiftedWeaponFrames = 4 * 60;

        LiftState? liftState;
        int liftStartFrame;
        bool enemyNearbyAtLift;

        public ClearBlockingStateReflex(Bot bot) : base(bot)
        {
        }

        public bool IsHoldingLiftedWeapon()
        {
            return character.charState is LiftState current && current == liftState && current.liftedActor is LiftedTile && enemyNearbyAtLift && bot.isSmart
                && !character.inventory.HasAttackingWeapon() && bot.updateFrame - liftStartFrame < MaxLiftedWeaponFrames;
        }

        public override bool TryAddInputs(BehaviorInputs inputs)
        {
            if (character.charState is LiftState current)
            {
                if (current != liftState)
                {
                    liftState = current;
                    liftStartFrame = bot.updateFrame;
                    enemyNearbyAtLift = IsEnemyNearby();
                }
                // The path detours around bushes, pots and somaria blocks while carrying. One with no way around gets the held one thrown
                // before walking into it
                if (IsHoldingLiftedWeapon() && bot.behaviorNode?.GetCurrentPathData()?.IsObstructedJustAhead() != true) return false;
            }
            else
            {
                liftState = null;
                if (character.charState is not DialogState and not LiftHeavyState) return false;
            }

            inputs.pressed.Add(Control.Action);
            return true;
        }

        bool IsEnemyNearby()
        {
            IntRect scanRect = IntRect.CreateWHCentered(character.pos.x.intVal, character.pos.y.intVal, Game.ClassicScreenW, Game.ScreenH);
            foreach (Character enemy in world.characters)
            {
                if (enemy.section == character.section && scanRect.ContainsPoint(enemy.pos.ToIntPoint()) && BotTargeter.IsValidEnemyTarget(bot, enemy)) return true;
            }
            return false;
        }
    }

    // Breaking a crystal leaves the bot open, so it backs out when an enemy closes in, unless the crystal is about to burst anyway
    public class CancelCrystalBreakReflex : BotReflex
    {
        const int MinFramesLeft = 45;
        public const int EnemyRange = 128;

        public CancelCrystalBreakReflex(Bot bot) : base(bot)
        {
        }

        public override bool TryAddInputs(BehaviorInputs inputs)
        {
            if (character.charState is not CrystalBreakState state || state.GetFramesLeft() <= MinFramesLeft || !IsEnemyWithin(bot, EnemyRange)) return false;
            inputs.pressed.Add(Control.Attack);
            return true;
        }

        public static bool IsEnemyWithin(Bot bot, int range)
        {
            Character character = bot.character;
            foreach (Character other in bot.world.characters)
            {
                if (other != character && other.section == character.section && other.IsAlive() && !other.IsRespawning() && !character.IsAlliedWith(other)
                    && !other.magicCapeOn && !other.IsHiddenInBush() && other.pos.DistanceTo(character.pos) <= range)
                {
                    return true;
                }
            }
            return false;
        }
    }

    // The Byrna ring and the cape drain magic for as long as they're up, so they come off once the bot hasn't been hurt in a while and
    // no enemy is close enough to be a threat. Further than the range the ring is cast at, so it doesn't flip on and off around the edge
    public class TakeOffProtectionReflex : BotReflex
    {
        public TakeOffProtectionReflex(Bot bot) : base(bot)
        {
        }

        public override bool TryAddInputs(BehaviorInputs inputs)
        {
            if (inputs.pressed.Count > 0 || character.charState is not IdleState || DefensiveReflex.WasHurtRecently(character)) return false;
            ItemType? itemType = character.bryanaRing != null ? ItemType.caneOfBryana : character.magicCapeOn ? ItemType.cape : null;
            if (itemType == null) return false;
            int slot = character.inventory.GetFirstSelectableItemSlot(itemType.Value);
            if (slot < 0) return false;

            int keepRange = BotWeapons.BryanaMaxRange * 3 / 2;
            foreach (Character other in world.characters)
            {
                if (other != character && other.IsAlive() && !other.IsRespawning() && other.section == character.section && !character.IsAlliedWith(other)
                    && other.pos.DistanceTo(character.pos) <= keepRange)
                {
                    return false;
                }
            }

            inputs.pressed.Add(Control.GetSelectItemControl(slot));
            inputs.pressed.Add(Control.Item);
            return true;
        }
    }

    // Grabs a field item the bot happens to walk over or into, whatever it's doing, as long as CollectItemBN would want it too
    // and no slot has to be dropped for it
    public class PickUpPassedFieldItemReflex : BotReflex
    {
        public PickUpPassedFieldItemReflex(Bot bot) : base(bot)
        {
        }

        public override bool TryAddInputs(BehaviorInputs inputs)
        {
            if (inputs.pressed.Count > 0 || !bot.isSmart || bot.behaviorNode is CollectItemBN || character.charState is not IdleState idleState) return false;
            if (idleState.GetPotentialAction()?.GetCollectingFieldItem() is not FieldItem fieldItem) return false;

            InventoryItem item = fieldItem.inventoryItem;
            if (bot.unpickupableFieldItems.Contains(fieldItem)
                || !bot.inventoryManager.CanCollect(item)
                || bot.inventoryManager.NeedsDropBeforeCollect(item)
                || bot.inventoryManager.GetPickupScore(item) <= 0)
            {
                return false;
            }

            inputs.pressed.Add(Control.Action);
            return true;
        }
    }
}
