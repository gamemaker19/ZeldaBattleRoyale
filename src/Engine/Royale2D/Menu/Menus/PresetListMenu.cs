using Shared;
using Color = SFML.Graphics.Color;

namespace Royale2D
{
    public readonly record struct PresetIcon(Item item, bool willLoad);

    // Preset slots 1 to Presets.SlotCount, picked to load from or to save to. Rename and delete work in either mode. Reads the files on
    // creation, so hand edits show up the next time it's opened
    public class PresetListMenu<T> : Menu where T : Preset
    {
        const int RightMargin = 24;
        const int IconNameGap = 4;

        PresetStore<T> store;
        bool isSaving;
        Func<T> createPreset;
        Action<T> loadPreset;
        // Icons drawn after the name, i.e. an items preset's items. Null for no icons
        Func<T, List<PresetIcon>>? getIcons;
        List<PresetSlot<T>> slots = [];

        public PresetListMenu(Menu prevMenu, PresetStore<T> store, bool isSaving, Func<T> createPreset, Action<T> loadPreset, Func<T, List<PresetIcon>>? getIcons = null) :
            base(prevMenu, twoLineFooter: true)
        {
            this.store = store;
            this.isSaving = isSaving;
            this.createPreset = createPreset;
            this.loadPreset = loadPreset;
            this.getIcons = getIcons;
            title = isSaving ? "SAVE PRESET" : "LOAD PRESET";
            startPos = new MenuPos(48, 46);
            ySpacing = 18;
            SetDefaultFooter($"{Control.MenuSelectPrimary}: {(isSaving ? "Save" : "Load")}, {Control.MenuSelectSecondary}: Rename,\n{Control.MenuSelectTertiary}: Delete, {Control.MenuBack}: Back");
            ReadSlots();
        }

        void ReadSlots()
        {
            slots = store.ReadSlots();
            menuOptions.Clear();
            BitmapFont font = BitmapFont.FromFontType(FontType.Normal);
            int iconsX = Game.ClassicScreenW - RightMargin - GameModeSettings.MaxSpawnItems * PresetSlotMenuOption.IconSize;
            int nameEndX = getIcons != null ? iconsX - IconNameGap : Game.ClassicScreenW - RightMargin;
            int maxNameWidth = nameEndX - startPos.x - PresetSlotMenuOption.NameOffsetX;
            foreach (PresetSlot<T> slot in slots)
            {
                string name = slot.preset?.name ?? (slot.unreadable ? "(Unreadable)" : "(Empty)");
                if (font.GetTextWidth(name) > maxNameWidth) name = font.Ellipsize(name, maxNameWidth);
                List<PresetIcon> icons = slot.preset != null && getIcons != null ? getIcons(slot.preset) : [];
                PresetSlot<T> selectedSlot = slot;
                menuOptions.Add(new PresetSlotMenuOption($"{slot.slot}.", name, slot.preset == null, icons, iconsX, () => Select(selectedSlot)));
            }
        }

        public override void Update()
        {
            base.Update();
            if (Menu.current != this) return;

            if (Game.input.IsPressed(Control.MenuSelectSecondary))
            {
                Rename(slots[cursorY]);
            }
            else if (Game.input.IsPressed(Control.MenuSelectTertiary))
            {
                ConfirmDelete(slots[cursorY]);
            }
        }

        void Select(PresetSlot<T> slot)
        {
            if (isSaving)
            {
                if (slot.isEmpty)
                {
                    ChangeMenu(CreateSaveNameMenu(slot));
                    return;
                }
                string message = slot.preset != null ? $"Overwrite '{slot.preset.name}'?" : "Overwrite unreadable preset?";
                ChangeMenu(new ConfirmationMenu(this, () => ChangeMenu(CreateSaveNameMenu(slot)), message));
            }
            else if (slot.preset != null)
            {
                loadPreset(slot.preset);
                GoBackWithFooter($"Loaded '{slot.preset.name}'.");
            }
            else
            {
                ShowSlotError(slot);
            }
        }

