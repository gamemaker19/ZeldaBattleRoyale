using Shared;

namespace Royale2D
{
    // Picks an item from pickableItems for each of the first slotCount inventory slots. Initial items that aren't pickable are cleared.
    // Edits a local copy, so subclasses decide what back and confirm do with slotItems
    public abstract class ItemPickerMenu : Menu
    {
        readonly List<Item> pickableItems;
        readonly List<string> itemOptions;
        protected readonly ItemType?[] slotItems;
        // Rows whose item differs from these are drawn as modified. Null for no highlighting
        protected ItemType?[]? unmodifiedSlotItems;
        readonly IReadOnlyList<ItemType?> initialItems;

        protected static string ChangeClearFooter => $"</>: Change, {Control.MenuSelectPrimary}: Grid, {Control.MenuSelectSecondary}: Clear";

        protected static string GetChoiceTitle(GameModeSettings settings)
        {
            return settings.maxChoiceItems == 1 ? "CHOOSE SPAWN ITEM" : "CHOOSE SPAWN ITEMS";
        }

        protected ItemPickerMenu(Menu? prevMenu, string title, int slotCount, List<Item> pickableItems, IReadOnlyList<ItemType?> initialItems, bool twoLineFooter = false) :
            base(prevMenu, twoLineFooter: twoLineFooter)
        {
            this.title = title;
            this.pickableItems = pickableItems;
            this.initialItems = initialItems;
            itemOptions = ["Empty", .. pickableItems.Select(item => item.name)];

            slotItems = new ItemType?[Math.Clamp(slotCount, GameModeSettings.MinChoiceItems, GameModeSettings.MaxSpawnItems)];
            for (int i = 0; i < slotItems.Length; i++)
            {
                ItemType? itemType = i < initialItems.Count ? initialItems[i] : null;
                slotItems[i] = pickableItems.Any(item => item.itemType == itemType) ? itemType : null;

                int slot = i;
                menuOptions.Add(new ItemSlotMenuOption($"Item {slot + 1}: ", itemOptions, () => GetOptionIndex(slot), (index) => SetOptionIndex(slot, index), () => GetItem(slot))
                {
                    isModified = () => unmodifiedSlotItems != null && slotItems[slot] != unmodifiedSlotItems[slot]
                });
            }
            menuOptions.Add(PresetsMenuOption.Create(CreatePresetListMenu));
        }

        PresetListMenu<ItemsPreset> CreatePresetListMenu(bool isSaving)
        {
            return new PresetListMenu<ItemsPreset>(this, Presets.items, isSaving, () => new ItemsPreset { items = slotItems.OfType<ItemType>().ToList() }, LoadPreset, GetPresetIcons);
        }

        // The preset's first MaxSpawnItems known items. Ones that aren't pickable here are skipped, and the rest fill the slots in order
        List<PresetIcon> GetPresetIcons(ItemsPreset preset)
        {
            List<PresetIcon> icons = [];
            int loadCount = 0;
            foreach (ItemType itemType in preset.items)
            {
                if (icons.Count >= GameModeSettings.MaxSpawnItems) break;
                if (!Items.items.TryGetValue(itemType, out Item? item)) continue;
                bool willLoad = loadCount < slotItems.Length && pickableItems.Any(pickableItem => pickableItem.itemType == itemType);
                if (willLoad) loadCount++;
                icons.Add(new PresetIcon(item, willLoad));
            }
            return icons;
        }

        void LoadPreset(ItemsPreset preset)
        {
            List<ItemType> loadedItems = GetPresetIcons(preset).Where(icon => icon.willLoad).Select(icon => icon.item.itemType).ToList();
            for (int slot = 0; slot < slotItems.Length; slot++)
            {
                slotItems[slot] = slot < loadedItems.Count ? loadedItems[slot] : null;
            }
        }

        protected override string GetHelpText()
        {
            if (cursorY >= slotItems.Length || slotItems[cursorY] is not ItemType itemType) return base.GetHelpText();
            return Items.items[itemType].description;
        }

