namespace Royale2D
{
    // For the "Item Hotkeys: Select + Use" option: an item hotkey (1-5) also reads as the item key, held or pressed. The hotkey's select
    // is applied before the item key is read each frame (Character.Update), so the newly selected item is the one used. Only changes
    // what the local player's input sends, so it needs nothing from the netcode
    public class ItemHotkeyUseInputReader : IInputReader
    {
        readonly IInputReader inner;

        public ItemHotkeyUseInputReader(IInputReader inner)
        {
            this.inner = inner;
        }

        public bool IsHeld(string inputName)
        {
            if (inner.IsHeld(inputName)) return true;
            if (inputName != Control.Item) return false;
            for (int i = 0; i < Inventory.ActiveSlotCount; i++)
            {
                if (inner.IsHeld(Control.GetSelectItemControl(i))) return true;
            }
            return false;
        }

        public bool IsPressed(string inputName)
        {
            if (inner.IsPressed(inputName)) return true;
            if (inputName != Control.Item) return false;
            for (int i = 0; i < Inventory.ActiveSlotCount; i++)
            {
                if (inner.IsPressed(Control.GetSelectItemControl(i))) return true;
            }
            return false;
        }
    }
}
