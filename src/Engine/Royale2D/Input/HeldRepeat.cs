namespace Royale2D
{
    // Tracks the most recently pressed input (key or button) and fires repeats while it's held, like OS key repeat
    public class HeldRepeat<T> where T : struct
    {
        const int RepeatDelayFrames = 30;
        const int RepeatIntervalFrames = 3;

        T? input;
        int heldFrames;
        bool pressedThisFrame;
        bool isRepeating;

        public void OnPressed(T pressedInput)
        {
            input = pressedInput;
            heldFrames = 0;
            pressedThisFrame = true;
        }

        public void OnReleased(T releasedInput)
        {
            if (input != null && EqualityComparer<T>.Default.Equals(input.Value, releasedInput))
            {
                input = null;
            }
        }

        public void Clear()
        {
            input = null;
        }

        public void RestartDelay()
        {
            heldFrames = 0;
            isRepeating = false;
        }

        // Called once per rendered frame. Frames advance by sim steps per render so the timing is the same when rendering at 30fps
        public void Update()
        {
            isRepeating = false;
            if (input == null || pressedThisFrame)
            {
                pressedThisFrame = false;
                return;
            }

            int oldHeldFrames = heldFrames;
            heldFrames += Game.simStepsPerRender;
            isRepeating = GetRepeatTick(heldFrames) > GetRepeatTick(oldHeldFrames);
        }

        public bool IsRepeating(T checkInput)
        {
            return isRepeating && input != null && EqualityComparer<T>.Default.Equals(input.Value, checkInput);
        }

        static int GetRepeatTick(int frames)
        {
            return frames < RepeatDelayFrames ? -1 : (frames - RepeatDelayFrames) / RepeatIntervalFrames;
        }
    }
}
