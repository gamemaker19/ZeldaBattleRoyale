namespace Royale2D
{
    public struct SyncedInputReader : IInputReader
    {
        const int PressedBitOffset = 8;
        const int SpecialActionBitOffset = 16;
        // Bandwidth: the bits are sent as a varint (7 bits a byte), so a frame costs more the higher its highest set bit. Weigh that before
        // moving, adding or widening fields. See documentation/netcode/bandwidth.md
        // The special action field's low 6 bits are its id, and the 10 above them an argument, i.e. how many rupees to drop
        const int SpecialActionIdMask = 0x3f;
        const int SpecialActionArgOffset = 22;
        public const int MaxSpecialActionArg = 0x3ff;
        const int HeldBitsMask = 0xff;
        const int PressedBitsMask = 0xff << PressedBitOffset;
        const int SpecialActionBitsMask = 0xffff << SpecialActionBitOffset;
        // Swap arguments pack the two slots, one per 3 bits
        const int SwapSlotBits = 3;

        // 0 means no special action
        static readonly Dictionary<string, int> SpecialActionIds = CreateSpecialActionIds();
        static readonly int FirstDropItemId = SpecialActionIds[Control.DropItemControls[0]];

        static Dictionary<string, int> CreateSpecialActionIds()
        {
            if (Control.SyncedSpecialActionControls.Length > SpecialActionIdMask)
            {
                throw new Exception($"Too many special actions for their {SpecialActionIdMask} ids");
            }
            return Control.SyncedSpecialActionControls
                .Select((control, index) => (control, id: index + 1))
                .ToDictionary(pair => pair.control, pair => pair.id);
        }

        public FrameInput current;

        public SyncedInputReader(FrameInput current)
        {
            this.current = current;
        }

        // overrideArg is the override control's argument, if it's a special action that takes one
        public SyncedInputReader(IInputReader? inputReader, string? overrideControlToPress = null, int overrideArg = 0)
        {
            current = new FrameInput(GetInputBits(inputReader, overrideControlToPress, overrideArg));
        }

        public int GetSpecialActionArg()
        {
            return (current.bits >> SpecialActionArgOffset) & MaxSpecialActionArg;
        }

        public static int GetSwapItemsArg(int slotA, int slotB)
        {
            return (slotA << SwapSlotBits) | slotB;
        }

        public bool IsHeld(string inputName)
        {
            int bitIndex = GetHeldAndPressedControlBitIndex(inputName);
            return bitIndex >= 0 && (current.bits & (1 << bitIndex)) != 0;
        }

        public bool IsPressed(string inputName)
        {
            int bitIndex = GetHeldAndPressedControlBitIndex(inputName);
            if (bitIndex >= 0)
            {
                return (current.bits & (1 << (bitIndex + PressedBitOffset))) != 0;
            }

            int specialActionId = GetSpecialActionId(inputName);
            return specialActionId != 0 && GetCurrentSpecialActionId() == specialActionId;
        }

        // Item selects and swaps only, i.e. during the countdown
        public SyncedInputReader WithOnlyItemSelect()
        {
            int specialActionId = GetCurrentSpecialActionId();
            bool isItemSelect = specialActionId >= GetSpecialActionId(Control.ItemLeft) && specialActionId <= GetSpecialActionId(Control.SelectItem5);
            bool isItemSwap = IsPressed(Control.SwapItems);
            return new SyncedInputReader(new FrameInput(isItemSelect || isItemSwap ? current.bits & SpecialActionBitsMask : 0));
        }

        public bool TryGetPressedSwapItemSlots(out int slotA, out int slotB)
        {
            int arg = GetSpecialActionArg();
            slotA = arg >> SwapSlotBits;
            slotB = arg & ((1 << SwapSlotBits) - 1);
            return IsPressed(Control.SwapItems);
        }

        // Which slot to drop how many of
        public bool TryGetPressedDropItem(out int slot, out int quantity)
        {
            slot = GetCurrentSpecialActionId() - FirstDropItemId;
            quantity = GetSpecialActionArg();
            return slot >= 0 && slot < Control.DropItemControls.Length;
        }

        public static int GetHeldBits(int bits)
        {
            return bits & HeldBitsMask;
        }

        // Adds bits' presses to pendingBits. Only one special action fits, so the earliest pending one wins
        public static int AccumulatePresses(int pendingBits, int bits)
        {
            int merged = pendingBits | (bits & PressedBitsMask);
            if ((pendingBits & SpecialActionBitsMask) == 0)
            {
                merged |= bits & SpecialActionBitsMask;
            }
            return merged;
        }

        // Pending presses are also marked held so a press and release that both happened while buffered still reads as a tap
        public static int ApplyBufferedPresses(int bits, int pendingBits)
        {
            int pendingPressedBits = pendingBits & PressedBitsMask;
            int merged = bits | pendingPressedBits | (pendingPressedBits >> PressedBitOffset);
            if ((pendingBits & SpecialActionBitsMask) != 0)
            {
                merged = (merged & ~SpecialActionBitsMask) | (pendingBits & SpecialActionBitsMask);
            }
            return merged;
        }

        static int GetInputBits(IInputReader? inputReader, string? overrideControlToPress, int overrideArg)
        {
            int bits = 0;
            if (inputReader != null)
            {
                for (int i = 0; i < Control.SyncedHeldAndPressedControls.Length; i++)
                {
                    string control = Control.SyncedHeldAndPressedControls[i];
                    if (inputReader.IsHeld(control))
                    {
                        bits |= 1 << i;
                    }
                    if (inputReader.IsPressed(control))
                    {
                        bits |= 1 << (i + PressedBitOffset);
                    }
                }
            }

            if (overrideControlToPress != null)
            {
                int overrideBitIndex = GetHeldAndPressedControlBitIndex(overrideControlToPress);
                if (overrideBitIndex >= 0)
                {
                    bits |= 1 << (overrideBitIndex + PressedBitOffset);
                }
            }

            int specialActionId = GetPressedSpecialActionId(inputReader, overrideControlToPress);
            bits |= specialActionId << SpecialActionBitOffset;
            if (specialActionId != 0 && overrideControlToPress != null && specialActionId == GetSpecialActionId(overrideControlToPress))
            {
                bits |= Math.Clamp(overrideArg, 0, MaxSpecialActionArg) << SpecialActionArgOffset;
            }
            return bits;
        }

        static int GetPressedSpecialActionId(IInputReader? inputReader, string? overrideControlToPress)
        {
            // Swaps, drops and voice commands only come from the inventory menu (or a bot), never a binding, so nothing else can resend them
            int overrideId = overrideControlToPress != null ? GetSpecialActionId(overrideControlToPress) : 0;
            if (overrideId > Control.PressableSpecialActionControls.Length) return overrideId;

            foreach (string control in Control.PressableSpecialActionControls)
            {
                if (overrideControlToPress == control || inputReader?.IsPressed(control) == true)
                {
                    return GetSpecialActionId(control);
                }
            }
            return 0;
        }

        int GetCurrentSpecialActionId()
        {
            return (current.bits >> SpecialActionBitOffset) & SpecialActionIdMask;
        }

        static int GetHeldAndPressedControlBitIndex(string inputName)
        {
            switch (inputName)
            {
                case Control.Up: return 0;
                case Control.Down: return 1;
                case Control.Left: return 2;
                case Control.Right: return 3;
                case Control.Attack: return 4;
                case Control.Action: return 5;
                case Control.Item: return 6;
                case Control.Roll: return 7;
            }

            return -1;
        }

        static int GetSpecialActionId(string inputName)
        {
            return SpecialActionIds.GetValueOrDefault(inputName);
        }
    }
}
