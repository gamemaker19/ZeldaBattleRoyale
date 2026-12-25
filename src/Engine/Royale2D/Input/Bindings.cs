using Shared;
using SFML.Window;
using static SFML.Window.Keyboard;

namespace Royale2D
{
    public class Bindings
    {
        static FilePath filePath => PathConstants.gameOutputFolderPath.AppendFile("controls.txt");

        public Dictionary<string, Key> keyboardBinding;
        public List<ControllerBinding> controllerBindings = new();

        public Bindings()
        {
            keyboardBinding = GetDefaultKeyboardBinding();
        }

        public Dictionary<string, Key> GetDefaultKeyboardBinding() => new()
        {
            { Control.Action, Key.X },
            { Control.Roll, Key.X },
            { Control.Attack, Key.C },
            { Control.Item, Key.Z },
            { Control.ItemLeft, Key.A },
            { Control.ItemRight, Key.S },
            { Control.Toss, Key.D },
            { Control.Map, Key.Tab },
            { Control.Menu, Key.Escape },
            { Control.ChatTeam, Key.T },
            { Control.ChatAll, Key.Y },
            { Control.VoiceMovement, Key.Q },
            { Control.VoiceNeeds, Key.W },
            { Control.VoiceCombat, Key.E },
            { Control.Up, Key.Up },
            { Control.Down, Key.Down },
            { Control.Left, Key.Left },
            { Control.Right, Key.Right },
            { Control.MenuUp, Key.Up },
            { Control.MenuDown, Key.Down },
            { Control.MenuLeft, Key.Left },
            { Control.MenuRight, Key.Right },
            { Control.MenuLeftBumper, Key.A },
            { Control.MenuRightBumper, Key.S },
            { Control.MenuSelectPrimary, Key.X },
            { Control.MenuSelectSecondary, Key.C },
            { Control.MenuSelectTertiary, Key.D },
            { Control.MenuBack, Key.Z },
            { Control.MenuStart, Key.Enter },
            { Control.SelectItem1, Key.Num1 },
            { Control.SelectItem2, Key.Num2 },
            { Control.SelectItem3, Key.Num3 },
            { Control.SelectItem4, Key.Num4 },
            { Control.SelectItem5, Key.Num5 },
            { Control.TossPassiveItem, Key.Num6 },
            { Control.TossHalfItem, Key.F },
            { Control.TossAllArrows, Key.Num7 },
            { Control.TossHalfArrows, Key.Num8 },
            { Control.TossAllRupees, Key.Num9 },
            { Control.TossHalfRupees, Key.Num0 },
            { Control.BigMap, Key.M },
            { Control.ItemHelp, Key.H },
            { Control.Emote, Key.G },
            { Control.BotTakeover, Key.F10 },
            { Control.Screenshot, Key.F12 },
        };

        static Bindings? _main;
        public static Bindings main
        {
            get
            {
                if (_main == null)
                {
                    string text;
                    try
                    {
                        text = filePath.Exists() ? File.ReadAllText(filePath.fullPath) : "";
                    }
                    catch (Exception ex)
                    {
                        // Falling back to the defaults would overwrite the player's file on the next save
                        throw new FatalMessageException($"Your controls file '{filePath.fullPath}' couldn't be read. Make sure no other program is using it and launch the game again.", ex);
                    }
                    if (string.IsNullOrEmpty(text))
                    {
                        _main = new Bindings();
                    }
                    else
                    {
                        try
                        {
                            _main = JsonHelpers.DeserializeJson<Bindings?>(text) ?? throw new Exception("controls.txt is null");
                        }
                        catch (Exception ex)
                        {
                            throw new FatalMessageException($"Your controls file '{filePath.fullPath}' is corrupted, or no longer works with this version. Please delete it and launch the game again.", ex);
                        }
                    }

                    _main.Validate();
                }

                return _main;
            }
        }

        public void SaveToFile()
        {
            SyncMenuDirectionalBindings();
            try
            {
                JsonHelpers.SerializeToJsonFile(filePath, _main);
            }
            catch (Exception ex)
            {
                Logger.LogRelease("Failed to save controls: " + ex.Message);
            }
        }

