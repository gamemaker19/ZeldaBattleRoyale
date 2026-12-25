namespace Royale2D
{
    // Swats a neutral or enemy bee in reach of a sword swing, the hammer or a punch, preferred in that order. Only turns
    // to face the bee, never steps toward it, and checks the whole attack's reach rather than where the bee will be when it lands
    public class SwatBeeReflex : BotReflex
    {
        const int CooldownFrames = 15;
        // Further than any of the attacks reach, so bees out of reach skip the hitbox checks
        const int ScanRange = 48;

        readonly BotCooldown cooldown;

        public SwatBeeReflex(Bot bot) : base(bot)
        {
            cooldown = new BotCooldown(bot, CooldownFrames);
        }

        public override bool TryAddInputs(BehaviorInputs inputs)
        {
            if (inputs.pressed.Count > 0 || character.charState is not IdleState || character.bunnyComponent.isBunny || !cooldown.IsReady()
                || bot.behaviorNode is DodgeBN or BattleBusBN)
            {
                return false;
            }

            foreach (Bee bee in character.section.bees)
            {
                if (!bee.IsHittable() || !bee.CanBeHurtBy(character) || bee.pos.DistanceTo(character.pos) > ScanRange) continue;
                if (!bee.colliderComponent.TryGetDamagableBoundingRect(out IntRect beeRect)) continue;

                if (TryAddSwatInputs(inputs, beeRect))
                {
                    cooldown.MarkChecked();
                    bot.BotLog($"Swatting a bee at {bee.pos}");
                    return true;
                }
            }
            return false;
        }

        enum SwatAttack
        {
            Swing,
            Hammer,
        }

        bool TryAddSwatInputs(BehaviorInputs inputs, IntRect beeRect)
        {
            // A null sword punches, since the attack button only punches without one
            ItemType? sword = SwordSwingState.GetSwordForLevel(character.inventory.SwordLevel());
            bool canSwing = character.IsSwingReady();
            if (sword != null && canSwing && TryFire(inputs, beeRect, -1, SwatAttack.Swing, sword)) return true;

            int hammerSlot = character.inventory.GetFirstSelectableItemSlot(ItemType.hammer);
            if (hammerSlot >= 0 && TryFire(inputs, beeRect, hammerSlot, SwatAttack.Hammer, null)) return true;

            return sword == null && canSwing && TryFire(inputs, beeRect, -1, SwatAttack.Swing, null);
        }

        // Relative to the bot's pos
        static IntRect? GetHitbox(SwatAttack attack, ItemType? sword, Direction dir)
        {
            return attack == SwatAttack.Swing ? SwordSwingState.GetSwingHitboxUnion(sword, dir) : BotHitZones.GetDirHitboxUnion("char_hammer", "hammer", dir);
        }

        // Tries the way the bot already faces first, so it doesn't turn when it doesn't have to
        bool TryFire(BehaviorInputs inputs, IntRect beeRect, int slot, SwatAttack attack, ItemType? sword)
        {
            BotAimDir facing = BotAimDir.FromDirection(character.dir);
            if (TryFireDir(inputs, beeRect, slot, attack, sword, facing)) return true;
            foreach (BotAimDir aimDir in BotAimDir.Cardinals)
            {
                if (!aimDir.Equals(facing) && TryFireDir(inputs, beeRect, slot, attack, sword, aimDir)) return true;
            }
            return false;
        }

        bool TryFireDir(BehaviorInputs inputs, IntRect beeRect, int slot, SwatAttack attack, ItemType? sword, BotAimDir aimDir)
        {
            if (GetHitbox(attack, sword, aimDir.ToDirection()) is not IntRect hitbox) return false;
            IntPoint pos = character.pos.ToIntPoint();
            if (!hitbox.AddXY(pos.x, pos.y).Overlaps(beeRect)) return false;

            BotAimer.AddFireInputs(inputs, slot, aimDir);
            return true;
        }
    }
}
