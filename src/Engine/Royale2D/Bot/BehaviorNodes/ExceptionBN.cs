namespace Royale2D
{
    // Where a bot ends up for good once its tasks threw too many times (release only, debug builds throw). It stands still with no
    // inputs, since whatever threw would likely keep throwing. See Bot.OnTaskFaulted
    public class ExceptionBN : BehaviorNode
    {
        public ExceptionBN(Bot bot) : base(bot)
        {
            status = BehaviorStatus.Running;
        }

        public override BehaviorInputs Update()
        {
            inputs.Clear();
            return inputs;
        }
    }
}
