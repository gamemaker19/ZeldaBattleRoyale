using Shared;

namespace Royale2D
{
    public class ReplaysMenu : Menu
    {
        // Sharp small text is half as wide
        static int MaxReplayFileNameLength => BitmapFont.isSmallTextSharp ? 54 : 27;
        const int MaxVisibleReplays = 18;

        List<FilePath> replayFilePaths;
        ReplaySort sort = ReplaySort.Date;

        // Replays are only listed here, then loaded and validated when opened, so the menu opens instantly however many or big they are
        public ReplaysMenu(Menu prevMenu) : base(prevMenu)
        {
            title = "REPLAYS";
            replayFilePaths = ReplayFiles.GetReplayFiles(sort);

            if (replayFilePaths.Count == 0)
            {
                SetDefaultFooter($"{Control.MenuBack}: Back");
                menuOptions.Add(new MenuOption("No replays found"));
                SetSmallMenuOptionsText();
                return;
            }

            BuildMenuOptions();
            maxVisibleOptions = MaxVisibleReplays;
        }

        public override void Update()
        {
            base.Update();
            if (Menu.current == this && replayFilePaths.Count > 0 && Game.input.IsPressed(Control.MenuSelectSecondary)) ToggleSort();
        }

        void BuildMenuOptions()
        {
            string otherSortName = sort == ReplaySort.Date ? "ABC" : "Date";
            SetDefaultFooter($"{Control.MenuSelectPrimary}: Open, {Control.MenuSelectSecondary}: Sort by {otherSortName}, {Control.MenuBack}: Back");
            menuOptions.Clear();
            foreach (FilePath replayFilePath in replayFilePaths)
            {
                menuOptions.Add(new MenuOption(GetShortFileName(replayFilePath.fileNameWithExt), () => OpenReplay(replayFilePath)));
            }
            SetSmallMenuOptionsText();
        }

        // The cursor stays on the same replay
        void ToggleSort()
        {
            FilePath selected = replayFilePaths[cursorY];
            sort = sort == ReplaySort.Date ? ReplaySort.Name : ReplaySort.Date;
            ReplayFiles.SortReplayFiles(replayFilePaths, sort);
            BuildMenuOptions();
            cursorY = replayFilePaths.IndexOf(selected);
        }

        string GetShortFileName(string fileName)
        {
            if (fileName.Length <= MaxReplayFileNameLength)
            {
                return fileName;
            }

            return fileName.Substring(0, MaxReplayFileNameLength - 3) + "..";
        }

        void OpenReplay(FilePath replayFilePath)
        {
            string errorMessage = ReplayFiles.LoadReplayForPlayback(replayFilePath.fullPath, out ReplayData? replay, out _);
            if (errorMessage != "" || replay == null)
            {
                ChangeMenu(MessageMenu.CreateErrorMenu(this, "Couldn't open replay.", errorMessage == "" ? "Replay could not be loaded." : errorMessage));
                return;
            }

            Game.PlaySound("sword shine 1");
            Match.current = new ReplayMatch(replay);
            Match.current.Start();
        }
    }

    public static class ReplayMenuActions
    {
        const int MaxReplayNameLength = 20;

        // With no previous menu, backing out of the name prompt returns to the game
        public static void OpenSaveReplayMenu(World world, Menu? prevMenu)
        {
            var enterNameMenu = new EnterTextMenu(prevMenu, "SAVE REPLAY", "Enter replay name:", MaxReplayNameLength, null, inGame: true);
            enterNameMenu.text = ReplayFiles.GetDefaultReplayName();
            enterNameMenu.validate = ReplayFiles.ValidateReplayName;
            enterNameMenu.submitAction = replayName => SaveReplay(world, enterNameMenu, replayName);
            Menu.ChangeMenu(enterNameMenu);
        }

        static void SaveReplay(World world, EnterTextMenu enterNameMenu, string replayName)
        {
            string errorMessage = ReplayFiles.SaveCurrentMatchReplay(world.match, replayName, out string savedFilePath);
            if (errorMessage != "")
            {
                Menu.ChangeMenu(MessageMenu.CreateErrorMenu(enterNameMenu, "Couldn't save replay.", errorMessage));
                return;
            }

            // After the match ends, a replay can only be saved once, so the in-game menu is rebuilt without the option
            Menu nextMenu = enterNameMenu.prevMenu ?? new InGameMainMenu(world);
            if (world.gameMode.IsOver())
            {
                world.match.savedReplayAfterMatchEnd = true;
                nextMenu = new InGameMainMenu(world);
            }

            Menu.ChangeMenu(CreateReplaySavedMenu(nextMenu, ReplayFiles.GetReplayDisplayPath(savedFilePath)));
        }

        public static MessageMenu CreateReplaySavedMenu(Menu nextMenu, string replayDisplayPath)
        {
            return new MessageMenu(nextMenu, "REPLAY SAVED", "", "Saved replay:\n" + replayDisplayPath, smallText: true);
        }
    }
}