        public override void Update()
        {
            base.Update();
            if (Menu.current != this || cursorY >= slotItems.Length) return;

            if (Game.input.IsPressed(Control.MenuSelectSecondary))
            {
                slotItems[cursorY] = null;
            }
            else if (Game.input.IsPressed(Control.MenuSelectPrimary) && pickableItems.Count > 0)
            {
                int slot = cursorY;
                ChangeMenu(new SpawnItemGridMenu(this, title, pickableItems, slotItems[slot], (itemType) => slotItems[slot] = itemType));
            }
        }

        Item? GetItem(int slot)
        {
            ItemType? itemType = slotItems[slot];
            return itemType == null ? null : pickableItems.Find(item => item.itemType == itemType);
        }

        int GetOptionIndex(int slot)
        {
            ItemType? itemType = slotItems[slot];
            return itemType == null ? 0 : pickableItems.FindIndex(item => item.itemType == itemType) + 1;
        }

        void SetOptionIndex(int slot, int index)
        {
            slotItems[slot] = index == 0 ? null : pickableItems[index - 1].itemType;
        }

        // For player choice items. Nothing pickable (i.e. every item is limited out) can't be helped, so it doesn't block
        protected bool CheckHasChoiceItem()
        {
            if (pickableItems.Count == 0 || slotItems.Any(itemType => itemType != null)) return true;
            ShowTemporaryFooterError("Choose at least one item.");
            return false;
        }

        protected List<SpawnItem> GetSpawnItems()
        {
            List<SpawnItem> spawnItems = [];
            for (int slot = 0; slot < slotItems.Length; slot++)
            {
                if (slotItems[slot] is ItemType itemType) spawnItems.Add(new SpawnItem { slot = slot, itemType = itemType });
            }
            return spawnItems;
        }

        // Keeps saved picks in slots not shown or not pickable here, so a match with fewer choice items or stricter settings doesn't lose them
        protected void SaveAsLastPlayerChoiceItems()
        {
            List<SpawnItem> spawnItems = [];
            for (int slot = 0; slot < GameModeSettings.MaxSpawnItems; slot++)
            {
                ItemType? initialItem = slot < initialItems.Count ? initialItems[slot] : null;
                bool keepInitial = slot >= slotItems.Length || (slotItems[slot] == null && !pickableItems.Any(item => item.itemType == initialItem));
                if ((keepInitial ? initialItem : slotItems[slot]) is ItemType itemType) spawnItems.Add(new SpawnItem { slot = slot, itemType = itemType });
            }
            Options.main.lastPlayerChoiceItems = spawnItems;
            Options.main.SaveToFile();
        }

        protected static ItemType?[] ToSlotItems(List<SpawnItem> spawnItems)
        {
            ItemType?[] items = new ItemType?[GameModeSettings.MaxSpawnItems];
            foreach (SpawnItem spawnItem in spawnItems)
            {
                if (spawnItem.slot >= 0 && spawnItem.slot < items.Length) items[spawnItem.slot] = spawnItem.itemType;
            }
            return items;
        }
    }

    // Draws the item's HUD icon between the slot label and the item name
    public class ItemSlotMenuOption : ListMenuOption
    {
        const int IconSize = 16;
        const int IconGap = 2;
        Func<Item?> getItem;

        public ItemSlotMenuOption(string text, List<string> options, Func<int> getIndex, Action<int> setIndex, Func<Item?> getItem) :
            base(text, options, getIndex, setIndex, wrap: true)
        {
            this.getItem = getItem;
        }

        public override void Render(Drawer drawer, int x, int y)
        {
            float labelWidth = drawer.DrawText(text, x, y, fontType: fontType, color: textColor);
            if (getItem() is Item item)
            {
                Assets.GetSprite("hud_item").Render(drawer, x + labelWidth + (IconSize / 2), y + (IconSize / 2) - 1, item.hudSpriteIndex, ZIndex.UIGlobal);
            }
            drawer.DrawText(listOptions[getIndex()], x + labelWidth + IconSize + IconGap, y, fontType: fontType, color: textColor);
        }
    }

    // The fixed items everyone spawns with, saved into the settings on back
    public class SpawnItemsMenu : ItemPickerMenu
    {
        GameModeSettings settings;

        public SpawnItemsMenu(Menu prevMenu, GameModeSettings settings, GameModeSettings mapDefaults) : base(prevMenu, "SPAWN ITEMS", GameModeSettings.MaxSpawnItems, Items.GetPoolItems(settings), ToSlotItems(settings.spawnItems), twoLineFooter: true)
        {
            this.settings = settings;
            unmodifiedSlotItems = ToSlotItems(mapDefaults.spawnItems);
            SetDefaultFooter($"{ChangeClearFooter},\n{SaveDiscardFooter}");
            EnableSaveDiscard();
        }

