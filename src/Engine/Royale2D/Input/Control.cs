using System.Reflection;

namespace Royale2D
{
    public class Control
    {
        // Synced
        public const string Up = "control_up";
        public const string Down = "control_down";
        public const string Left = "control_left";
        public const string Right = "control_right";
        public const string Attack = "control_attack";
        public const string Action = "control_action";
        public const string Item = "control_item";
        public const string Toss = "control_toss";
        public const string ItemLeft = "control_itemleft";
        public const string ItemRight = "control_itemright";

        public const string SelectItem1 = "control_selectitem1";
        public const string SelectItem2 = "control_selectitem2";
        public const string SelectItem3 = "control_selectitem3";
        public const string SelectItem4 = "control_selectitem4";
        public const string SelectItem5 = "control_selectitem5";
        public const string BotTakeover = "control_bottakeover";
        public const string Emote = "control_emote";
        public const string TossHalfItem = "control_tosshalfitem";
        public const string TossAllArrows = "control_tossallarrows";
        public const string TossHalfArrows = "control_tosshalfarrows";
        public const string TossAllRupees = "control_tossallrupees";
        public const string TossHalfRupees = "control_tosshalfrupees";
        public const string TossPassiveItem = "control_tosspassiveitem";
        public const string Roll = "control_roll";

        // Bandwidth: inputs are sent as varints, so held bits 0-6 fit a 1 byte frame and bit 7 makes it 2. Keep the least often held
        // control last, and weigh moving a control between here and the special actions. See documentation/netcode/bandwidth.md
        public static readonly string[] SyncedHeldAndPressedControls =
        [
            Up,
            Down,
            Left,
            Right,
            Attack,
            Action,
            Item,
            Roll,
        ];

        // Special actions. These have the following assumptions for more efficient FrameInput byte size:
        // Only one can be pressed at a time, and they are only ever detected as pressed, not held

        // Only sent by the inventory menu, never read from a binding (so not consts, which Control.All lists). Their argument
        // (see SyncedInputReader) says which slots to swap or how many to drop. Drops have one per slot, passive slot included
        public static readonly string SwapItems = "control_swapitems";
        public static readonly string[] DropItemControls = Enumerable.Range(0, Inventory.PassiveSlotIndex + 1).Select(slot => $"control_dropitem{slot}").ToArray();
        public static readonly string DropRupees = "control_droprupees";
        public static readonly string DropArrows = "control_droparrows";
        // Sent by the voice command menu, with the VoiceCommandType as its argument
        public static readonly string VoiceCommand = "control_voicecommand";
        static readonly string[] MenuOnlySpecialActionControls = [SwapItems, .. DropItemControls, DropRupees, DropArrows, VoiceCommand];

        // Special actions read from the local input's bindings. The menu only ones come after them in SyncedSpecialActionControls
        public static readonly string[] PressableSpecialActionControls =
        [
            ItemLeft,
            ItemRight,
            SelectItem1,
            SelectItem2,
            SelectItem3,
            SelectItem4,
            SelectItem5,
            BotTakeover,
            Emote,
            TossHalfItem,
            TossAllArrows,
            TossHalfArrows,
            TossAllRupees,
            TossHalfRupees,
            TossPassiveItem,
            // Never needs holding, so it gave its held and pressed bits to Roll
            Toss,
        ];

        // Each one's synced id is its index + 1, so new ones go at the end
        public static readonly string[] SyncedSpecialActionControls = [.. PressableSpecialActionControls, .. MenuOnlySpecialActionControls];

        // Not synced, in-match only
        public const string Map = "control_map";
        public const string BigMap = "control_bigmap";
        public const string Menu = "control_menu";
        public const string ChatTeam = "control_chatteam";
        public const string ChatAll = "control_chatall";
        public const string VoiceNeeds = "control_voiceneeds";
        public const string VoiceMovement = "control_voicemovement";
        public const string VoiceCombat = "control_voicecombat";
        public const string ItemHelp = "control_itemhelp";

