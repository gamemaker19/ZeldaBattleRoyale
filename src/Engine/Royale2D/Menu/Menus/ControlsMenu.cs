using SFML.Window;

namespace Royale2D
{
    public class ControlsMenu : Menu
    {
        const string EmptyBindingFooter = "Cannot have empty bindings";
        static readonly int MaxVisibleControls = Control.RequiredBindableControls.Length;

        bool isListeningForInput;
        string controlListeningFor = "";
        Joystick.Identification? controller;
        ControllerBinding? controllerBinding;
        Dictionary<string, Keyboard.Key>? keyboardBindingClone;
        Dictionary<string, uint>? controllerBindingClone;

        // Null controller means keyboard
        public ControlsMenu(Menu prevMenu, Joystick.Identification? controller, bool inGame) : base(prevMenu, inGame, twoLineFooter: true)
        {
            this.controller = controller;
            title = "CONTROLS";
            string deviceName = controller?.Name ?? "keyboard";
            int maxDeviceNameLength = BitmapFont.isSmallTextSharp ? 40 : 20;
            if (deviceName.Length > maxDeviceNameLength)
            {
                deviceName = deviceName.Substring(0, maxDeviceNameLength) + "...";
            }
            // Raised from the default so every required control fits above the footer without scrolling
            startPos.y = 45;
            SetTopLine($"Device: {deviceName}", 12);
            SetDefaultFooter($"{Control.MenuSelectPrimary}: Bind, {Control.MenuSelectSecondary}: Unbind,\n{SaveDiscardFooter}");
            EnableSaveDiscard();
            if (controller != null)
            {
                foreach (ControllerBinding savedControllerBinding in Bindings.main.controllerBindings)
                {
                    if (savedControllerBinding.controllerName == controller.Value.Name)
                    {
                        controllerBinding = savedControllerBinding;
                        break;
                    }
                }

                controllerBindingClone = new Dictionary<string, uint>((controllerBinding ?? new ControllerBinding(controller.Value.Name)).bindings);
                foreach ((string control, bool isOptional) in GetBindableControls())
                {
                    menuOptions.Add(new ControlMenuOption(controllerBindingClone, control, isOptional, () => ListenForInput(control)));
                }
            }
            else
            {
                keyboardBindingClone = new Dictionary<string, Keyboard.Key>(Bindings.main.keyboardBinding);
                foreach ((string control, bool isOptional) in GetBindableControls())
                {
                    menuOptions.Add(new ControlMenuOption(keyboardBindingClone, control, isOptional, () => ListenForInput(control)));
                }
            }
            SetSmallMenuOptionsText();
            maxVisibleOptions = MaxVisibleControls;
        }

        const string KeyboardOption = "Keyboard";
        const string ControllerOption = "Controller";

        // The "Controls" option menus open this from, starting on whichever device was picked last
        public static MenuOption CreateTransitionMenuOption(Menu prevMenu, bool inGame)
        {
            MenuOption option = new TransitionMenuOption("Controls", (string device) => CreateForDevice(prevMenu, device, inGame)).AddOptions([KeyboardOption, ControllerOption]);
            option.selectedOptionIndex = Options.main.lastControlsIsController ? 1 : 0;
            return option;
        }

        static Menu CreateForDevice(Menu prevMenu, string device, bool inGame)
        {
            bool isController = device == ControllerOption;
            if (Options.main.lastControlsIsController != isController)
            {
                Options.main.lastControlsIsController = isController;
                Options.main.SaveToFile();
            }
            if (device == KeyboardOption)
            {
                return new ControlsMenu(prevMenu, null, inGame);
            }

            List<Joystick.Identification> joysticksFound = SelectControllerMenu.GetConnectedControllers();
            if (joysticksFound.Count == 1)
            {
                return new ControlsMenu(prevMenu, joysticksFound[0], inGame);
            }
            return new SelectControllerMenu(prevMenu, joysticksFound, inGame);
        }

        public override void Update()
        {
            if (controller != null && !IsControllerConnected(controller.Value.Name))
            {
                if (prevMenu != null)
                {
                    ChangeMenu(MessageMenu.CreateErrorMenu(
                        prevMenu,
                        "Controller disconnected.",
                        "The selected controller disconnected. Ensure it's plugged in."));
                }
                else
                {
                    ChangeMenu(null);
                }

                return;
            }

            if (isListeningForInput)
            {
                // Captured so nothing else (i.e. chat or debug hotkeys) reacts to the key being bound
                Game.input.CaptureText(this);
                if (controller == null)
                {
                    Keyboard.Key? key = Game.input.captured.GetFirstKeyPressed();
                    if (key != null && keyboardBindingClone != null)
                    {
                        BindControl(keyboardBindingClone, controlListeningFor, key.Value);
                        StopListening();
                        // Returning ensures we don't process the actual press, for example, Z should NOT take you back to previous menu if it was pressed to bind a key to Z
                        return;
                    }
                }
                else
                {
                    // Keyboard can't do this since Escape is a valid key to bind
                    if (Game.input.captured.IsKeyPressed(Keyboard.Key.Escape))
                    {
                        StopListening();
                        return;
                    }

                    uint? button = Game.input.captured.GetFirstButtonPressed(controller.Value.Name);
                    if (button != null && controllerBindingClone != null)
                    {
                        BindControl(controllerBindingClone, controlListeningFor, button.Value);
                        StopListening();
                        // Returning ensures we don't process the actual press, for example, Z should NOT take you back to previous menu if it was pressed to bind a key to Z
                        return;
                    }
                }

                // Nothing else responds while waiting, e.g. the other device's back/discard/directions
                return;
            }

            if (Game.input.IsPressed(Control.MenuBack) && prevMenu != null && HasRequiredEmptyBindings())
            {
                ShowTemporaryFooterError(EmptyBindingFooter);
                return;
            }

            // After the listening check above, so pressing this input while listening binds it instead of unbinding
            if (!isListeningForInput && Game.input.IsPressed(Control.MenuSelectSecondary))
            {
                UnbindControl();
            }

            base.Update();
        }