        public void Validate()
        {
            // Required controls added after the file was saved get their defaults, and removed ones are dropped
            AddMissingRequiredBindings(keyboardBinding, GetDefaultKeyboardBinding());
            RemoveUnknownBindings(keyboardBinding);
            for (int i = 0; i < controllerBindings.Count; i++)
            {
                AddMissingRequiredBindings(controllerBindings[i].bindings, new ControllerBinding(controllerBindings[i].controllerName).bindings);
                RemoveUnknownBindings(controllerBindings[i].bindings);
            }
            SyncMenuDirectionalBindings();
        }

        static void RemoveUnknownBindings<T>(Dictionary<string, T> bindings)
        {
            foreach (string control in bindings.Keys.ToList())
            {
                if (!Control.All.Contains(control)) bindings.Remove(control);
            }
        }

        static void AddMissingRequiredBindings<T>(Dictionary<string, T> bindings, Dictionary<string, T> defaultBindings)
        {
            foreach (string control in Control.RequiredBindableControls)
            {
                // Roll defaults to whatever Action is, so a rebound Action keeps rolling
                if (control == Control.Roll && !bindings.ContainsKey(control) && bindings.TryGetValue(Control.Action, out T? actionInput))
                {
                    bindings[control] = actionInput;
                }
                else if (!bindings.ContainsKey(control) && defaultBindings.TryGetValue(control, out T? input))
                {
                    bindings[control] = input;
                }
            }
        }

        void SyncMenuDirectionalBindings()
        {
            SyncMenuDirectionalBindings(keyboardBinding);
            for (int i = 0; i < controllerBindings.Count; i++)
            {
                SyncMenuDirectionalBindings(controllerBindings[i].bindings);
            }
        }

        static void SyncMenuDirectionalBindings<T>(Dictionary<string, T> bindings)
        {
            SyncMenuDirectionalBinding(bindings, Control.Up, Control.MenuUp);
            SyncMenuDirectionalBinding(bindings, Control.Down, Control.MenuDown);
            SyncMenuDirectionalBinding(bindings, Control.Left, Control.MenuLeft);
            SyncMenuDirectionalBinding(bindings, Control.Right, Control.MenuRight);
            SyncMenuDirectionalBinding(bindings, Control.ItemLeft, Control.MenuLeftBumper);
            SyncMenuDirectionalBinding(bindings, Control.ItemRight, Control.MenuRightBumper);
        }

        static void SyncMenuDirectionalBinding<T>(Dictionary<string, T> bindings, string sourceControl, string menuControl)
        {
            if (bindings.TryGetValue(sourceControl, out T? input))
            {
                bindings[menuControl] = input;
            }
            else
            {
                bindings.Remove(menuControl);
            }
        }

        public ControllerBinding UpdateControllerBinding(string controllerName)
        {
            foreach (ControllerBinding controllerBinding in controllerBindings)
            {
                if (controllerBinding.controllerName == controllerName)
                {
                    return controllerBinding;
                }
            }

            ControllerBinding dummyBinding = new ControllerBinding(controllerName);
            controllerBindings.Add(dummyBinding);
            return dummyBinding;
        }
    }

    public class ControllerBinding
    {
        public string controllerName;
        public Dictionary<string, uint> bindings;

        public ControllerBinding(string controllerName)
        {
            this.controllerName = controllerName;
            bindings = new()
            {
                { Control.Action, 1 },
                { Control.Roll, 1 },
                { Control.Attack, 0 },
                { Control.Item, 2 },
                { Control.Toss, 3 },
                { Control.ItemLeft, 4 },
                { Control.ItemRight, 5 },
                { Control.Map, 6 },
                // Right stick click
                { Control.BigMap, 9 },
                { Control.Menu, 7 },
                { Control.Up, 102 },
                { Control.Down, 103 },
                { Control.Left, 100 },
                { Control.Right, 101 },
                { Control.MenuUp, 102 },
                { Control.MenuDown, 103 },
                { Control.MenuLeft, 100 },
                { Control.MenuRight, 101 },
                { Control.MenuLeftBumper, 4 },
                { Control.MenuRightBumper, 5 },
                { Control.MenuSelectPrimary, 0 },
                { Control.MenuSelectSecondary, 2 },
                { Control.MenuSelectTertiary, 3 },
                { Control.MenuBack, 1 },
                { Control.MenuStart, 7 },
            };
        }
    }
}
