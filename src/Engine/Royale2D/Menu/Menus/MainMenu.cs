using SFML.Window;

namespace Royale2D
{
    public class MainMenu : Menu
    {
        //public MenuPos skinPos = new MenuPos(Game.HalfClassicScreenW, 84);
        //public MenuPos skinTextOffY = new MenuPos(0, 8);

        public MenuPos skinPos = new MenuPos(175, 141);
        public MenuPos skinTextOffY = new MenuPos(0, 11);
        public SpriteInstance skinSprite;

        public static readonly List<string> skinDrawTagsToHide = ["shield1", "shield2", "shield3"];
        static readonly List<string> BattleRoyaleModeOptions = ["Offline", "LAN", "Internet"];

        public MainMenu()
        {
            gui = Assets.guis["main_menu"];

            ySpacing = 16;
            MenuOption battleRoyaleOption = new TransitionMenuOption("Battle Royale!", ToBattleRoyaleMenu).AddOptions(BattleRoyaleModeOptions);
            battleRoyaleOption.selectedOptionIndex = Math.Clamp(Options.main.lastBattleRoyaleModeIndex, 0, BattleRoyaleModeOptions.Count - 1);
            menuOptions.Add(battleRoyaleOption);
            if (!Options.main.disableSkins)
            {
                menuOptions.Add(new TransitionMenuOption("Skins", () => new SkinsMenu(this)));
            }
            menuOptions.Add(new TransitionMenuOption("Replays", () => new ReplaysMenu(this)));
            menuOptions.Add(new TransitionMenuOption("Options", () => new OptionGroupsMenu(this, false)));
            menuOptions.Add(ControlsMenu.CreateTransitionMenuOption(this, inGame));
            menuOptions.Add(new MenuOption("Quit", () => Game.Shutdown()));

            Point menuOptionsPos = gui.GetNodeById("menu-options").GetPos();

            //startPos.x = (int)menuOptionsPos.x;
            startPos.y = (int)menuOptionsPos.y;

            SetDefaultFooter($"^/`: Choose, {Control.MenuSelectPrimary}: Select");

            backgroundTextureName = "";

            skinSprite = new SpriteInstance("char_idle_down");
        }

        Menu ToBattleRoyaleMenu(string option)
        {
            Options.main.lastBattleRoyaleModeIndex = Math.Max(0, BattleRoyaleModeOptions.IndexOf(option));
            return option switch
            {
                "LAN" => new CreateOrJoinLanMenu(this),
                "Internet" => new MessageMenu(this, "INTERNET", "", "Not available on this experimental build yet."),
                _ => new CreateOfflineMatchMenu(this)
            };
        }

        public override void Update()
        {
            base.Update();
        }

        public override void Render()
        {
            // The extra detail in the hq background is only visible once the window is scaled up enough to show it, and only worth the VRAM/bandwidth when high fidelity mode is even going to render it at that scale
            bool useHqBackground = Game.highFidelity && MathF.Min((float)Game.windowW / Game.ScreenW, (float)Game.windowH / Game.ScreenH) >= 2;
            if (useHqBackground)
                drawer.DrawTexture("main_menu_hq", 0, 0, xScale: 0.5f, yScale: 0.5f);
            else
                drawer.DrawTexture("main_menu", 0, 0);

            base.Render();

            Point skinPos = gui!.GetNodeById("skin").GetPos();
            Node textNode = gui.GetNodeById("player-name");
            Point textPos = textNode.GetPos();

            Skin skin = Assets.GetSkin(Options.main.skin);
            skinSprite.Render(drawer, skinPos.x, skinPos.y, ZIndex.UIGlobal, tagsToHide: skinDrawTagsToHide, overrideTexture: skin.previewTexture,
                overrideSourceRect: skin.GetPreviewSourceRect(skinSprite.sprite.name));

            drawer.DrawText(Options.main.playerName, textPos.x, textPos.y, alignX: textNode.hAlign, alignY: textNode.vAlign, fontType: FontType.Small);
        }
    }
}
