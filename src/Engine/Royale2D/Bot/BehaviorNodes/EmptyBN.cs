namespace Royale2D
{
    public class EmptyBN : BehaviorNode
    {
        public EmptyBN(Bot bot) : base(bot)
        {
            status = BehaviorStatus.Done;
        }

        public override BehaviorInputs Update()
        {
            inputs.Clear();
            return inputs;
        }
    }
}
