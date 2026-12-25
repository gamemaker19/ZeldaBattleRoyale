namespace Royale2D
{
    // Drops a bomb in the path of an enemy that's chasing the bot, i.e. closing in while the bot isn't heading toward it. It turns to
    // face the chaser so the bomb lands between them, then the BN carries on
    public class BombHarassReflex : BotReflex
    {
        const int ChaseRange = 64;
        const int CooldownFrames = 90;

        readonly BotCooldown cooldown;

        public BombHarassReflex(Bot bot) : base(bot)
        {
            cooldown = new BotCooldown(bot, CooldownFrames);
        }

        // Not in CombatBN, where the bot stands its ground at melee range and its own bomb would hit it too
        public override bool TryAddInputs(BehaviorInputs inputs)
        {
            if (inputs.pressed.Count > 0 || character.charState is not IdleState || !character.CanUseItems() || !cooldown.IsReady() || !bot.IsAttackReady()
                || bot.behaviorNode is CombatBN or DodgeBN or BattleBusBN || Bomb.HasUnexplodedBomb(character))
            {
                return false;
            }

            int slot = Bomb.GetFirstBombSlot(character.inventory);
            if (slot < 0 || GetChaser() is not Character chaser) return false;

            BotAimer.AddFireInputs(inputs, slot, BotAimDir.FromOffset((chaser.pos - character.pos).ToIntPoint()));
            cooldown.MarkChecked();
            bot.MarkAttacked();
            bot.BotLog($"Dropping a bomb on {chaser.player.name}, who's chasing");
            return true;
        }

        Character? GetChaser()
        {
            foreach (Character enemy in world.characters)
            {
                if (enemy.section != character.section || enemy.pos.DistanceTo(character.pos) > ChaseRange || !BotTargeter.IsValidEnemyTarget(bot, enemy)) continue;

                FdPoint toBot = enemy.pos.DirTo(character.pos);
                if (Dot(enemy.deltaPos, toBot) > 0 && Dot(character.deltaPos, toBot) >= 0)
                {
                    return enemy;
                }
            }
            return null;
        }

        static Fd Dot(FdPoint a, FdPoint b)
        {
            return (a.x * b.x) + (a.y * b.y);
        }
    }
}
