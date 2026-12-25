using Shared;
using Color = SFML.Graphics.Color;

namespace Royale2D
{
    // Your rupees and arrows, then your item slots laid out like the HUD's, with the highlighted one's name, rarity, description and damage under them.
    // Reads the live inventory every frame, since the match keeps running while it's open. Items are rearranged by picking one up
    // and placing it on another slot, and anything can be dropped. Both send a synced input rather than editing the inventory, so
    // they apply in lockstep (and in replays), and are checked again when they do
    public class InventoryMenu : Menu
    {
        const int BoxSize = 22;
        const int BoxSpacing = 2;
        // Between the passive slot and the active ones, with the HUD's divider in it. Same gap as the HUD's
        const int PassiveGap = 17;
        const int BoxesY = 70;
        const int MovePromptY = BoxesY + BoxSize + 9;
        const int NameY = BoxesY + BoxSize + 24;
        // Top of the first line under the name (rarity, passive slot, then the description)
        const int NameToInfoGap = 12;
        const int InfoLineHeight = 11;
        // The description is drawn outlined on the background rather than in the usual help box
        const int DescriptionGap = 2;
        const int DescriptionLineHeight = 8;
        const int DescriptionMaxWidth = 210;
        const int CurrencyY = 50;
        // The number font sits a little high next to the icons
        const int CurrencyTextOffsetY = 2;
        const int RupeesX = 92;
        const int ArrowsX = 148;
        const int CurrencyIconGap = 3;
        const string RupeesDescription = "The currency for shops and other services.";
        const string ArrowsDescription = "Ammo for the bow.";
        // In teams, everything above moves up to fit teammates' items at the bottom
        const int TeamsShiftY = 2;
        const int MaxTeammatesShown = 3;
        const int TeammateRowHeight = 17;
        const int TeammatesBottomY = 210;
        const int TeammateX = 28;
        const int TeammateNameToIconsGap = 4;
        const int TeammateIconSpacing = 17;
        const int TeammateCountIconHeight = 8;
        const int TeammateArrowsIconWidth = 14;

        Character character;
        bool isTeams;
        int shiftY;
        // Index into inventory.items, starting on the selected item
        int cursorSlot;
        // On the rupees and arrows row above the item slots instead. Remembered the next time it's opened, unlike the item slot
        bool onCurrencyRow
        {
            get => world.menuMemory.inventoryOnCurrencyRow;
            set => world.menuMemory.inventoryOnCurrencyRow = value;
        }
        bool isArrowsFocused
        {
            get => world.menuMemory.inventoryIsArrowsFocused;
            set => world.menuMemory.inventoryIsArrowsFocused = value;
        }
        // The slot whose item is picked up to be moved
        int? grabbedSlot;
        // Replays only show what happened
        bool canEdit;
        readonly System.Text.StringBuilder numberSb = new();

        public InventoryMenu(Menu prevMenu, Character character) : base(prevMenu)
        {
            this.character = character;
            cursorSlot = character.inventory.selectedItemIndex;
            canEdit = character.world.match is not ReplayMatch;
            isTeams = character.world.match.settings.isTeams;
            shiftY = isTeams ? TeamsShiftY : 0;
            title = "INVENTORY";
            RefreshFooter();
        }

        Inventory inventory => character.inventory;
        World world => character.world;
        int currencyY => CurrencyY - shiftY;
        int boxesY => BoxesY - shiftY;
        int movePromptY => MovePromptY - shiftY;
        int nameY => NameY - shiftY;

        static readonly string BackFooter = $"{Control.MenuBack}: Back";
        static readonly string PlaceFooter = $"{Control.MenuSelectPrimary}: Place, {Control.MenuBack}: Cancel";
        static readonly string DropFooter = $"{Control.MenuSelectPrimary}/{Control.MenuSelectTertiary}: Drop, {Control.MenuBack}: Back";
        static readonly string MoveDropFooter = $"{Control.MenuSelectPrimary}: Move, {Control.MenuSelectTertiary}: Drop, {Control.MenuBack}: Back";
        string shownFooter = "";

