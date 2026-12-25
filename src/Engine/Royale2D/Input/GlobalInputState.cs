using System.Text.RegularExpressions;
using SFML.Graphics;
using SFML.Window;
using Shared;
using static SFML.Window.Keyboard;

namespace Royale2D
{
    public class GlobalInputState : IInputReader
    {
        private const float AxisButtonDeadZone = 50;
        protected HashSet<Key> keysHeld = new();
        protected HashSet<Key> keysPressed = new();

        // Per controller, so one controller's button can't fire another's binding for the same number (i.e. a remapper's virtual
        // controller alongside the real one)
        readonly record struct ControllerButton(uint controllerId, uint button);
        HashSet<ControllerButton> buttonsHeld = new();
        HashSet<ControllerButton> buttonsPressed = new();
        readonly List<(uint controllerId, ControllerBinding binding)> connectedControllerBindings = [];

        // The most recently pressed key/button re-fires as presses while held. Only repeatable controls and typed characters see these
        static readonly HashSet<string> repeatableControls = [Control.MenuUp, Control.MenuDown, Control.MenuLeft, Control.MenuRight];
        HeldRepeat<Key> keyRepeat = new();
        HeldRepeat<ControllerButton> buttonRepeat = new();

        // Hides this frame's presses (not holds) from simulation steps after the first when several steps run per rendered frame
        public bool suppressPressed;

        // While a text field (or key binding listener) captures input, every read returns false except the capturer's own reads through
        // captured. Capture is a lease the capturer renews each update, so a capturer torn down without ending it can't block input past a frame
        public bool isCapturingText { get; private set; }
        bool captureRenewed;
        // Whoever renewed last, so a capturer closing can't end a capture another one just started (i.e. a text menu opening the next)
        object? captureOwner;
        // Keys and buttons held when capture starts or ends read as up everywhere until released, so the press that opened or closed a
        // text field (i.e. Enter submitting chat) can't also act on whatever is underneath
        readonly HashSet<Key> keysIgnoredUntilReleased = new();
        readonly HashSet<ControllerButton> buttonsIgnoredUntilReleased = new();
        public readonly CapturedInput captured;

        public GlobalInputState()
        {
            captured = new CapturedInput(this);
        }

        // Call on every update the capturer is open, including the one it opens on
        public void CaptureText(object owner)
        {
            captureOwner = owner;
            captureRenewed = true;
            if (!isCapturingText) SetCapturing(true);
        }

        // Ends capture right away instead of waiting out the lease, so input the rest of this update isn't lost. Does nothing if
        // another capturer has taken over since
        public void StopCapturingText(object owner)
        {
            if (captureOwner != owner) return;
            captureOwner = null;
            captureRenewed = false;
            if (isCapturingText) SetCapturing(false);
        }

        void SetCapturing(bool capturing)
        {
            isCapturingText = capturing;
            keysIgnoredUntilReleased.UnionWith(keysHeld);
            buttonsIgnoredUntilReleased.UnionWith(buttonsHeld);
        }

        public bool IsHeld(string control)
        {
            return IsKeyboardControlHeld(control) || IsButtonControlHeld(control);
        }

        public bool IsPressed(string control)
        {
            return IsFreshPressed(control) || IsRepeatPressed(control);
        }

        // Ignores held repeats, for actions that shouldn't fire repeatedly while held (toggles, network requests)
        public bool IsFreshPressed(string control)
        {
            return IsKeyboardControlPressed(control) || IsButtonControlPressed(control);
        }

        // True when IsPressed is only true from a held repeat, not a fresh press
        public bool IsRepeatPressed(string control)
        {
            return repeatableControls.Contains(control) && (IsKeyboardControlRepeated(control) || IsButtonControlRepeated(control));
        }

        // Held directions must wait out the delay again, i.e. so one held in gameplay doesn't instantly race a newly opened menu's cursor
        public void RestartRepeatDelay()
        {
            keyRepeat.RestartDelay();
            buttonRepeat.RestartDelay();
        }

        public bool IsKeyHeld(Key key) => IsKeyHeld(key, gated: true);
        public bool IsKeyPressed(Key key) => IsKeyPressed(key, gated: true);

        // Hides a handled press from everything else this frame, i.e. so Enter submitting an in-game text menu doesn't also close the next menu
        public void ConsumeKeyPress(Key key) => keysPressed.Remove(key);

        public Key? GetFirstKeyPressed() => GetFirstKeyPressed(gated: true);

        bool CanSeeKey(Key key, bool gated) => !(gated && isCapturingText) && !keysIgnoredUntilReleased.Contains(key);
        bool CanSeeButton(ControllerButton button, bool gated) => !(gated && isCapturingText) && !buttonsIgnoredUntilReleased.Contains(button);

        bool IsKeyHeld(Key key, bool gated) => keysHeld.Contains(key) && CanSeeKey(key, gated);
        bool IsKeyPressed(Key key, bool gated) => !suppressPressed && keysPressed.Contains(key) && CanSeeKey(key, gated);
        bool IsKeyRepeated(Key key, bool gated) => !suppressPressed && keyRepeat.IsRepeating(key) && CanSeeKey(key, gated);
        bool IsKeyPressedOrRepeated(Key key, bool gated) => IsKeyPressed(key, gated) || IsKeyRepeated(key, gated);

