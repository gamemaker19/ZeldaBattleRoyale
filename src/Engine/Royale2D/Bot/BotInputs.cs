namespace Royale2D
{
    public class BotInputs : IInputReader
    {
        readonly HashSet<string> controlsHeld = new HashSet<string>();
        readonly HashSet<string> controlsPressed = new HashSet<string>();
        // A menu only special action with its argument (see SyncedInputReader), i.e. dropping some arrows
        public string? argControl { get; private set; }
        public int arg { get; private set; }

        public void PressWithArg(string control, int arg)
        {
            argControl = control;
            this.arg = arg;
        }

        public bool IsHeld(string inputName)
        {
            return controlsHeld.Contains(inputName);
        }

        public bool IsPressed(string inputName)
        {
            return controlsPressed.Contains(inputName);
        }

        public void Update(List<string> heldInputs, List<string> pressedInputs)
        {
            for (int i = 0; i < heldInputs.Count; i++)
            {
                controlsHeld.Add(heldInputs[i]);
            }
            for (int i = 0; i < pressedInputs.Count; i++)
            {
                controlsPressed.Add(pressedInputs[i]);
            }
        }

        public void Clear()
        {
            controlsHeld.Clear();
            ClearPressed();
        }

        public void ClearPressed()
        {
            controlsPressed.Clear();
            argControl = null;
            arg = 0;
        }
    }
}
