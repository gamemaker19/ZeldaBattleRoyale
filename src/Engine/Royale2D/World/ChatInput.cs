using Shared;
using static SFML.Window.Keyboard;

namespace Royale2D
{
    // A lightweight HUD-drawn chat text box. Deliberately not a Menu - it's a small overlay on top of
    // gameplay, not a full-screen menu. While active it captures input, so nothing else sees keys or controls.
    public class ChatInput
    {
        const string CursorChar = "";
        public const int MaxLength = 30; // Keeps "Team: " + message + cursor from overflowing BoxWidth at the small font's char width
        const int BoxWidth = 160;
        public const int BoxHeight = 9;

        public bool active;
        bool teammatesOnly;
        string text = "";
        int blinkFrames;

        public void Activate(bool teammatesOnly)
        {
            active = true;
            this.teammatesOnly = teammatesOnly;
            text = "";
            blinkFrames = 0;
            Game.input.CaptureText(this);
        }

        // Safe to call when already closed
        public void Deactivate()
        {
            if (!active) return;
            active = false;
            text = "";
            Game.input.StopCapturingText(this);
        }

        public void Update(Match match)
        {
            Game.input.CaptureText(this);
            blinkFrames++;
            if (blinkFrames >= 60) blinkFrames = 0;

            var pressedChar = Game.input.captured.GetKeyCharPressed();
            if (pressedChar != null)
            {
                if (pressedChar == KeyMaps.BackspaceChar)
                {
                    if (text.Length > 0)
                    {
                        text = text.Substring(0, text.Length - 1);
                    }
                }
                else if (text.Length < MaxLength)
                {
                    text += pressedChar;
                }
            }

            if (Game.input.captured.IsKeyPressed(Key.Enter) || Game.input.captured.IsButtonControlPressed(Control.MenuStart))
            {
                if (string.IsNullOrWhiteSpace(text.Trim()))
                {
                    Deactivate();
                }
                else if (DevConsole.enabled && DevConsole.TryRun(text))
                {
                    Deactivate();
                }
                else if (!match.IsChatOnCooldown())
                {
                    match.SendChatMessage(text, teammatesOnly);
                    Deactivate();
                }
                // Else on cooldown - do nothing, keep the box open with the typed message so the player can retry
            }
            // Controllers can open chat but can't type, so they need a way back out too
            else if (Game.input.captured.IsKeyPressed(Key.Escape) || Game.input.captured.IsButtonControlPressed(Control.MenuBack))
            {
                Deactivate();
            }
        }

        System.Text.StringBuilder textSb = new();
        public static readonly SFML.Graphics.Color BoxColor = new(50, 50, 50, 160);

        public void Render(Drawer drawer, Point pos, int boxWidth = BoxWidth, ZIndex zIndex = default)
        {
            drawer.DrawRectWH(pos.x, pos.y, boxWidth, BoxHeight, true, BoxColor, 0, zIndex: zIndex);

            string prefix = teammatesOnly ? "Team: " : "All: ";
            bool showCursor = blinkFrames >= 30;
            drawer.DrawText(
                textSb.Clear().Append(prefix).Append(text).Append(showCursor ? CursorChar : ""),
                pos.x + 2,
                pos.y + 1,
                AlignX.Left,
                fontType: FontType.Small,
                zIndex: zIndex,
                letterSpacing: -1);
        }
    }
}