        EnterTextMenu CreateSaveNameMenu(PresetSlot<T> slot)
        {
            return CreateNameMenu("SAVE PRESET", slot.preset?.name ?? Presets.GetDefaultName(slot.slot), (name) =>
            {
                T preset = createPreset();
                preset.name = Presets.SanitizeName(name, slot.slot);
                if (TryWrite(slot.slot, preset)) GoBackWithFooter($"Saved to slot {slot.slot}.");
            });
        }

        void Rename(PresetSlot<T> slot)
        {
            if (slot.preset is not T preset)
            {
                ShowSlotError(slot);
                return;
            }

            ChangeMenu(CreateNameMenu("RENAME PRESET", preset.name, (name) =>
            {
                preset.name = Presets.SanitizeName(name, slot.slot);
                if (TryWrite(slot.slot, preset))
                {
                    ReadSlots();
                    ChangeMenu(this);
                }
            }));
        }

        void ConfirmDelete(PresetSlot<T> slot)
        {
            if (slot.isEmpty)
            {
                ShowSlotError(slot);
                return;
            }

            string message = slot.preset != null ? $"Delete '{slot.preset.name}'?" : "Delete unreadable preset?";
            ChangeMenu(new ConfirmationMenu(this, () => Delete(slot.slot), message));
        }

        void Delete(int slot)
        {
            try
            {
                store.Delete(slot);
                ReadSlots();
                ChangeMenu(this);
            }
            catch
            {
                ReadSlots();
                ChangeMenu(PlayerNameMenu.CreateSaveFailedMenu(this));
            }
        }

        bool TryWrite(int slot, T preset)
        {
            try
            {
                store.Write(slot, preset);
                return true;
            }
            catch
            {
                ReadSlots();
                ChangeMenu(PlayerNameMenu.CreateSaveFailedMenu(this));
                return false;
            }
        }

        EnterTextMenu CreateNameMenu(string title, string text, Action<string> submit)
        {
            return new EnterTextMenu(this, title, "Enter a name:", Presets.MaxNameLength, submit) { text = text };
        }

        void ShowSlotError(PresetSlot<T> slot)
        {
            ShowTemporaryFooterError(slot.unreadable ? "This preset's file can't be read." : "This slot is empty.");
        }

        void GoBackWithFooter(string text)
        {
            ChangeMenu(prevMenu);
            prevMenu?.ShowTemporaryFooter(text);
        }
    }

    public static class PresetsMenuOption
    {
        const string Save = "Save";

        // Left/right picks loading or saving, and select opens the preset list for it
        public static MenuOption Create(Func<bool, Menu> createPresetListMenu)
        {
            return new TransitionMenuOption("Presets", (option) => createPresetListMenu(option == Save)).AddOptions([Save, "Load"]);
        }
    }

    // A preset slot's row: its number, its name, then its icons. Icons of items that wouldn't load are dimmed
    public class PresetSlotMenuOption : MenuOption
    {
        public const int NameOffsetX = 20;
        public const int IconSize = 16;
        static readonly Color EmptyColor = new(128, 128, 128);
        static readonly Color UnloadableIconShade = new(0, 0, 0, 160);

        string name;
        bool isEmpty;
        List<PresetIcon> icons;
        int iconsX;
        Sprite hudItemSprite = Assets.GetSprite("hud_item");

        public PresetSlotMenuOption(string text, string name, bool isEmpty, List<PresetIcon> icons, int iconsX, Action selectAction) : base(text, selectAction)
        {
            this.name = name;
            this.isEmpty = isEmpty;
            this.icons = icons;
            this.iconsX = iconsX;
        }

        public override void Render(Drawer drawer, int x, int y)
        {
            drawer.DrawText(text, x, y, fontType: fontType);
            drawer.DrawText(name, x + NameOffsetX, y, fontType: fontType, color: isEmpty ? EmptyColor : null);
            for (int i = 0; i < icons.Count; i++)
            {
                int iconX = iconsX + i * IconSize;
                hudItemSprite.Render(drawer, iconX + (IconSize / 2), y + (IconSize / 2) - 1, icons[i].item.hudSpriteIndex, ZIndex.UIGlobal);
                if (!icons[i].willLoad)
                {
                    drawer.DrawRectWH(iconX, y - 1, IconSize, IconSize, true, UnloadableIconShade, 0, zIndex: ZIndex.UIGlobal);
                }
            }
        }
    }
}