        // Every frame, since what's highlighted can run out or be used up while the menu is open. Only resets the footer when the
        // text changes, so a temporary error shown over it stays up
        void RefreshFooter()
        {
            string newFooter = !canEdit ? BackFooter
                : grabbedSlot != null ? PlaceFooter
                : !HasSomethingToDrop() ? BackFooter
                : onCurrencyRow ? DropFooter
                : MoveDropFooter;
            if (newFooter == shownFooter) return;
            shownFooter = newFooter;
            SetDefaultFooter(newFooter);
        }

        bool HasSomethingToDrop()
        {
            if (onCurrencyRow) return (isArrowsFocused ? character.arrows.value : character.rupees.value) > 0;
            return inventory.items[cursorSlot] != null;
        }

        // Slots in display order: the passive slot first when you have it, like the HUD
        int GetSlotCount() => Inventory.ActiveSlotCount + (inventory.hasPassiveSlot ? 1 : 0);

        int GetSlotAt(int displayIndex)
        {
            if (!inventory.hasPassiveSlot) return displayIndex;
            return displayIndex == 0 ? Inventory.PassiveSlotIndex : displayIndex - 1;
        }

        int GetDisplayIndex(int slot)
        {
            if (!inventory.hasPassiveSlot) return slot;
            return slot == Inventory.PassiveSlotIndex ? 0 : slot + 1;
        }

        void SetGrabbedSlot(int? slot)
        {
            grabbedSlot = slot;
            RefreshFooter();
        }

        void SetOnCurrencyRow(bool value)
        {
            if (onCurrencyRow == value) return;
            onCurrencyRow = value;
            Game.PlaySound("cursor");
            RefreshFooter();
        }

        // One queued input at a time. It's sent on the next world step, which is at most a frame away
        bool TryQueueControl(string control, int arg)
        {
            if (world.mainCharControlToPressNextFrame != null) return false;
            world.mainCharControlToPressNextFrame = control;
            world.mainCharControlArgNextFrame = arg;
            return true;
        }

        // Offline, the open menu pauses the match, so close it to let the drop play out
        bool TryQueueDrop(string control, int amount)
        {
            if (!TryQueueControl(control, amount)) return false;
            if (world.match is OfflineMatch)
            {
                world.menuMemory.Remember(this);
                ChangeMenu(null);
            }
            return true;
        }

        public override void Update()
        {
            // Back drops a picked up item instead of leaving
            if (grabbedSlot != null && Game.input.IsPressed(Control.MenuBack))
            {
                SetGrabbedSlot(null);
                Game.PlaySound("cursor");
                return;
            }

            base.Update();
            if (Menu.current != this) return;

            // The passive slot can't be highlighted once it's gone
            if (cursorSlot == Inventory.PassiveSlotIndex && !inventory.hasPassiveSlot) cursorSlot = inventory.selectedItemIndex;
            // The picked up item may have been used up or tossed in the meantime
            if (grabbedSlot is int grabbed && (inventory.items[grabbed] == null || (grabbed == Inventory.PassiveSlotIndex && !inventory.hasPassiveSlot)))
            {
                SetGrabbedSlot(null);
            }

            if (Game.input.IsPressed(Control.MenuUp) && grabbedSlot == null) SetOnCurrencyRow(true);
            else if (Game.input.IsPressed(Control.MenuDown)) SetOnCurrencyRow(false);

            int delta = Game.input.IsPressed(Control.MenuLeft) ? -1 : Game.input.IsPressed(Control.MenuRight) ? 1 : 0;
            if (delta != 0) MoveCursorX(delta);
            RefreshFooter();

            if (!canEdit) return;
            if (Game.input.IsPressed(Control.MenuSelectPrimary))
            {
                if (onCurrencyRow) OnDrop();
                else OnSelect();
            }
            else if (Game.input.IsPressed(Control.MenuSelectTertiary) && grabbedSlot == null) OnDrop();
        }

        void MoveCursorX(int delta)
        {
            string control = delta < 0 ? Control.MenuLeft : Control.MenuRight;
            if (onCurrencyRow)
            {
                bool newIsArrowsFocused = WrapIndex(isArrowsFocused ? 1 : 0, delta, 2, control) == 1;
                if (newIsArrowsFocused == isArrowsFocused) return;
                isArrowsFocused = newIsArrowsFocused;
                Game.PlaySound("cursor");
                return;
            }

            int displayIndex = WrapIndex(GetDisplayIndex(cursorSlot), delta, GetSlotCount(), control);
            int newSlot = GetSlotAt(displayIndex);
            if (newSlot == cursorSlot) return;
            cursorSlot = newSlot;
            Game.PlaySound("cursor");
        }

