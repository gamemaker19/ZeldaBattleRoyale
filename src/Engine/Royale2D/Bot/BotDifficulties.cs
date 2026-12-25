using Shared;

namespace Royale2D
{
    // Difficulty is separate from smart/dumb (which is a perf budget, see BotPrioritizer). It only changes how well a bot fights:
    // how often it dodges attacks, how long it waits between attacks and how often it charges spin attacks. Dumb bots don't fight, so it mostly shows on smart ones
    public static class BotDifficulties
    {
        // Menu labels, in BotDifficulty order
        public static readonly List<string> MenuOptions = ["Random", "All Easy", "All Medium", "All Hard"];

        // Humans keep Character's default (Hard), which only matters for F10 bot takeover.
        // Only affects bot inputs, so it doesn't need to match across clients and can use unseeded randomness
        public static void AssignStartDifficulties(List<Character> characters, BotDifficulty setting)
        {
            List<Character> bots = characters.Where(character => character.player.isBot).ToList();
            if (setting != BotDifficulty.Mixed)
            {
                foreach (Character bot in bots) bot.botDifficulty = setting;
                return;
            }

            // An even split (i.e. 33 of each for 99 bots) rather than independent rolls
            Character[] shuffled = bots.ToArray();
            Random.Shared.Shuffle(shuffled);
            for (int i = 0; i < shuffled.Length; i++)
            {
                shuffled[i].botDifficulty = (i * 3 / shuffled.Length) switch
                {
                    0 => BotDifficulty.Easy,
                    1 => BotDifficulty.Medium,
                    _ => BotDifficulty.Hard,
                };
            }
        }

        // Share of attackers' danger sources a bot notices and dodges, see BotDangerZones
        public static int GetDodgeChancePercent(BotDifficulty difficulty)
        {
            return difficulty switch
            {
                BotDifficulty.Easy => 0,
                BotDifficulty.Medium => 50,
                _ => 85,
            };
        }

        // Chance to keep out of the reach of a character it's outmatched by in melee, rolled again every so often, see BotDangerZones.IsMeleeThreatTo
        public static int GetMeleeThreatAvoidChancePercent(BotDifficulty difficulty)
        {
            return difficulty switch
            {
                BotDifficulty.Easy => 0,
                BotDifficulty.Medium => 50,
                _ => 100,
            };
        }

        // Chance, rolled every so often while closing in on a target with a sword, to start charging a spin attack instead
        public static int GetSpinChargeChancePercent(BotDifficulty difficulty)
        {
            return difficulty switch
            {
                BotDifficulty.Easy => 0,
                BotDifficulty.Medium => 25,
                _ => 50,
            };
        }

        // Chance, rolled every so often while a target is lined up ahead, to dash at them with the pegasus boots and a sword
        public static int GetDashAttackChancePercent(BotDifficulty difficulty)
        {
            return difficulty switch
            {
                BotDifficulty.Easy => 0,
                BotDifficulty.Medium => 10,
                _ => 20,
            };
        }

        // Chance, rolled once per burn, to roll to put the fire out
        public static int GetRollOutOfFireChancePercent(BotDifficulty difficulty)
        {
            return difficulty switch
            {
                BotDifficulty.Easy => 0,
                BotDifficulty.Medium => 50,
                _ => 100,
            };
        }

        // Share of bots that spam rolls in fights
        public static int GetCombatRollSpamChancePercent(BotDifficulty difficulty)
        {
            return difficulty switch
            {
                BotDifficulty.Easy => 0,
                BotDifficulty.Medium => PlaytestFlags.MediumBotCombatRollSpamPercent,
                _ => PlaytestFlags.HardBotCombatRollSpamPercent,
            };
        }

        // Minimum frames between a bot's attacks, on top of the attack's own animation
        public static int GetAttackCooldownFrames(BotDifficulty difficulty)
        {
            return difficulty switch
            {
                BotDifficulty.Easy => 60,
                BotDifficulty.Medium => 30,
                _ => 0,
            };
        }
    }
}