        // Not synced, everywhere (in and out of match)
        public const string MenuUp = "control_menuup";
        public const string MenuDown = "control_menudown";
        public const string MenuLeft = "control_menuleft";
        public const string MenuRight = "control_menuright";
        public const string MenuLeftBumper = "control_menuleftbumper";
        public const string MenuRightBumper = "control_menurightbumper";
        public const string MenuSelectPrimary = "control_menuselectprimary";
        public const string MenuSelectSecondary = "control_menuselectsecondary";
        public const string MenuSelectTertiary = "control_menuselecttertiary";
        public const string MenuBack = "control_menuback";
        public const string MenuStart = "control_menustart";
        public const string Screenshot = "control_screenshot";

        // Controls shown in the controls menu, in display order. Required ones must be bound; optional ones may be left empty
        public static readonly string[] RequiredBindableControls =
        [
            Up,
            Down,
            Left,
            Right,
            Action,
            Roll,
            Attack,
            Item,
            ItemLeft,
            ItemRight,
            Map,
            Menu,
            MenuSelectPrimary,
            MenuSelectSecondary,
            MenuSelectTertiary,
            MenuBack,
            MenuStart,
        ];

        public static readonly string[] OptionalBindableControls =
        [
            Toss,
            BigMap,
            Emote,
            ItemHelp,
            ChatTeam,
            ChatAll,
            VoiceMovement,
            VoiceNeeds,
            VoiceCombat,
            SelectItem1,
            SelectItem2,
            SelectItem3,
            SelectItem4,
            SelectItem5,
            TossHalfItem,
            TossPassiveItem,
            TossAllArrows,
            TossHalfArrows,
            TossAllRupees,
            TossHalfRupees,
            BotTakeover,
            Screenshot,
        ];

        public static readonly string[] All = typeof(Control)
            .GetFields(BindingFlags.Public | BindingFlags.Static)
            .Where(field => field.IsLiteral && field.FieldType == typeof(string))
            .Select(field => (string)field.GetRawConstantValue()!)
            .ToArray();

        public static string FromDirection(Direction dir)
        {
            return dir switch
            {
                Direction.Left => Left,
                Direction.Right => Right,
                Direction.Up => Up,
                _ => Down,
            };
        }

        public static string GetSelectItemControl(int itemIndex)
        {
            switch (itemIndex)
            {
                case 0: return SelectItem1;
                case 1: return SelectItem2;
                case 2: return SelectItem3;
                case 3: return SelectItem4;
                case 4: return SelectItem5;
                default: throw new ArgumentOutOfRangeException(nameof(itemIndex));
            }
        }

        public static string GetControlDisplayName(string control)
        {
            switch (control)
            {
                case Up: return "up";
                case Down: return "down";
                case Left: return "left";
                case Right: return "right";
                case Attack: return "sword";
                case Action: return "action";
                case Roll: return "roll";
                case Item: return "item";
                case Toss: return "toss";
                case ItemLeft: return "item left";
                case ItemRight: return "item right";
                case SelectItem1: return "select item 1";
                case SelectItem2: return "select item 2";
                case SelectItem3: return "select item 3";
                case SelectItem4: return "select item 4";
                case SelectItem5: return "select item 5";
                case BotTakeover: return "bot takeover";
                case Emote: return "emote";
                case TossHalfItem: return "toss half item";
                case TossAllArrows: return "toss all arrows";
                case TossHalfArrows: return "toss half arrows";
                case TossAllRupees: return "toss all rupees";
                case TossHalfRupees: return "toss half rupees";
                case TossPassiveItem: return "toss extra slot item";
                case Map: return "map";
                case BigMap: return "big map";
                case Menu: return "menu";
                case ChatTeam: return "chat team";
                case ChatAll: return "chat all";
                case VoiceNeeds: return "voice needs";
                case VoiceMovement: return "voice movement";
                case VoiceCombat: return "voice combat";
                case ItemHelp: return "item help";
                case MenuUp: return "menu up";
                case MenuDown: return "menu down";
                case MenuLeft: return "menu left";
                case MenuRight: return "menu right";
                case MenuLeftBumper: return "menu left bumper";
                case MenuRightBumper: return "menu right bumper";
                case MenuSelectPrimary: return "menu select primary";
                case MenuSelectSecondary: return "menu select secondary";
                case MenuSelectTertiary: return "menu select tertiary";
                case MenuBack: return "menu back";
                case MenuStart: return "menu start";
                case Screenshot: return "screenshot";
                default: return control;
            }
        }
    }
}