        void OnSelect()
        {
            if (grabbedSlot is not int grabbed)
            {
                if (inventory.items[cursorSlot] == null) return;
                SetGrabbedSlot(cursorSlot);
                Game.PlaySound("cursor");
                return;
            }

            if (grabbed == cursorSlot)
            {
                SetGrabbedSlot(null);
                Game.PlaySound("cursor");
                return;
            }

            string? error = inventory.GetSwapSlotsError(grabbed, cursorSlot);
            if (error != null)
            {
                // Sets the default footer, so before showing the error over it
                SetGrabbedSlot(null);
                ShowTemporaryFooterError(error);
                return;
            }

            if (!TryQueueControl(Control.SwapItems, SyncedInputReader.GetSwapItemsArg(grabbed, cursorSlot))) return;
            SetGrabbedSlot(null);
            Game.PlaySound("cursor");
        }

        // Stacks of more than one ask how many first
        void OnDrop()
        {
            if (onCurrencyRow)
            {
                Stat stat = isArrowsFocused ? character.arrows : character.rupees;
                string control = isArrowsFocused ? Control.DropArrows : Control.DropRupees;
                if (stat.value == 1) TryQueueDrop(control, 1);
                else if (stat.value > 1) OpenDropAmountMenu(isArrowsFocused ? "Arrows" : "Rupees", control, () => stat.value);
                return;
            }

            int slot = cursorSlot;
            InventoryItem? item = inventory.items[slot];
            if (item == null) return;
            string dropControl = Control.DropItemControls[slot];
            if (!item.item.usesQuantity || item.quantity <= 1)
            {
                TryQueueDrop(dropControl, item.quantity);
                return;
            }

            // Gone (0) once that item leaves the slot, i.e. moved or used up
            OpenDropAmountMenu(CollectFieldItemPA.GetItemName(world, item.item), dropControl, () => inventory.items[slot] == item ? item.quantity : 0);
        }

        void OpenDropAmountMenu(string name, string control, Func<int> getAvailable)
        {
            Dictionary<string, int> lastDropAmounts = world.menuMemory.lastDropAmounts;
            int startAmount = lastDropAmounts.GetValueOrDefault(name, int.MaxValue);
            ChangeMenu(new DropAmountMenu(this, name, getAvailable, startAmount, (amount) =>
            {
                if (!TryQueueDrop(control, amount)) return false;
                lastDropAmounts[name] = amount;
                return true;
            }));
        }

        // Wrapped once per description rather than every frame
        string wrappedDescription = "";
        List<string> descriptionLines = [];

        // The damage row is one more line under the description
        void RenderDescription(int topY, int damage)
        {
            string description = GetDescription();
            if (description != wrappedDescription)
            {
                wrappedDescription = description;
                descriptionLines = BitmapFont.FromFontType(FontType.Small).WrapText(description, DescriptionMaxWidth);
            }
            for (int i = 0; i < descriptionLines.Count; i++)
            {
                drawer.DrawText(descriptionLines[i], Game.HalfClassicScreenW, topY + (i * DescriptionLineHeight), alignX: AlignX.Center, fontType: FontType.Small);
            }
            if (damage > 0)
            {
                ItemHelpBox.RenderDamage(drawer, damage, Game.HalfClassicScreenW, topY + (descriptionLines.Count * DescriptionLineHeight), ZIndex.UIGlobal);
            }
        }

        string GetDescription()
        {
            if (onCurrencyRow) return isArrowsFocused ? ArrowsDescription : RupeesDescription;
            return inventory.items[cursorSlot]?.item.description ?? "";
        }

