namespace Royale2D
{
    public class DebugRandomInputBN : BehaviorNode
    {
        const int RandomInputChangeFrames = 60;
        const int DirectionCount = 4;
        static readonly Random random = new();

        public readonly bool changeInputs;
        int randomInputSecond = -1;
        int randomInputDirectionIndex = -1;

        public DebugRandomInputBN(Bot bot, bool changeInputs) : base(bot)
        {
            this.changeInputs = changeInputs;
        }

        public override void OnEnter()
        {
            status = BehaviorStatus.Running;
        }

        public override BehaviorInputs Update()
        {
            inputs.Clear();
            status = BehaviorStatus.Running;

            int second = bot.updateFrame / RandomInputChangeFrames;
            if (randomInputDirectionIndex < 0 || changeInputs && randomInputSecond != second)
            {
                randomInputSecond = second;
                randomInputDirectionIndex = changeInputs
                    ? GetNextRandomInputDirectionIndex()
                    : random.Next(DirectionCount);
            }

            inputs.held.Add(RandomInputDirectionIndexToControl(randomInputDirectionIndex));
            return inputs;
        }

        int GetNextRandomInputDirectionIndex()
        {
            if (randomInputDirectionIndex < 0)
            {
                return random.Next(DirectionCount);
            }

            int directionIndex = random.Next(DirectionCount - 1);
            if (directionIndex >= randomInputDirectionIndex)
            {
                directionIndex++;
            }

            return directionIndex;
        }

        static string RandomInputDirectionIndexToControl(int directionIndex)
        {
            return directionIndex switch
            {
                0 => Control.Up,
                1 => Control.Down,
                2 => Control.Left,
                _ => Control.Right
            };
        }
    }
}
