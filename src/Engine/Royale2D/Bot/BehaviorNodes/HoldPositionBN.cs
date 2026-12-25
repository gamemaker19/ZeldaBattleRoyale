namespace Royale2D
{
    public class HoldPositionBNEligibility
    {
        Bot bot;
        Character character => bot.character;

        public HoldPositionBNEligibility(Bot bot)
        {
            this.bot = bot;
        }

        public bool IsEligible(out HoldPositionBN? holdPositionBN)
        {
            holdPositionBN = null;

            if (!IsHoldConditionMet(bot))
            {
                return false;
            }

            holdPositionBN = bot.behaviorNode is HoldPositionBN current && !current.IsDoneOrAborted() ? current : new HoldPositionBN(bot);
            return true;
        }

        // No weapon requirement: an unarmed dumb bot that's run out of chests/master
        // sword/squad-lead options should also just hold here instead of falling through to
        // MoveToStormCenterBN and beelining toward the literal storm center.
        public static bool IsHoldConditionMet(Bot bot)
        {
            if (bot.isSmart)
            {
                return false;
            }

            return !bot.IsInDumbBotDangerZone();
        }
    }

    public class HoldPositionBN : BehaviorNode
    {
        public HoldPositionBN(Bot bot) : base(bot)
        {
        }

        public override BehaviorInputs Update()
        {
            inputs.Clear();

            if (!HoldPositionBNEligibility.IsHoldConditionMet(bot))
            {
                status = BehaviorStatus.Aborted;
            }

            return inputs;
        }
    }
}
