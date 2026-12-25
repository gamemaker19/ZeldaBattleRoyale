using static SFML.Window.Keyboard;

namespace Royale2D
{
    public class EnterTextMenu : Menu
    {
        public override bool isRestorable => false;
        public string prompt;
        public MenuPos promptPos = new MenuPos(Game.HalfClassicScreenW, 90);
        public MenuPos cursorPos = new MenuPos(89, 112);
        public new Menu? prevMenu;

        public string text = "";
        public int blinkFrames = 0;
        public Action<string>? submitAction;
        // Returns an error to show in the footer instead of submitting, or "" if the text is valid
        public Func<string, string>? validate;
        public int maxLength;
        public bool allowEmpty;

        // In-game with no previous menu, going back closes the menu and returns to the game
        public EnterTextMenu(Menu? prevMenu, string title, string prompt, int maxLength, Action<string>? submitAction, bool inGame = false)
            : base(null, inGame || prevMenu?.inGame == true)
        {
            this.title = title;
            this.prompt = prompt;
            this.maxLength = maxLength;
            this.submitAction = submitAction;
            this.prevMenu = prevMenu;

            SetDefaultFooter("Enter: confirm, Esc: Back");
            // Typed letters can share keys with the in-game menu control
            blocksMenuClose = true;
            // Right away rather than on the first update, since debug hotkeys read input earlier in the frame than menus update
            Game.input.CaptureText(this);
        }

        public override void Update()
        {
            Game.input.CaptureText(this);
            base.Update();

            blinkFrames++;
            if (blinkFrames >= 60) blinkFrames = 0;

            text = GetTypedString(text, maxLength);

            // Controllers can't type, but can still confirm the prefilled text or back out. Only their buttons count, since the keyboard menu keys are letters being typed
            if ((Game.input.captured.IsKeyPressed(Key.Enter) || Game.input.captured.IsButtonControlPressed(Control.MenuSelectPrimary)
                || Game.input.captured.IsButtonControlPressed(Control.MenuStart)) && (allowEmpty || !string.IsNullOrWhiteSpace(text.Trim())))
            {
                Game.input.ConsumeKeyPress(Key.Enter);
                string errorMessage = validate?.Invoke(text) ?? "";
                if (errorMessage != "")
                {
                    ShowTemporaryFooterError(errorMessage);
                }
                else
                {
                    submitAction?.Invoke(text);
                }
            }
            else if ((Game.input.captured.IsKeyPressed(Key.Escape) || Game.input.captured.IsButtonControlPressed(Control.MenuBack)) && (prevMenu != null || inGame))
            {
                Game.input.ConsumeKeyPress(Key.Escape);
                OnBack();
                ChangeMenu(prevMenu);
            }

            if (Menu.current != this) Game.input.StopCapturingText(this);
        }

        System.Text.StringBuilder cursorTextSb = new();
        public override void Render()
        {
            base.Render();
            drawer.DrawText(prompt, promptPos.x, promptPos.y, alignX: AlignX.Center);
            drawer.DrawText(text, cursorPos.x, cursorPos.y);
            if (blinkFrames >= 30)
            {
                drawer.DrawText(cursorTextSb.Concat(text, "<"), cursorPos.x, cursorPos.y);
            }
            else
            {
                drawer.DrawText(text, cursorPos.x, cursorPos.y);
            }
        }

        public string GetTypedString(string str, int maxLength)
        {
            var pressedChar = Game.input.captured.GetKeyCharPressed();
            if (pressedChar != null)
            {
                if (pressedChar == KeyMaps.BackspaceChar)
                {
                    if (str.Length > 0)
                    {
                        str = str.Substring(0, str.Length - 1);
                    }
                }
                else if (str.Length < maxLength)
                {
                    str += pressedChar;
                }
            }

            return str;
        }

    }
}
