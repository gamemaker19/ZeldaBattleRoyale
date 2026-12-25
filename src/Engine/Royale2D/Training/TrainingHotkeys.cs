using SFML.Window;
using Shared;

namespace Royale2D
{
    // Keyboard hotkeys that work in training, release builds included, and in debug builds in any match with debug world hotkeys on.
    // A key the player has bound to a control is skipped, so it only does that control. To move a debug only hotkey here, add it to
    // mainCharHotkeys and remove its branch from Debug.Update
    public class TrainingHotkeys
    {
        readonly World world;
        readonly List<(Keyboard.Key key, Action<Character> onPress)> mainCharHotkeys;

        // PageUp / PageDown cycle the main character's inventory forward / back through these
        static readonly List<List<ItemType?>> itemSets =
        [
            [ItemType.sword1, ItemType.sword2, ItemType.sword3, ItemType.sword4, ItemType.hammer],
            [ItemType.boomerang, ItemType.magicBoomerang, ItemType.hookshot, ItemType.bow, ItemType.silverBow],
            [ItemType.firerod, ItemType.icerod, ItemType.lamp, ItemType.powder, ItemType.hammer],
            [ItemType.caneOfSomaria, ItemType.caneOfBryana, ItemType.cape, ItemType.magicMirror, ItemType.compass],
            [ItemType.sword1, ItemType.bombos, ItemType.ether, ItemType.quake, ItemType.redPendant],
            [ItemType.net, ItemType.bottledBee, ItemType.bottledFairy, ItemType.emptyBottle, ItemType.emptyBottle],
            [ItemType.redPotion, ItemType.bluePotion, ItemType.greenPotion, ItemType.emptyBottle, ItemType.heartPiece],
            [ItemType.shovel, ItemType.pegasusBoots, ItemType.titansMitt, ItemType.flippers, ItemType.moonPearl],
            [ItemType.blueMail, ItemType.redMail, ItemType.shield1, ItemType.shield2, ItemType.shield3],
            [ItemType.bombs, ItemType.superBomb, ItemType.powerGlove, ItemType.greenPendant, ItemType.bluePendant],
        ];
        int itemSetIndex = -1;

        public TrainingHotkeys(World world)
        {
            this.world = world;
            mainCharHotkeys =
            [
                (Keyboard.Key.PageUp, character => CycleItemSet(character, 1)),
                (Keyboard.Key.PageDown, character => CycleItemSet(character, -1)),
            ];
        }

        bool IsActive() => world.training != null || Debug.main?.debugWorldHotkeys == true;

        static bool IsBound(Keyboard.Key key) => Bindings.main.keyboardBinding.ContainsValue(key);
        static bool IsPressed(Keyboard.Key key) => !IsBound(key) && Game.input.IsKeyPressed(key);
        static bool IsHeld(Keyboard.Key key) => !IsBound(key) && Game.input.IsKeyHeld(key);

        // Only called with no menu or chat open
        public void Update()
        {
            // Its keys overlap with these
            if (!IsActive() || Debug.main?.musicLoopAdjustMode == true) return;
            if (world.mainCharacter is not Character character) return;

            foreach ((Keyboard.Key key, Action<Character> onPress) in mainCharHotkeys)
            {
                if (IsPressed(key))
                {
                    onPress(character);
                    return;
                }
            }
        }

        void CycleItemSet(Character character, int dir)
        {
            itemSetIndex = ((itemSetIndex + dir) % itemSets.Count + itemSets.Count) % itemSets.Count;
            List<ItemType?> itemSet = itemSets[itemSetIndex];

            // Indexer reassignment only, see the threading note on Inventory.items
            for (int i = 0; i < character.inventory.items.Count; i++)
            {
                ItemType? itemType = i < itemSet.Count ? itemSet[i] : null;
                character.inventory.items[i] = itemType == null ? null : TrainingMode.CreateFullInventoryItem(itemType.Value);
            }
            character.inventory.selectedItemIndex = 0;
            world.hud.SetAlert1($"Item set {itemSetIndex + 1}/{itemSets.Count}", 120);
        }

        // While bots have no AI, the numpad (num lock on) drives the first bot: 8/5/4/6 walk, 1 sword, 2 action, 3 use item, 0 drop item,
        // 7/9 cycle item left/right. PolishTweaker's tweak mode takes over the numpad while it's on
        public void AddNumpadBotInputs(Character bot, List<string> heldInputs, List<string> pressedInputs)
        {
            if (!IsActive() || Debug.main?.polishTweaker.isActive == true || bot != GetFirstLivingBot()) return;

            if (IsHeld(Keyboard.Key.Numpad8)) heldInputs.Add(Control.Up);
            if (IsHeld(Keyboard.Key.Numpad5)) heldInputs.Add(Control.Down);
            if (IsHeld(Keyboard.Key.Numpad4)) heldInputs.Add(Control.Left);
            if (IsHeld(Keyboard.Key.Numpad6)) heldInputs.Add(Control.Right);

            AddNumpadBotButton(Keyboard.Key.Numpad1, Control.Attack, heldInputs, pressedInputs);
            AddNumpadBotButton(Keyboard.Key.Numpad2, Control.Action, heldInputs, pressedInputs);
            AddNumpadBotButton(Keyboard.Key.Numpad2, Control.Roll, heldInputs, pressedInputs);
            AddNumpadBotButton(Keyboard.Key.Numpad3, Control.Item, heldInputs, pressedInputs);
            AddNumpadBotButton(Keyboard.Key.Numpad0, Control.Toss, heldInputs, pressedInputs);
            if (IsPressed(Keyboard.Key.Numpad7)) pressedInputs.Add(Control.ItemLeft);
            if (IsPressed(Keyboard.Key.Numpad9)) pressedInputs.Add(Control.ItemRight);
        }

        // Held too, not just pressed, so hold-based behavior like dash charging and spin attack charging works
        static void AddNumpadBotButton(Keyboard.Key key, string control, List<string> heldInputs, List<string> pressedInputs)
        {
            if (IsHeld(key)) heldInputs.Add(control);
            if (IsPressed(key)) pressedInputs.Add(control);
        }

        Character? GetFirstLivingBot()
        {
            foreach (Character character in world.characters)
            {
                if (character.player.isBot && character.IsAlive() && !character.isDestroyed)
                {
                    return character;
                }
            }
            return null;
        }
    }
}
