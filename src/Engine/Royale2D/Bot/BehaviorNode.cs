using Shared;

namespace Royale2D
{
    public struct BehaviorInputs
    {
        public List<string> held;
        public List<string> pressed;

        public BehaviorInputs()
        {
            held = [];
            pressed = [];
        }

        public void Clear()
        {
            held.Clear();
            pressed.Clear();
        }
    }

    public enum BehaviorStatus
    {
        Running,
        Done,
        Aborted
    }

    public abstract class BehaviorNode
    {
        public readonly Bot bot;

        protected Character character => bot.character;
        protected World world => bot.world;
        public BehaviorInputs inputs;
        // In bot time. For logging how long it ran
        public readonly int createdFrame;

        public BehaviorNode(Bot bot)
        {
            this.bot = bot;
            inputs = new();
            createdFrame = bot.updateFrame;
        }

        public abstract BehaviorInputs Update();
        public BehaviorStatus status;
        public bool IsDoneOrAborted() => status == BehaviorStatus.Done || status == BehaviorStatus.Aborted;
        public virtual GridCoordsPathData? GetCurrentPathData() => null;
        // The tree this BN wants rolled or dashed into, for RollReflex and PegasusBootsReflex (see BotTreeBonker)
        public virtual ShakableTree? GetBonkTree() => null;
        public virtual void OnEnter() { }
        public virtual void OnExit() { }
        // Checked when a dodge that paused this ends, before picking it back up
        public virtual bool CanResume() => true;
        public virtual int TiebreakPriorityOld() => 0;
        public virtual int TiebreakPriorityNew() => 0;
    }
}
