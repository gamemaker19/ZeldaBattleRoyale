using Shared;

namespace Royale2D
{
    // Shoots an enemy that happens to be lined up with one of the bot's projectile weapons, whatever the BN is doing. It turns to
    // shoot but never steps to line up, and only straight ahead in a cardinal direction, so every shot is a single press. That also
    // keeps the boomerang to straight throws, whose diagonal throw reads the held input later in the throw
    public class PotshotReflex : BotReflex
    {
        const int CooldownFrames = 60;
        // A shot that lines up stays lined up for a few frames, so there's no need to aim at everyone every frame
        const int ScanFrames = 4;

        readonly BotCooldown cooldown;
        readonly BotCooldown scanCooldown;
        readonly NoAllocList<BotWeaponSlot> weaponSlots = new(6);

        public PotshotReflex(Bot bot) : base(bot)
        {
            cooldown = new BotCooldown(bot, CooldownFrames);
            scanCooldown = new BotCooldown(bot, ScanFrames);
        }

        public override bool TryAddInputs(BehaviorInputs inputs)
        {
            // CombatBN already aims properly, and dodging or riding the bus shouldn't be interrupted
            if (inputs.pressed.Count > 0 || !bot.isSmart || character.charState is not IdleState and not LiftState ||!cooldown.IsReady() || !scanCooldown.IsReady() || !bot.IsAttackReady()
                || bot.behaviorNode is CombatBN or DodgeBN or BattleBusBN)
            {
                return false;
            }
            scanCooldown.MarkChecked();

            using var slotsContext = weaponSlots.Use();
            List<BotWeaponSlot> slots = slotsContext.list;
            IntRect scanRect = IntRect.CreateWHCentered(character.pos.x.intVal, character.pos.y.intVal, Game.ClassicScreenW, Game.ScreenH);
            foreach (Character enemy in world.characters)
            {
                if (enemy.section != character.section || !scanRect.ContainsPoint(enemy.pos.ToIntPoint()) || !BotTargeter.IsValidEnemyTarget(bot, enemy))
                {
                    continue;
                }

                if (slots.Count == 0)
                {
                    bot.inventoryManager.FillUsableWeapons(slots);
                    slots.RemoveAll(slot => !IsPotshotWeapon(slot.weapon));
                    if (slots.Count == 0) return false;
                }

                foreach (BotWeaponSlot slot in slots)
                {
                    if (!slot.weapon.CanUseOn(character, enemy)) continue;

                    BotAim aim = BotAimer.Evaluate(character, slot.weapon, enemy);
                    if (aim.type != BotAimType.Fire || (aim.dir.x != 0 && aim.dir.y != 0)) continue;

                    BotAimer.AddFireInputs(inputs, slot.slot, aim.dir);
                    cooldown.MarkChecked();
                    bot.MarkAttacked();
                    bot.BotLog($"Pot shot at {enemy.player.name} with {slot.weapon.itemType?.ToString() ?? "what it's carrying"}");
                    return true;
                }
            }
            return false;
        }

        // Projectiles only. The cane's first press only places its block, and the cooldown would leave it there before the press that splits it
        static bool IsPotshotWeapon(BotWeapon weapon)
        {
            return weapon.needsLineOfSight && weapon.itemType != ItemType.caneOfSomaria;
        }
    }
}