        protected override bool HasChanges()
        {
            return !GetSpawnItems().SequenceEqual(settings.spawnItems);
        }

        public override void OnBack()
        {
            settings.spawnItems = GetSpawnItems();
        }
    }

    // Player choice spawn items online, shown to everyone once the host starts, with the settings locked. No going back, only submitting or
    // leaving, and anyone leaving ends the match for everyone
    public class OnlineChoiceItemsMenu : ItemPickerMenu
    {
        const string SubmitErrorTitle = "Couldn't submit items.";
        OnlineMatch match;

        public OnlineChoiceItemsMenu(OnlineMatch match) :
            base(null, GetChoiceTitle(match.settings.gameModeSettings), match.settings.gameModeSettings.maxChoiceItems, Items.GetPlayerChoiceItems(match.settings.gameModeSettings), ToSlotItems(Options.main.lastPlayerChoiceItems),
                twoLineFooter: true)
        {
            this.match = match;
            SetDefaultFooter($"{ChangeClearFooter},\n{Control.MenuBack}: Leave");
            SetStartPrompt($"{Control.MenuStart}: Submit");
        }

        public override void Update()
        {
            if (TryConfirmLeave(this, match)) return;
            base.Update();
            if (Menu.current == this && Game.input.IsFreshPressed(Control.MenuStart)) Submit();
        }

        void Submit()
        {
            if (!CheckHasChoiceItem()) return;
            try
            {
                match.matchTcpClient.SendTcpRequest<bool>(new SetPlayerSpawnItemsRequest(match.settings.matchId, match.mainPlayer.id, GetSpawnItems(), OnlineMatch.JoinToken));
                SaveAsLastPlayerChoiceItems();
                ChangeMenu(new SpawnItemsWaitingMenu(match));
            }
            catch (Exception ex)
            {
                ChangeMenu(MessageMenu.CreateErrorMenu(this, SubmitErrorTitle, ex.Message));
            }
        }

        public static bool TryConfirmLeave(Menu menu, OnlineMatch match)
        {
            if (!Game.input.IsPressed(Control.MenuBack)) return false;
            ChangeMenu(new ConfirmationMenu(menu, () => match.Leave("", true), "Leave? This ends the match for everyone."));
            return true;
        }
    }

    // After submitting, until the relay server starts the match, which closes all menus
    public class SpawnItemsWaitingMenu : Menu
    {
        OnlineMatch match;

        public SpawnItemsWaitingMenu(OnlineMatch match)
        {
            this.match = match;
            title = "ITEMS CHOSEN";
            SetTopLine("Waiting for other players...");
            SetDefaultFooter($"{Control.MenuBack}: Leave");
        }

        public override void Update()
        {
            if (OnlineChoiceItemsMenu.TryConfirmLeave(this, match)) return;
            base.Update();
        }
    }

    // Player choice spawn items: the player picks their own before an offline match starts. Back keeps the picks for next time
    public class PlayerChoiceItemsMenu : ItemPickerMenu
    {
        Action<List<SpawnItem>> startMatch;

        public PlayerChoiceItemsMenu(Menu prevMenu, GameModeSettings settings, Action<List<SpawnItem>> startMatch) :
            base(prevMenu, GetChoiceTitle(settings), settings.maxChoiceItems, Items.GetPlayerChoiceItems(settings), ToSlotItems(Options.main.lastPlayerChoiceItems), twoLineFooter: true)
        {
            this.startMatch = startMatch;
            SetDefaultFooter($"{ChangeClearFooter},\n{Control.MenuBack}: Back");
            SetStartPrompt($"{Control.MenuStart}: Start");
        }

        public override void OnBack()
        {
            SaveAsLastPlayerChoiceItems();
        }

        public override void Update()
        {
            base.Update();
            if (Menu.current == this && Game.input.IsPressed(Control.MenuStart) && CheckHasChoiceItem())
            {
                SaveAsLastPlayerChoiceItems();
                startMatch(GetSpawnItems());
            }
        }
    }
}
