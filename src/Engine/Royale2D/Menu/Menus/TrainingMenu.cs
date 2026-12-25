namespace Royale2D
{
    public class TrainingMenu : Menu
    {
        static readonly List<string> BotBehaviorOptions = ["Idle", "Loot", "Attack"];
        static readonly List<string> StormSpeedOptions = ["Paused", "Normal", $"{TrainingMode.FastStormSpeed}x"];

        World world;
        TrainingMode training;
        List<string> stormCircleOptions;

        public TrainingMenu(Menu prevMenu, World world, TrainingMode training) : base(prevMenu)
        {
            this.world = world;
            this.training = training;
            title = "TRAINING MENU";
            SetDefaultFooter($"</>: Change, {Control.MenuSelectPrimary}: Select");

            menuOptions.Add(new TransitionMenuOption("Spawn Item", () => new SpawnItemGridMenu(this, "SPAWN ITEM", Items.GetPoolItems(world.match.settings.gameModeSettings), world.menuMemory.lastSpawnedItemType, SpawnItem)));

            Storm storm = world.storm;
            stormCircleOptions = Enumerable.Range(1, storm.stormSchedule.Count).Select(phase => phase.ToString()).ToList();
            // Moon pearl mode's storm has no circles
            if (stormCircleOptions.Count > 0)
            {
                menuOptions.Add(new ListMenuOption("Twilight Circle: ", stormCircleOptions, GetStormCircleIndex, SetStormCircleIndex, disabled: storm.isBattleBusPhase));
            }
            menuOptions.Add(new ListMenuOption("Twilight Speed: ", StormSpeedOptions, () => (int)training.stormSpeed, (index) => training.stormSpeed = (TrainingStormSpeed)index));
            menuOptions.Add(new ListMenuOption("Bot Behavior: ", BotBehaviorOptions, () => (int)training.botBehavior, (index) => training.SetBotBehavior((TrainingBotBehavior)index), wrap: true));
        }

        // The open menu pauses the match, so close it to let the item toss play out. Reopening it goes back to the item grid
        string SpawnItem(ItemType itemType)
        {
            string error = training.SpawnItem(itemType);
            if (error != "") return error;

            world.menuMemory.lastSpawnedItemType = itemType;
            world.menuMemory.Remember(current!);
            ChangeMenu(null);
            return "";
        }

        // The circle being waited on or shrunk to, 1-based
        int GetStormCircleIndex()
        {
            return Math.Clamp(world.storm.stormPhase, 1, stormCircleOptions.Count) - 1;
        }

        void SetStormCircleIndex(int index)
        {
            world.storm.JumpToCircle(index + 1);
        }
    }
}