        Key? GetFirstKeyPressed(bool gated)
        {
            if (suppressPressed) return null;
            foreach (Key key in keysPressed)
            {
                if (CanSeeKey(key, gated)) return key;
            }
            return null;
        }

        // Only presses from controllers with this name, so binding one controller can't pick up another's press
        uint? GetFirstButtonPressed(string controllerName, bool gated)
        {
            if (suppressPressed) return null;
            foreach (ControllerButton button in buttonsPressed)
            {
                if (!CanSeeButton(button, gated)) continue;
                foreach ((uint controllerId, ControllerBinding binding) in connectedControllerBindings)
                {
                    if (controllerId == button.controllerId && binding.controllerName == controllerName) return button.button;
                }
            }
            return null;
        }

        public void Update(RenderWindow window)
        {
            Joystick.Update();
            connectedControllerBindings.Clear();
            for (uint controllerId = 0; controllerId < Joystick.Count; controllerId++)
            {
                if (!Joystick.IsConnected(controllerId)) continue;

                connectedControllerBindings.Add((controllerId, Bindings.main.UpdateControllerBinding(Joystick.GetIdentification(controllerId).Name)));
            }

            keysPressed.Clear();
            buttonsPressed.Clear();

            // Before this frame's events, so only what was held through the lease's end is ignored, not presses that come after it
            if (isCapturingText && !captureRenewed)
            {
                SetCapturing(false);
                captureOwner = null;
            }
            captureRenewed = false;

            if (!Game.HasFocus())
            {
                keysHeld.Clear();
                buttonsHeld.Clear();
                keyRepeat.Clear();
                buttonRepeat.Clear();
                keysIgnoredUntilReleased.Clear();
                buttonsIgnoredUntilReleased.Clear();
            }

            // This actually reads the inputs from window event handlers and will set the hashsets after being called
            window.DispatchEvents();

            keyRepeat.Update();
            buttonRepeat.Update();
        }

        public void OnKeyPressed(Key code)
        {
            if (!Game.HasFocus()) return;

            if (!keysHeld.Contains(code))
            {
                // A fresh press means it was released, even if the release event was missed
                keysIgnoredUntilReleased.Remove(code);
                keysPressed.Add(code);
                keyRepeat.OnPressed(code);
            }

            keysHeld.Add(code);
        }

        public void OnKeyReleased(Key code)
        {
            keysHeld.Remove(code);
            keysIgnoredUntilReleased.Remove(code);
            keyRepeat.OnReleased(code);
        }

        public void OnButtonPressed(uint controllerId, uint buttonId)
        {
            if (!Game.HasFocus()) return;

            ControllerButton button = new(controllerId, buttonId);
            if (!buttonsHeld.Contains(button))
            {
                buttonsIgnoredUntilReleased.Remove(button);
                buttonsPressed.Add(button);
                buttonRepeat.OnPressed(button);
            }

            buttonsHeld.Add(button);
        }

        public void OnButtonReleased(uint controllerId, uint buttonId)
        {
            ControllerButton button = new(controllerId, buttonId);
            buttonsHeld.Remove(button);
            buttonsIgnoredUntilReleased.Remove(button);
            buttonRepeat.OnReleased(button);
        }

        public void OnAxisMoved(uint controllerId, Joystick.Axis axis, float position)
        {
            (uint negativeButton, uint positiveButton)? axisButtons = GetAxisButtons(axis);
            if (axisButtons == null) return;

            (uint negativeButton, uint positiveButton) = axisButtons.Value;
            SetButtonHeld(controllerId, negativeButton, position < -AxisButtonDeadZone);
            SetButtonHeld(controllerId, positiveButton, position > AxisButtonDeadZone);
        }

        private (uint negativeButton, uint positiveButton)? GetAxisButtons(Joystick.Axis axis)
        {
            return axis switch
            {
                Joystick.Axis.X => (100, 101),
                Joystick.Axis.Y => (102, 103),
                Joystick.Axis.Z => (104, 105),
                Joystick.Axis.R => (106, 107),
                Joystick.Axis.U => (108, 109),
                Joystick.Axis.V => (110, 111),
                Joystick.Axis.PovX => (112, 113),
                Joystick.Axis.PovY => (114, 115),
                _ => null
            };
        }

        private void SetButtonHeld(uint controllerId, uint button, bool held)
        {
            if (held)
            {
                OnButtonPressed(controllerId, button);
            }
            else
            {
                OnButtonReleased(controllerId, button);
            }
        }

        private bool IsKeyboardControlHeld(string control)
        {
            return Bindings.main.keyboardBinding.TryGetValue(control, out Key key) && IsKeyHeld(key);
        }

        private bool IsKeyboardControlPressed(string control)
        {
            return Bindings.main.keyboardBinding.TryGetValue(control, out Key key) && IsKeyPressed(key);
        }

