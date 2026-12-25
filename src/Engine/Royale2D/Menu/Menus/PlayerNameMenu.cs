namespace Royale2D
{
    public class PlayerNameMenu : EnterTextMenu
    {
        readonly Action onSubmitted;

        // onSubmitted runs after the (sanitized) name has been set on Options.main. It decides where to go next and whether to save
        public PlayerNameMenu(Menu prevMenu, Action onSubmitted) :
            base(prevMenu, "PLAYER NAME", "Enter your name:", NetcodeConfig.MaxPlayerNameLength, null)
        {
            this.onSubmitted = onSubmitted;
            text = Options.main.playerName;
            submitAction = OnSubmit;
        }

        // Shown once, the first time the game is launched. Saving right away means the prompt is not repeated, even if the game exits unexpectedly
        public static PlayerNameMenu CreateForFirstLaunch(Menu mainMenu)
        {
            return new PlayerNameMenu(mainMenu, () =>
            {
                // A failure here likely means nothing can be saved, e.g. a read-only game folder
                if (Options.main.SaveToFile())
                {
                    ChangeMenu(mainMenu);
                }
                else
                {
                    ChangeMenu(CreateSaveFailedMenu(mainMenu));
                }
            });
        }

        public static MessageMenu CreateSaveFailedMenu(Menu nextMenu)
        {
            return new MessageMenu(nextMenu, "ERROR", "Could not save files to disk", "Check file system permissions.");
        }

        void OnSubmit(string input)
        {
            Options.main.playerName = Options.SanitizePlayerName(input);
            onSubmitted.Invoke();
        }
    }
}