        void RefreshBindingText()
        {
            foreach (var menuOption in menuOptions)
            {
                if (menuOption is ControlMenuOption controlMenuOption)
                {
                    controlMenuOption.UpdateBindingText();
                }
            }
        }

        void ListenForInput(string control)
        {
            controlListeningFor = control;
            isListeningForInput = true;
            Game.input.CaptureText(this);
            string cancelHint = controller != null ? " (Esc: cancel)" : "";
            ShowFooter($"Press key for control{cancelHint}:\n{Control.GetControlDisplayName(control)}");
        }

        void StopListening()
        {
            isListeningForInput = false;
            controlListeningFor = "";
            RestoreFooter();
            Game.input.StopCapturingText(this);
        }

        protected override bool HasChanges()
        {
            if (keyboardBindingClone != null)
            {
                return AreBindingsDifferent(Bindings.main.keyboardBinding, keyboardBindingClone);
            }

            if (controller != null && controllerBindingClone != null)
            {
                Dictionary<string, uint> savedBindings = (controllerBinding ?? new ControllerBinding(controller.Value.Name)).bindings;
                return AreBindingsDifferent(savedBindings, controllerBindingClone);
            }

            return false;
        }

        public override void OnBack()
        {
            if (keyboardBindingClone != null)
            {
                if (AreBindingsDifferent(Bindings.main.keyboardBinding, keyboardBindingClone))
                {
                    Bindings.main.keyboardBinding = keyboardBindingClone;
                    Bindings.main.SaveToFile();
                    Game.input.InvalidateInputTextCache();
                }
            }
            else if (controllerBinding != null && controllerBindingClone != null)
            {
                if (AreBindingsDifferent(controllerBinding.bindings, controllerBindingClone))
                {
                    controllerBinding.bindings = controllerBindingClone;
                    Bindings.main.SaveToFile();
                    Game.input.InvalidateInputTextCache();
                }
            }
            else if (controller != null && controllerBindingClone != null)
            {
                ControllerBinding newControllerBinding = new ControllerBinding(controller.Value.Name);
                if (AreBindingsDifferent(newControllerBinding.bindings, controllerBindingClone))
                {
                    newControllerBinding.bindings = controllerBindingClone;
                    Bindings.main.controllerBindings.Add(newControllerBinding);
                    Bindings.main.SaveToFile();
                    Game.input.InvalidateInputTextCache();
                }
            }
        }

        // Binding an input takes it from any other shown control that isn't allowed to share it. Those controls swap to this
        // control's previous input when that doesn't break the uniqueness rules themselves, otherwise they're left unbound
        void BindControl<T>(Dictionary<string, T> bindings, string control, T input)
        {
            List<string> conflictingControls = GetConflictingControls(bindings, control, input);
            bool hadPrevInput = bindings.TryGetValue(control, out T? prevInput);
            bindings[control] = input;
            // Roll left on Action's old input would block the controls bumped below from swapping onto it
            if (control == Control.Action && hadPrevInput && bindings.TryGetValue(Control.Roll, out T? rollInput) && EqualityComparer<T>.Default.Equals(rollInput, prevInput))
            {
                bindings[Control.Roll] = input;
            }

            foreach (string conflictingControl in conflictingControls)
            {
                bindings.Remove(conflictingControl);
                if (hadPrevInput && GetConflictingControls(bindings, conflictingControl, prevInput!).Count == 0)
                {
                    bindings[conflictingControl] = prevInput!;
                }
            }

            cursorY = Math.Min(cursorY + 1, menuOptions.Count - 1);
            RefreshBindingText();
        }

        static List<string> GetConflictingControls<T>(Dictionary<string, T> bindings, string control, T input)
        {
            List<string> conflictingControls = [];
            foreach (var binding in bindings)
            {
                if (binding.Key != control &&
                    IsBindableControl(binding.Key) &&
                    !CanShareInput(control, binding.Key) &&
                    EqualityComparer<T>.Default.Equals(binding.Value, input))
                {
                    conflictingControls.Add(binding.Key);
                }
            }

            return conflictingControls;
        }