        private bool IsKeyboardControlRepeated(string control)
        {
            return Bindings.main.keyboardBinding.TryGetValue(control, out Key key) && IsKeyRepeated(key, gated: true);
        }

        private bool IsButtonControlRepeated(string control)
        {
            if (suppressPressed) return false;
            foreach ((uint controllerId, ControllerBinding binding) in connectedControllerBindings)
            {
                if (binding.bindings.TryGetValue(control, out uint buttonId) && buttonRepeat.IsRepeating(new(controllerId, buttonId)) &&
                    CanSeeButton(new(controllerId, buttonId), gated: true))
                {
                    return true;
                }
            }

            return false;
        }

        private bool IsButtonControlHeld(string control)
        {
            return IsButtonControlActive(control, buttonsHeld, gated: true);
        }

        public bool IsButtonControlPressed(string control)
        {
            return IsButtonControlPressed(control, gated: true);
        }

        bool IsButtonControlPressed(string control, bool gated)
        {
            return !suppressPressed && IsButtonControlActive(control, buttonsPressed, gated);
        }

        private bool IsButtonControlActive(string control, HashSet<ControllerButton> activeButtons, bool gated)
        {
            foreach ((uint controllerId, ControllerBinding binding) in connectedControllerBindings)
            {
                if (binding.bindings.TryGetValue(control, out uint buttonId) && activeButtons.Contains(new(controllerId, buttonId)) &&
                    CanSeeButton(new(controllerId, buttonId), gated))
                {
                    return true;
                }
            }

            return false;
        }

        bool IsControlPressedUngated(string control)
        {
            if (Bindings.main.keyboardBinding.TryGetValue(control, out Key key))
            {
                if (IsKeyPressed(key, gated: false)) return true;
                if (repeatableControls.Contains(control) && IsKeyRepeated(key, gated: false)) return true;
            }
            return IsButtonControlPressed(control, gated: false);
        }

        char? GetKeyCharPressed()
        {
            foreach (var kvp in KeyMaps.KeyToChar)
            {
                if (IsKeyPressedOrRepeated(kvp.Key, gated: false))
                {
#if WINDOWS
                    if (WindowsNative.IsCapsLockOn())
                    {
                        if (KeyMaps.CapsLockMap.ContainsKey(kvp.Key)) return KeyMaps.CapsLockMap[kvp.Key];
                    }
#endif
                    // Raw rather than through the ignore set, since shift held from before capture started should still capitalize
                    if (keysHeld.Contains(Key.LShift) || keysHeld.Contains(Key.RShift))
                    {
                        if (KeyMaps.KeyToCharShift.ContainsKey(kvp.Key)) return KeyMaps.KeyToCharShift[kvp.Key];
                        else return null;
                    }
                    return KeyMaps.KeyToChar[kvp.Key];
                }
            }
            return null;
        }

        // The capturer's reads, which see past the capture gate but still skip keys and buttons ignored until released
        public class CapturedInput
        {
            readonly GlobalInputState input;

            public CapturedInput(GlobalInputState input)
            {
                this.input = input;
            }

            public char? GetKeyCharPressed() => input.GetKeyCharPressed();
            public bool IsKeyPressed(Key key) => input.IsKeyPressed(key, gated: false);
            public bool IsButtonControlPressed(string control) => input.IsButtonControlPressed(control, gated: false);
            // Keyboard and controller, with held repeats for repeatable controls
            public bool IsControlPressed(string control) => input.IsControlPressedUngated(control);
            public Key? GetFirstKeyPressed() => input.GetFirstKeyPressed(gated: false);
            public uint? GetFirstButtonPressed(string controllerName) => input.GetFirstButtonPressed(controllerName, gated: false);
        }


        // Matches whole control ids only, so an id that's a prefix of another (i.e. control_menu, control_menuleftbumper) can't replace part of it
        static readonly Regex controlIdRegex = new("control_[a-z0-9]+", RegexOptions.Compiled);
        static readonly HashSet<string> allControls = [.. Control.All];
        Dictionary<string, string> inputTextCache = [];

        public string GetInputText(string text)
        {
            if (inputTextCache.TryGetValue(text, out string? cachedInputText))
            {
                return cachedInputText;
            }

            string inputText = controlIdRegex.Replace(text, match =>
            {
                if (allControls.Contains(match.Value))
                {
                    return GetInputDisplayText(match.Value);
                }
                Logger.Log($"Unknown control id in UI text: {match.Value} (in \"{text}\")");
                return match.Value;
            });

            inputTextCache[text] = inputText;
            return inputText;
        }

        public void InvalidateInputTextCache()
        {
            inputTextCache.Clear();
        }

        private string GetInputDisplayText(string control)
        {
            if (Bindings.main.keyboardBinding.TryGetValue(control, out Key key))
            {
                return KeyMaps.GetKeyDisplayName(key);
            }

            return Control.GetControlDisplayName(control);
        }

        private bool IsControllerConnected()
        {
            for (uint controllerId = 0; controllerId < Joystick.Count; controllerId++)
            {
                if (Joystick.IsConnected(controllerId))
                {
                    return true;
                }
            }

            return false;
        }
    }
}
