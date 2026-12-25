using SFML.Window;

namespace Royale2D
{
    public partial class Debug
    {
        List<Func<Menu, Menu>>? messageMenuSamples;
        int messageMenuSampleIndex = -1;
        Menu? messageMenuSampleNextMenu;

        // Opens message menus with real and worst case text, as they'd actually render, starting from launch. PageDown / PageUp cycles them
        public void TemplateTestMessageMenus()
        {
            messageMenuSamples = GetMessageMenuSamples();
        }

        static List<Func<Menu, Menu>> GetMessageMenuSamples()
        {
            const string LongPath = $@"C:\Users\SomeoneWithALongName\Documents\{Shared.PathConstants.DocumentsFolderName}\GameData\replays\2026-10-30_23-59-59_darkworld_moonpearl_finals_round3.replay";
            return
            [
                next => GameModeMapPicker.CreateMoonPearlIntroMenu(next),
                next => GameModeMapPicker.CreateOotViewIntroMenu(next),
                next => OptionsMenu.CreateRestartRequiredMenu(next, shadersChanged: true, skinsChanged: true),
                next => PlayerNameMenu.CreateSaveFailedMenu(next),
                next => ReplayMenuActions.CreateReplaySavedMenu(next, ReplayFiles.GetReplayDisplayPath("ABCDEFGHIJKLMNOPQRST.replay")),
                next => MessageMenu.CreateErrorMenu(next, "LONG ERROR",
                    "A connection attempt failed because the connected party did not properly respond after a period of time, or established connection failed because connected host has failed to respond. (relay.example.com:28960)"),
                next => MessageMenu.CreateErrorMenu(next, "LONG PATH", "Could not write to " + LongPath),
                next => MessageMenu.CreateErrorMenu(next, "NO SPACES", new string('W', 120)),
                next => new MessageMenu(next, "MANY LINES", "", string.Join("\n", Enumerable.Range(1, 30).Select(i => "Line " + i))),
                next => MessageMenu.CreateErrorMenu(next, "OVERFLOWS SMALL TEXT", string.Concat(Enumerable.Repeat("This error keeps going well past what even small text can fit in the menu box. ", 12))),
                next => new MessageMenu(next, "LONG CAPTION", "This caption is much too wide to fit on one line", "Short message."),
            ];
        }

        void UpdateMessageMenuSamples()
        {
            if (messageMenuSamples == null || Match.current != null) return;

            int delta = 0;
            if (messageMenuSampleIndex == -1)
            {
                messageMenuSampleNextMenu = Menu.current ?? new MainMenu();
                delta = 1;
            }
            else if (Game.input.IsKeyPressed(Keyboard.Key.PageDown)) delta = 1;
            else if (Game.input.IsKeyPressed(Keyboard.Key.PageUp)) delta = -1;
            if (delta == 0) return;

            messageMenuSampleIndex = (messageMenuSampleIndex + delta + messageMenuSamples.Count) % messageMenuSamples.Count;
            Menu.ChangeMenu(messageMenuSamples[messageMenuSampleIndex](messageMenuSampleNextMenu!));
        }
    }
}