        public override void Render()
        {
            base.Render();
            RenderCurrencyRow();
            RenderItemRow();

            string name;
            string detail = "";
            (string text, Color color)? rarity = null;
            int damage = 0;
            if (onCurrencyRow)
            {
                name = isArrowsFocused ? "Arrows" : "Rupees";
            }
            else
            {
                InventoryItem? item = inventory.items[cursorSlot];
                name = item != null ? CollectFieldItemPA.GetItemName(world, item.item) : "Empty";
                if (item != null)
                {
                    rarity = GetRarity(world, item);
                    damage = Damagers.mainItemDamages.GetValueOrDefault(item.item.itemType);
                }
                detail = cursorSlot == Inventory.PassiveSlotIndex ? "Extra slot (can't be selected)" : "";
            }
            if (grabbedSlot != null)
            {
                drawer.DrawText("Choose where to move it", Game.HalfClassicScreenW, movePromptY, alignX: AlignX.Center, alignY: AlignY.Middle, fontType: FontType.Small);
            }
            drawer.DrawText(name, Game.HalfClassicScreenW, nameY, alignX: AlignX.Center, alignY: AlignY.Middle);

            // Stacked under the name, each line only taking space when shown
            int y = nameY + NameToInfoGap;
            if (rarity is (string rarityText, Color rarityColor))
            {
                drawer.DrawText(rarityText, Game.HalfClassicScreenW, y, alignX: AlignX.Center, fontType: FontType.Small, color: rarityColor);
                y += InfoLineHeight;
            }
            if (detail != "")
            {
                drawer.DrawText(detail, Game.HalfClassicScreenW, y, alignX: AlignX.Center, fontType: FontType.Small);
                y += InfoLineHeight;
            }
            RenderDescription(y + DescriptionGap, damage);
            if (isTeams) RenderTeammates();
        }

        // Bottom anchored, so fewer teammates leave more room for the description
        void RenderTeammates()
        {
            int teammateCount = 0;
            foreach (Character other in world.characters)
            {
                if (IsShownTeammate(other) && ++teammateCount == MaxTeammatesShown) break;
            }

            int rowCenterY = TeammatesBottomY - (teammateCount * TeammateRowHeight) + (TeammateRowHeight / 2);
            int shown = 0;
            Sprite itemSprite = Assets.GetSprite("hud_item");
            foreach (Character teammate in world.characters)
            {
                if (shown == teammateCount) break;
                if (!IsShownTeammate(teammate)) continue;
                shown++;

                float nameWidth = drawer.DrawText(teammate.player.displayName, TeammateX, rowCenterY, alignY: AlignY.Middle, fontType: FontType.Small);
                float iconCenterX = TeammateX + nameWidth + TeammateNameToIconsGap + (TeammateIconSpacing / 2);
                foreach (InventoryItem? item in teammate.inventory.items)
                {
                    if (item == null) continue;
                    itemSprite.Render(drawer, iconCenterX, rowCenterY, HUD.GetItemSpriteIndex(teammate, item), ZIndex.UIGlobal);
                    iconCenterX += TeammateIconSpacing;
                }

                // Icons share a column, and so do the numbers after the wider arrows icon
                float countIconsX = iconCenterX - (TeammateIconSpacing / 2) + TeammateNameToIconsGap;
                float countsX = countIconsX + TeammateArrowsIconWidth + CurrencyIconGap;
                int arrowsY = rowCenterY - TeammateCountIconHeight;
                Assets.GetSprite("hud_arrows").Render(drawer, countIconsX, arrowsY, 0, ZIndex.UIGlobal);
                drawer.DrawText(numberSb.Format(teammate.arrows.value, "00"), countsX, arrowsY + CurrencyTextOffsetY, zIndex: ZIndex.UIGlobal, fontType: FontType.NumberHUD);
                Assets.GetSprite("hud_rupee").Render(drawer, countIconsX, rowCenterY, 0, ZIndex.UIGlobal);
                drawer.DrawText(numberSb.Format(teammate.rupees.value, "000"), countsX, rowCenterY + CurrencyTextOffsetY, zIndex: ZIndex.UIGlobal, fontType: FontType.NumberHUD);
                rowCenterY += TeammateRowHeight;
            }
        }

        bool IsShownTeammate(Character other) => other != character && other.IsAlliedWith(character) && other.IsCompeting();

