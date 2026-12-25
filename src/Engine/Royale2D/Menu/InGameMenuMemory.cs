namespace Royale2D
{
    // Where the in-game menus were when last closed, so the next open goes back there. Only cursor positions and the fields below are kept: the menus are
    // rebuilt from the in-game main menu through the options that opened them, so nothing in them is stale (i.e. a dead character's
    // inventory). Rebuilding stops early if an option no longer leads to the same menu, or at a menu that isn't restorable
    public class InGameMenuMemory
    {
        readonly List<(Type menuType, int cursorY, int selectedOptionIndex)> steps = [];
        // The last amount dropped of each thing in the inventory menu, by its name
        public readonly Dictionary<string, int> lastDropAmounts = [];
        // Whether the inventory menu was on the rupees and arrows row, and on which of them
        public bool inventoryOnCurrencyRow;
        public bool inventoryIsArrowsFocused;
        // The last item spawned from the training menu
        public ItemType? lastSpawnedItemType;

        public void Remember(Menu menu)
        {
            steps.Clear();
            List<Menu> chain = [];
            for (Menu? m = menu; m != null; m = m.prevMenu)
            {
                chain.Add(m);
            }
            chain.Reverse();
            if (chain[0] is not InGameMainMenu) return;

            foreach (Menu m in chain)
            {
                if (!m.isRestorable) break;
                int selectedOptionIndex = m.cursorY >= 0 && m.cursorY < m.menuOptions.Count ? m.menuOptions[m.cursorY].selectedOptionIndex : 0;
                steps.Add((m.GetType(), m.cursorY, selectedOptionIndex));
            }
        }

        public Menu Restore(World world)
        {
            Menu menu = new InGameMainMenu(world);
            for (int i = 0; i < steps.Count; i++)
            {
                (Type menuType, int cursorY, int selectedOptionIndex) = steps[i];
                if (menu.GetType() != menuType || menu.menuOptions.Count == 0) break;
                menu.cursorY = Math.Clamp(cursorY, 0, menu.menuOptions.Count - 1);
                if (i == steps.Count - 1) break;

                MenuOption option = menu.menuOptions[menu.cursorY];
                if (option.options.Count > 0) option.selectedOptionIndex = Math.Clamp(selectedOptionIndex, 0, option.options.Count - 1);
                Menu? submenu = option.createSubmenu?.Invoke();
                if (submenu == null || submenu.GetType() != steps[i + 1].menuType || !submenu.isRestorable) break;
                menu = submenu;
            }
            return menu;
        }
    }
}
