using Shared;
using Color = SFML.Graphics.Color;

namespace Royale2D
{
    // All pickable items laid out in a grid for picking one spawn item slot's item. Select sets it and goes back, back leaves it unchanged.
    // The spawnItem version is for training instead, where select spawns the item
    public class SpawnItemGridMenu : Menu
    {
        const int GridColCount = 10;
        const int CellSize = 20;

        List<Item> items;
        ItemType? selectedItemType;
        Action<ItemType>? setItem;
        // Returns an error, or "" once spawned. Leaving the menu after is up to it
        Func<ItemType, string>? spawnItem;
        int cursorX;
        new int cursorY;
        Sprite hudItemSprite = Assets.GetSprite("hud_item");
        MenuPos itemNamePos = new MenuPos(Game.HalfClassicScreenW, 43);

        int cursorIndex => cursorY * GridColCount + cursorX;

        public SpawnItemGridMenu(Menu prevMenu, string title, List<Item> items, ItemType? selectedItemType, Action<ItemType> setItem) :
            this(prevMenu, title, items, selectedItemType)
        {
            this.setItem = setItem;
            SetDefaultFooter($"{Control.MenuSelectPrimary}: Select, {Control.MenuBack}: Back");
        }

        public SpawnItemGridMenu(Menu prevMenu, string title, List<Item> items, ItemType? selectedItemType, Func<ItemType, string> spawnItem) :
            this(prevMenu, title, items, selectedItemType)
        {
            this.spawnItem = spawnItem;
            SetDefaultFooter($"{Control.MenuSelectPrimary}: Spawn, {Control.MenuBack}: Back");
        }

        SpawnItemGridMenu(Menu prevMenu, string title, List<Item> items, ItemType? selectedItemType) : base(prevMenu)
        {
            this.items = items;
            this.selectedItemType = selectedItemType;
            this.title = title;
            startPos = new MenuPos((Game.ClassicScreenW - GridColCount * CellSize) / 2, 60);

            int selectedIndex = Math.Max(0, items.FindIndex(item => item.itemType == selectedItemType));
            cursorX = selectedIndex % GridColCount;
            cursorY = selectedIndex / GridColCount;
        }

        // The last row can be partly filled
        int GetRowLength(int row)
        {
            return Math.Min(GridColCount, items.Count - row * GridColCount);
        }

        int GetColumnLength(int col)
        {
            return (items.Count - col + GridColCount - 1) / GridColCount;
        }

        public override void Update()
        {
            base.Update();
            if (Menu.current != this) return;

            int prevCursorX = cursorX;
            int prevCursorY = cursorY;
            if (Game.input.IsPressed(Control.MenuLeft))
            {
                cursorX = WrapIndex(cursorX, -1, GetRowLength(cursorY), Control.MenuLeft);
            }
            else if (Game.input.IsPressed(Control.MenuRight))
            {
                cursorX = WrapIndex(cursorX, 1, GetRowLength(cursorY), Control.MenuRight);
            }
            else if (Game.input.IsPressed(Control.MenuUp))
            {
                cursorY = WrapIndex(cursorY, -1, GetColumnLength(cursorX), Control.MenuUp);
            }
            else if (Game.input.IsPressed(Control.MenuDown))
            {
                cursorY = WrapIndex(cursorY, 1, GetColumnLength(cursorX), Control.MenuDown);
            }
            else if (Game.input.IsPressed(Control.MenuSelectPrimary))
            {
                Item item = items[cursorIndex];
                if (spawnItem != null)
                {
                    string error = spawnItem(item.itemType);
                    if (error != "") ShowTemporaryFooterError(error);
                    return;
                }

                setItem!(item.itemType);
                ChangeMenu(prevMenu);
                return;
            }

            if (cursorX != prevCursorX || cursorY != prevCursorY)
            {
                Game.PlaySound("cursor");
            }
        }

        protected override string GetHelpText()
        {
            return items[cursorIndex].description;
        }

        public override void Render()
        {
            base.Render();
            for (int i = 0; i < items.Count; i++)
            {
                float cellX = startPos.x + (i % GridColCount) * CellSize;
                float cellY = startPos.y + (i / GridColCount) * CellSize;
                hudItemSprite.Render(drawer, cellX + CellSize / 2, cellY + CellSize / 2 - 1, items[i].hudSpriteIndex, ZIndex.UIGlobal);
                if (items[i].itemType == selectedItemType)
                {
                    drawer.DrawRectWH(cellX, cellY, CellSize, CellSize, false, Color.Green, 1);
                }
            }

            drawer.DrawText(items[cursorIndex].name, itemNamePos.x, itemNamePos.y, AlignX.Center);

            // Drawn after the green selected box so it shows on top when they overlap
            drawer.DrawRectWH(startPos.x + cursorX * CellSize, startPos.y + cursorY * CellSize, CellSize, CellSize, false, Color.White, 1);
        }
    }
}