        // Same tier colors as the website's
        static readonly Color VeryCommonColor = new Color(0x6f, 0xd9, 0x6f);
        static readonly Color CommonColor = new Color(0x6c, 0xb4, 0xff);
        static readonly Color UncommonColor = new Color(0xff, 0x70, 0x70);
        static readonly Color RareColor = new Color(0xc7, 0x92, 0xff);
        static readonly Color VeryRareColor = new Color(0xff, 0xa6, 0x4d);
        static readonly Color LegendaryColor = new Color(0xff, 0xd7, 0x00);

        // The pedestal master sword and the triforce are legendary. Other items show their tier in this match's item switch, and
        // nothing if they can't spawn randomly
        public static (string text, Color color)? GetRarity(World world, InventoryItem inventoryItem)
        {
            ItemType itemType = inventoryItem.itemType;
            if (ItemRarityChart.IsMasterSword(itemType) && !world.IsMasterSwordRandomized()) return ("Legendary", LegendaryColor);
            if (itemType == ItemType.triforce) return ("Legendary", LegendaryColor);

            return ItemRarityChart.GetFrequency(world.match.settings.gameModeSettings, itemType) switch
            {
                ItemFrequency.VeryCommon => ("Very common", VeryCommonColor),
                ItemFrequency.Common => ("Common", CommonColor),
                ItemFrequency.Uncommon => ("Uncommon", UncommonColor),
                ItemFrequency.Rare => ("Rare", RareColor),
                ItemFrequency.VeryRare => ("Very rare", VeryRareColor),
                _ => null
            };
        }

        // Null for frequencies that don't spawn randomly
        public static Color? GetFrequencyColor(ItemFrequency frequency)
        {
            return frequency switch
            {
                ItemFrequency.VeryCommon => VeryCommonColor,
                ItemFrequency.Common => CommonColor,
                ItemFrequency.Uncommon => UncommonColor,
                ItemFrequency.Rare => RareColor,
                ItemFrequency.VeryRare => VeryRareColor,
                _ => null
            };
        }

        // Like the HUD's counters, with the menu's fairy cursor on the highlighted one
        void RenderCurrencyRow()
        {
            Assets.GetSprite("hud_rupee").Render(drawer, RupeesX, currencyY, 0, ZIndex.UIGlobal);
            drawer.DrawText(numberSb.Format(character.rupees.value, "000"), RupeesX + 8 + CurrencyIconGap, currencyY + CurrencyTextOffsetY, zIndex: ZIndex.UIGlobal, fontType: FontType.NumberHUD);
            Assets.GetSprite("hud_arrows").Render(drawer, ArrowsX, currencyY, 0, ZIndex.UIGlobal);
            drawer.DrawText(numberSb.Format(character.arrows.value, "00"), ArrowsX + 14 + CurrencyIconGap, currencyY + CurrencyTextOffsetY, zIndex: ZIndex.UIGlobal, fontType: FontType.NumberHUD);

            if (onCurrencyRow)
            {
                int x = isArrowsFocused ? ArrowsX : RupeesX;
                fairyCursor.Render(drawer, x - cursorXOff, currencyY + 4, ZIndex.UIGlobal);
            }
        }

        void RenderItemRow()
        {
            int slotCount = GetSlotCount();
            int rowWidth = (Inventory.ActiveSlotCount * BoxSize) + ((Inventory.ActiveSlotCount - 1) * BoxSpacing) + (inventory.hasPassiveSlot ? BoxSize + PassiveGap : 0);
            int x = (Game.ClassicScreenW - rowWidth) / 2;
            Sprite boxSprite = Assets.GetSprite("hud_item_box");
            Sprite itemSprite = Assets.GetSprite("hud_item");

            for (int displayIndex = 0; displayIndex < slotCount; displayIndex++)
            {
                int slot = GetSlotAt(displayIndex);
                InventoryItem? item = inventory.items[slot];
                Point center = new Point(x + (BoxSize / 2), boxesY + (BoxSize / 2));

                boxSprite.Render(drawer, x, boxesY, 0);
                if (item != null)
                {
                    itemSprite.Render(drawer, center, HUD.GetItemSpriteIndex(character, item), ZIndex.UIGlobal);
                    if (item.item.usesQuantity)
                    {
                        drawer.DrawText(numberSb.Clear().Append(item.quantity), x + 18, boxesY + 12, AlignX.Right, zIndex: ZIndex.UIGlobal, fontType: FontType.Small, letterSpacing: -1);
                    }
                }
                // The picked up item keeps the same highlight as the cursor
                if ((slot == cursorSlot && !onCurrencyRow) || slot == grabbedSlot)
                {
                    Assets.GetSprite("hud_item_box_selected").Render(drawer, center, 0, ZIndex.UIGlobal);
                }

                x += BoxSize + (slot == Inventory.PassiveSlotIndex ? PassiveGap : BoxSpacing);
                if (slot == Inventory.PassiveSlotIndex)
                {
                    HUD.DrawPassiveSlotDivider(drawer, new Point(x, boxesY));
                }
            }
        }
    }

