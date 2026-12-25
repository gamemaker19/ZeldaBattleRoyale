using Shared;
using Color = SFML.Graphics.Color;
using static SFML.Window.Keyboard;

namespace Royale2D
{
    // Like ChatInput, a HUD overlay rather than a Menu, so it never pauses an offline match. While open it captures input, so the number
    // keys and directions pick commands instead of selecting items or moving
    public class VoiceCommandMenu
    {
        const int Width = 112;
        const int RowHeight = 9;
        const int TabGap = 6;
        static readonly Color InactiveTabColor = new(150, 150, 150);
        static readonly Color CursorColor = new(255, 255, 255, 60);

        static readonly Key[] NumberKeys = [Key.Num1, Key.Num2, Key.Num3, Key.Num4, Key.Num5, Key.Num6, Key.Num7, Key.Num8, Key.Num9];
        static readonly (string control, VoiceCommandGroup group)[] GroupControls =
        [
            (Control.VoiceMovement, VoiceCommandGroup.Movement),
            (Control.VoiceNeeds, VoiceCommandGroup.Needs),
            (Control.VoiceCombat, VoiceCommandGroup.Combat),
        ];
        static readonly string[][] rowTexts = Enum.GetValues<VoiceCommandGroup>()
            .Select(group => VoiceCommands.GetGroup(group).Select((command, i) => $"{i + 1} {command.text}").ToArray())
            .ToArray();
        static readonly string[] tabTexts = GroupControls.Select(tab => tab.control + ":" + VoiceCommands.GetGroupName(tab.group)).ToArray();
        static readonly string FooterText = Control.MenuSelectPrimary + ": Say, " + Control.MenuBack + ": Back";

        public bool active;
        VoiceCommandGroup group;
        int cursor;

        static bool CanUse(World world)
        {
            return Menu.current == null && CanOpen(world);
        }

        // Ignores any open menu, since the game actions menu closes itself to open this
        public static bool CanOpen(World world)
        {
            return world.match.settings.isTeams && world.match is not ReplayMatch && world.match.ShowsVoiceCommands()
                && world.mainCharacter?.IsAlive() == true && !world.gameMode.IsOver() && world.GetCountdownText() == null;
        }

        // Before it opens, so these are normal reads
        public void UpdateOpen(World world)
        {
            if (!CanUse(world)) return;
            foreach ((string control, VoiceCommandGroup controlGroup) in GroupControls)
            {
                if (Game.input.IsFreshPressed(control))
                {
                    Open(controlGroup);
                    return;
                }
            }
        }

        public void Open(VoiceCommandGroup openGroup)
        {
            active = true;
            group = openGroup;
            cursor = 0;
            Game.input.CaptureText(this);
        }

        // Safe to call when already closed
        public void Close()
        {
            if (!active) return;
            active = false;
            Game.input.StopCapturingText(this);
        }

        public void Update(World world)
        {
            if (!CanUse(world))
            {
                Close();
                return;
            }

            Game.input.CaptureText(this);
            GlobalInputState.CapturedInput captured = Game.input.captured;

            foreach ((string control, VoiceCommandGroup controlGroup) in GroupControls)
            {
                if (!captured.IsControlPressed(control) || controlGroup == group) continue;
                group = controlGroup;
                cursor = 0;
                Game.PlaySound("cursor");
                return;
            }

            if (captured.IsControlPressed(Control.MenuBack) || captured.IsKeyPressed(Key.Escape))
            {
                Close();
                return;
            }

            int tabDelta = captured.IsControlPressed(Control.MenuLeft) ? -1 : captured.IsControlPressed(Control.MenuRight) ? 1 : 0;
            if (tabDelta != 0)
            {
                group = (VoiceCommandGroup)(((int)group + tabDelta + GroupControls.Length) % GroupControls.Length);
                cursor = 0;
                Game.PlaySound("cursor");
                return;
            }

            VoiceCommand[] commands = VoiceCommands.GetGroup(group);
            if (captured.IsControlPressed(Control.MenuUp))
            {
                cursor = (cursor + commands.Length - 1) % commands.Length;
                Game.PlaySound("cursor");
            }
            else if (captured.IsControlPressed(Control.MenuDown))
            {
                cursor = (cursor + 1) % commands.Length;
                Game.PlaySound("cursor");
            }

            for (int i = 0; i < commands.Length && i < NumberKeys.Length; i++)
            {
                if (captured.IsKeyPressed(NumberKeys[i]))
                {
                    Submit(world, commands[i]);
                    return;
                }
            }

            if (captured.IsControlPressed(Control.MenuSelectPrimary) || captured.IsControlPressed(Control.MenuStart))
            {
                Submit(world, commands[cursor]);
            }
        }

        // Stays open on cooldown so it can be sent a moment later, like chat
        void Submit(World world, VoiceCommand command)
        {
            if (!world.mainCharacter!.IsVoiceCommandReady())
            {
                Game.PlaySound("error");
                return;
            }

            world.mainCharControlToPressNextFrame = Control.VoiceCommand;
            world.mainCharControlArgNextFrame = (int)command.type;
            Close();
        }

        // pos is the box's top left, where the chat box goes, just below the chat feed
        public void Render(Drawer drawer, Point pos)
        {
            int x = MyMath.Floor(pos.x);
            int y = MyMath.Floor(pos.y);
            string[] rows = rowTexts[(int)group];
            int height = RowHeight * (rows.Length + 2) + 2;
            drawer.DrawRectWH(x, y, Width, height, true, ChatInput.BoxColor, 0);

            BitmapFont font = BitmapFont.FromFontType(FontType.Small);
            int tabX = x + 2;
            for (int i = 0; i < GroupControls.Length; i++)
            {
                string tabText = Game.input.GetInputText(tabTexts[i]);
                Color color = GroupControls[i].group == group ? Color.White : InactiveTabColor;
                drawer.DrawText(tabText, tabX, y + 1, AlignX.Left, fontType: FontType.Small, letterSpacing: -1, color: color);
                tabX += font.GetTextWidth(tabText, letterSpacing: -1) + TabGap;
            }

            for (int i = 0; i < rows.Length; i++)
            {
                int rowY = y + 1 + RowHeight * (i + 1);
                if (i == cursor) drawer.DrawRectWH(x + 1, rowY - 1, Width - 2, RowHeight, true, CursorColor, 0);
                drawer.DrawText(rows[i], x + 4, rowY, AlignX.Left, fontType: FontType.Small, letterSpacing: -1);
            }

            drawer.DrawText(Game.input.GetInputText(FooterText), x + 2, y + 1 + RowHeight * (rows.Length + 1), AlignX.Left, fontType: FontType.Small, letterSpacing: -1, color: InactiveTabColor);
        }
    }
}