        // Uniqueness rules for shown controls (required and optional):
        // - Menu select primary/secondary/tertiary and menu back only need to be unique among themselves. They're only read
        //   in menus, so they can share an input with gameplay controls (i.e. X is both Action and Menu Select Primary), except
        //   the directions and item left/right, which menus also read since they're synced to the menu directions/bumpers on save
        // - Menu must be unique across every shown control, including the menu select group (weird transitionary control in-game),
        //   except Menu Start, since a controller's Start button naturally does both
        // - Roll and Action can share, since Roll defaults to Action's input
        // - Every other shown control must be unique among the rest (excluding the menu select group)
        static bool CanShareInput(string control, string otherControl)
        {
            if ((control == Control.Menu && otherControl == Control.MenuStart) || (control == Control.MenuStart && otherControl == Control.Menu)) return true;
            if (control == Control.Menu || otherControl == Control.Menu) return false;
            if ((control == Control.Roll && otherControl == Control.Action) || (control == Control.Action && otherControl == Control.Roll)) return true;
            if (IsMenuSelectControl(control) && IsSyncedToMenu(otherControl) || IsMenuSelectControl(otherControl) && IsSyncedToMenu(control)) return false;
            return IsMenuSelectControl(control) != IsMenuSelectControl(otherControl);
        }

        static bool IsSyncedToMenu(string control)
        {
            return control == Control.Up || control == Control.Down || control == Control.Left || control == Control.Right ||
                control == Control.ItemLeft || control == Control.ItemRight;
        }

        static bool IsMenuSelectControl(string control)
        {
            return control == Control.MenuSelectPrimary ||
                control == Control.MenuSelectSecondary ||
                control == Control.MenuSelectTertiary ||
                control == Control.MenuBack ||
                control == Control.MenuStart;
        }

        static bool IsBindableControl(string control)
        {
            return Control.RequiredBindableControls.Contains(control) || Control.OptionalBindableControls.Contains(control);
        }

        static IEnumerable<(string control, bool isOptional)> GetBindableControls()
        {
            foreach (string control in Control.RequiredBindableControls) yield return (control, false);
            foreach (string control in Control.OptionalBindableControls) yield return (control, true);
        }

        void UnbindControl()
        {
            if (menuOptions[cursorY] is ControlMenuOption controlMenuOption)
            {
                keyboardBindingClone?.Remove(controlMenuOption.control);
                controllerBindingClone?.Remove(controlMenuOption.control);
                controlMenuOption.UpdateBindingText();
            }
        }

        bool HasRequiredEmptyBindings()
        {
            foreach (var menuOption in menuOptions)
            {
                if (menuOption is ControlMenuOption controlMenuOption && controlMenuOption.IsRequiredAndEmpty())
                {
                    return true;
                }
            }

            return false;
        }

        bool IsControllerConnected(string controllerName)
        {
            return SelectControllerMenu.GetConnectedControllers()
                .Any(controller => controller.Name == controllerName);
        }

        static bool AreBindingsDifferent<T>(Dictionary<string, T> currentBindings, Dictionary<string, T> newBindings)
        {
            if (currentBindings.Count != newBindings.Count)
            {
                return true;
            }

            foreach (var binding in currentBindings)
            {
                if (!newBindings.TryGetValue(binding.Key, out T? newInput) ||
                    !EqualityComparer<T>.Default.Equals(binding.Value, newInput))
                {
                    return true;
                }
            }

            return false;
        }
    }

    public class ControlMenuOption : MenuOption
    {
        Dictionary<string, Keyboard.Key>? keyboardBindings;
        Dictionary<string, uint>? controllerBindings;
        public string control;
        public bool isOptional;
        public ControlMenuOption(Dictionary<string, Keyboard.Key> keyboardBindings, string control, bool isOptional, Action selectAction) : base("", selectAction)
        {
            this.keyboardBindings = keyboardBindings;
            this.control = control;
            this.isOptional = isOptional;
            UpdateBindingText();
        }

        public ControlMenuOption(Dictionary<string, uint> controllerBindings, string control, bool isOptional, Action selectAction) : base("", selectAction)
        {
            this.controllerBindings = controllerBindings;
            this.control = control;
            this.isOptional = isOptional;
            UpdateBindingText();
        }

        public void UpdateBindingText()
        {
            string displayControl = Control.GetControlDisplayName(control).ToUpperInvariant();
            if (isOptional) displayControl = "[OPT] " + displayControl;
            if (keyboardBindings != null)
                text = keyboardBindings.TryGetValue(control, out Keyboard.Key key) ? $"{displayControl}: {KeyMaps.GetKeyDisplayName(key)}" : $"{displayControl}: [empty]";
            if (controllerBindings != null)
                text = controllerBindings.TryGetValue(control, out uint button) ? $"{displayControl}: button {button}" : $"{displayControl}: [empty]";
        }

        public bool IsRequiredAndEmpty()
        {
            if (isOptional) return false;
            return keyboardBindings?.ContainsKey(control) == false ||
                controllerBindings?.ContainsKey(control) == false;
        }
    }
}