    // How much of a stack (or rupees or arrows) to drop, starting at the last amount dropped, or all of it the first time. Follows the live amount: one that drops below the
    // chosen number pulls it down, and none left closes the menu
    public class DropAmountMenu : Menu
    {
        const int BigStep = 10;
        const int NameY = 80;
        const int AmountY = 104;
        const int CaretGap = 4;

        string name;
        Func<int> getAvailable;
        // False if it couldn't be sent yet, so the menu stays open to try again
        Func<int, bool> drop;
        int amount;
        readonly System.Text.StringBuilder amountSb = new();
        readonly System.Text.StringBuilder availableSb = new();

        public DropAmountMenu(Menu prevMenu, string name, Func<int> getAvailable, int startAmount, Func<int, bool> drop) : base(prevMenu)
        {
            this.name = name;
            this.getAvailable = getAvailable;
            this.drop = drop;
            amount = Math.Min(startAmount, getAvailable());
            title = "DROP";
            SetDefaultFooter($"</>/^/`: Change, {Control.MenuSelectPrimary}: Drop, {Control.MenuBack}: Back");
        }

        public override void Update()
        {
            base.Update();
            if (Menu.current != this) return;

            int available = getAvailable();
            if (available <= 0)
            {
                ChangeMenu(prevMenu);
                return;
            }

            (int delta, string control) = Game.input.IsPressed(Control.MenuLeft) ? (-1, Control.MenuLeft)
                : Game.input.IsPressed(Control.MenuRight) ? (1, Control.MenuRight)
                : Game.input.IsPressed(Control.MenuDown) ? (-BigStep, Control.MenuDown)
                : Game.input.IsPressed(Control.MenuUp) ? (BigStep, Control.MenuUp)
                : (0, "");
            int max = Math.Min(available, SyncedInputReader.MaxSpecialActionArg);
            int newAmount = Math.Clamp(amount + delta, 1, max);
            // Only wraps from the very end, so a big step stops there first. Held repeats don't wrap, like WrapIndex
            if (delta != 0 && newAmount == amount && !Game.input.IsRepeatPressed(control)) newAmount = delta > 0 ? 1 : max;
            if (newAmount != amount)
            {
                if (delta != 0) Game.PlaySound("cursor");
                amount = newAmount;
            }

            // The drop may have closed the menus already
            if (Game.input.IsPressed(Control.MenuSelectPrimary) && drop(amount) && Menu.current == this)
            {
                ChangeMenu(prevMenu);
            }
        }

        public override void Render()
        {
            base.Render();
            drawer.DrawText(name, Game.HalfClassicScreenW, NameY, alignX: AlignX.Center, alignY: AlignY.Middle);

            float amountWidth = drawer.DrawText(amountSb.Clear().Append(amount), Game.HalfClassicScreenW, AmountY, alignX: AlignX.Center, alignY: AlignY.Middle);
            if (time % 60 < 30)
            {
                float halfWidth = amountWidth / 2;
                drawer.DrawText("<", Game.HalfClassicScreenW - halfWidth - CaretGap, AmountY, alignX: AlignX.Right, alignY: AlignY.Middle);
                drawer.DrawText(">", Game.HalfClassicScreenW + halfWidth + CaretGap, AmountY, alignX: AlignX.Left, alignY: AlignY.Middle);
            }
            drawer.DrawText(availableSb.Clear().Append("of ").Append(getAvailable()), Game.HalfClassicScreenW, AmountY + 16, alignX: AlignX.Center, alignY: AlignY.Middle, fontType: FontType.Small);
        }
    }
}
