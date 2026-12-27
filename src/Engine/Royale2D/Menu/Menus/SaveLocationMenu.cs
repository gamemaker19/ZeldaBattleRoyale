using Shared;

namespace Royale2D
{
    // Asked on a fresh install, before anything is saved, whether settings, controls, logs, etc go in Documents or the game folder
    public class SaveLocationMenu : Menu
    {
        readonly Menu nextMenu;

        public SaveLocationMenu(Menu nextMenu) : base(null)
        {
            this.nextMenu = nextMenu;
            title = "SAVE LOCATION";
            topLine = $"Save settings and data in\nDocuments/{PathConstants.DocumentsFolderName}?";
            startPos.y = 85;
            SetDefaultFooter($"^/`: Choose, {Control.MenuSelectPrimary}: Select");

            menuOptions.Add(new MenuOption("Yes-The folder will be created", () => Choose(true)));
            menuOptions.Add(new MenuOption("No-Use the game folder instead", () => Choose(false)));
        }

        void Choose(bool useDocuments)
        {
            PathConstants.ChooseGameOutputFolder(useDocuments);
            InternetServersMenu.CreateDefaultServersFileIfMissing();
            Assets.CreateCustomAssetsFolderIfMissing();
            Logger.SaveLogFile();
            ChangeMenu(nextMenu);
        }
    }
}
