using System.Diagnostics;

namespace Royale2D
{
    // Runs the bots once per step, last, after the rest of the world has updated, so they see the whole step's results and the time
    // already spent on it, physics and all. Bots only make inputs, read at the start of the next step, so running last doesn't change
    // when they apply.
    // Bots that don't fit in the time left skip the step (see Bot.Skip). Smart bots go first, by priority, then dumb ones, longest
    // skipped first. No bot skips more than MaxConsecutiveSkips steps in a row, so bots keep going even if every frame is over budget.
    // Idle bots never skip, since they cost nothing and it would drop numpad presses
    public class BotUpdater
    {
        const int MaxConsecutiveSkips = 4;

        readonly World world;
        readonly List<Character> updateOrder = [];
        readonly Comparison<Character> compareUpdateOrder = CompareUpdateOrder;

        public int botCountLastStep { get; private set; }
        public int skippedLastStep { get; private set; }

        public BotUpdater(World world)
        {
            this.world = world;
        }

        public void Update()
        {
            updateOrder.Clear();
            foreach (Character character in world.characters)
            {
                if (ShouldUpdate(character)) updateOrder.Add(character);
                // Its last inputs would otherwise be re-sent every frame, i.e. a voice command drop repeating after the win is presented
                else character.bot.botInputs.Clear();
            }
            updateOrder.Sort(compareUpdateOrder);

            long deadline = !Options.main.botThrottling || Debug.main?.botsUnbudgeted == true ? long.MaxValue : Game.stepDeadlineTimestamp;
            botCountLastStep = updateOrder.Count;
            skippedLastStep = 0;
            foreach (Character character in updateOrder)
            {
                Bot bot = character.bot;
                if (!bot.isSuspended && !bot.isIdle && bot.consecutiveSkips < MaxConsecutiveSkips && Stopwatch.GetTimestamp() >= deadline)
                {
                    bot.Skip();
                    skippedLastStep++;
                }
                else
                {
                    bot.Update();
                }
            }
        }

        static int CompareUpdateOrder(Character a, Character b)
        {
            Bot botA = a.bot;
            Bot botB = b.bot;
            if (botA.isSmart != botB.isSmart) return botA.isSmart ? -1 : 1;
            if (!botA.isSmart && botA.consecutiveSkips != botB.consecutiveSkips) return botB.consecutiveSkips.CompareTo(botA.consecutiveSkips);
            if (botA.priority != botB.priority) return botA.priority.CompareTo(botB.priority);
            return a.playerId.CompareTo(b.playerId);
        }

        bool ShouldUpdate(Character character)
        {
            if (character.isDestroyed || world.gameMode.IsWinPresented() || character.IsDying()) return false;
            if (world.match is ReplayMatch) return false;
            return RunsBotHere(character);
        }

        // Outside replays. Online, only the host runs bots, and each player their own takeover
        public static bool RunsBotHere(Character character)
        {
            if (character.world.match is OnlineMatch onlineMatch)
            {
                return (character.player.isBot && onlineMatch.isBotInputOwner) || (character.botTakeover && character.IsMainChar());
            }
            return character.IsBotOrTakeover();
        }
    }
}
