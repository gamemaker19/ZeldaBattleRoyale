namespace Royale2D
{
    // Asked before the first match a player creates, so players know rolling can be turned off. Back cancels starting the match
    public class EnableRollMenu : Menu
    {
        public override bool isRestorable => false;
        const int MaxTextWidth = 200;
        const int QuestionY = 56;
        const int QuestionMessageGap = 12;
        const int MessageOptionsGap = 16;
        const string Question = "Enable rolling?";
        const string Message = "This makes the game faster paced, but is less authentic to Zelda: ALTTP.\n\nYou can change it later in Custom Settings when creating a match.";

        string wrappedMessage;
        int messageY;

        public EnableRollMenu(Menu prevMenu, Action<bool> onAnswer) : base(prevMenu)
        {
            title = "ROLLING";
            BitmapFont font = BitmapFont.FromFontType(FontType.Small);
            List<string> lines = font.WrapText(Message, MaxTextWidth);
            wrappedMessage = string.Join("\n", lines);
            messageY = QuestionY + BitmapFont.FromFontType(FontType.Normal).charHeight + QuestionMessageGap;
            startPos.y = messageY + (lines.Count * (font.charHeight + Drawer.DefaultLineSpacing)) + MessageOptionsGap;
            SetDefaultFooter($"^/`: Choose, {Control.MenuSelectPrimary}: Select, {Control.MenuBack}: Back");

            menuOptions.Add(new MenuOption("Yes", () => onAnswer(true)));
            menuOptions.Add(new MenuOption("No", () => onAnswer(false)));
        }

        public override void Render()
        {
            base.Render();
            drawer.DrawText(Question, Game.HalfClassicScreenW, QuestionY, alignX: AlignX.Center);
            drawer.DrawText(wrappedMessage, Game.HalfClassicScreenW, messageY, alignX: AlignX.Center, fontType: FontType.Small);
        }
    }
}
