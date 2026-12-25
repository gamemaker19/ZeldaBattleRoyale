namespace Royale2D
{
    public enum SkinSort
    {
        Abc,
        Tag,
        Voices,
    }

    public class SkinSortMenu : Menu
    {
        static readonly List<string> SortOptions = ["ABC", "Tag", "Voices"];
        const int MaxFilterLength = 20;

        SkinsMenu skinsMenu;
        SkinSort skinSort;
        string filterPrefix;
        string filterContains;

        public SkinSortMenu(SkinsMenu skinsMenu) : base(skinsMenu)
        {
            this.skinsMenu = skinsMenu;
            skinSort = Options.main.skinSort;
            filterPrefix = skinsMenu.filterPrefix;
            filterContains = skinsMenu.filterContains;
            title = "SORT & FILTER";
            SetDefaultFooter($"{Control.MenuSelectPrimary}: Edit, </>: Change, {Control.MenuBack}: Apply+Back");
            menuOptions.Add(new ListMenuOption("Sort: ", SortOptions, () => (int)skinSort, index => skinSort = (SkinSort)index));

            MenuOption prefixOption = new MenuOption(GetFilterOptionText(StartsWithLabel, filterPrefix));
            prefixOption.selectAction = () => ChangeMenu(CreateFilterMenu("Skin names starting with:", filterPrefix, text =>
            {
                filterPrefix = text;
                prefixOption.text = GetFilterOptionText(StartsWithLabel, text);
            }));
            menuOptions.Add(prefixOption);

            MenuOption containsOption = new MenuOption(GetFilterOptionText(ContainsLabel, filterContains));
            containsOption.selectAction = () => ChangeMenu(CreateFilterMenu("Skin names containing:", filterContains, text =>
            {
                filterContains = text;
                containsOption.text = GetFilterOptionText(ContainsLabel, text);
            }));
            menuOptions.Add(containsOption);
        }

        const string StartsWithLabel = "Starts With: ";
        const string ContainsLabel = "Contains: ";

        string GetFilterOptionText(string label, string filter)
        {
            string text = label + (filter == "" ? "(any)" : filter);
            BitmapFont font = BitmapFont.FromFontType(FontType.Normal);
            int maxWidth = Game.ClassicScreenW - 20 - startPos.x;
            return font.GetTextWidth(text) > maxWidth ? font.Ellipsize(text, maxWidth) : text;
        }

        // Submitting it empty clears the filter
        EnterTextMenu CreateFilterMenu(string prompt, string filter, Action<string> setFilter)
        {
            return new EnterTextMenu(this, "FILTER SKINS", prompt, MaxFilterLength, text =>
            {
                setFilter(text.Trim());
                ChangeMenu(this);
            }) { text = filter, allowEmpty = true };
        }

        public override void OnBack()
        {
            if (skinSort == Options.main.skinSort && filterPrefix == skinsMenu.filterPrefix && filterContains == skinsMenu.filterContains) return;

            if (skinSort != Options.main.skinSort)
            {
                Options.main.skinSort = skinSort;
                Options.main.SaveToFile();
            }
            skinsMenu.filterPrefix = filterPrefix;
            skinsMenu.filterContains = filterContains;
            skinsMenu.ApplySort();
        }
    }
}
