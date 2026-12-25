namespace Royale2D
{
    // For things like volume control
    public class SliderMenuOption : MenuOption
    {
        int sliderValue;
        int minSliderValue;
        int maxSliderValue;
        Action<int>? setSliderValue;
        // Values the slider skips over, i.e. a player count of 1
        Func<int, bool>? isValueAllowed;
        // Text shown instead of the number for some values, i.e. "No bots" for 0. Null shows the number
        Func<int, string?>? getValueLabel;
        // Wraps past either end on a fresh press. Held repeats stop at the ends, like Menu.WrapIndex
        bool wrap;

        public SliderMenuOption(string text, int defaultSliderValue, int minSliderValue, int maxSliderValue, Action<int>? setSliderValue = null, Action? selectAction = null,
            Func<int, bool>? isValueAllowed = null, Func<int, string?>? getValueLabel = null, bool wrap = false) : base(text)
        {
            this.wrap = wrap;
            this.minSliderValue = minSliderValue;
            this.maxSliderValue = maxSliderValue;
            this.isValueAllowed = isValueAllowed;
            this.getValueLabel = getValueLabel;
            sliderValue = Math.Clamp(defaultSliderValue, minSliderValue, maxSliderValue);
            if (!IsAllowed(sliderValue))
            {
                sliderValue = FindAllowedValue(sliderValue, 1) ?? FindAllowedValue(sliderValue, -1) ?? sliderValue;
            }
            this.setSliderValue = setSliderValue;
            this.selectAction = selectAction ?? this.selectAction;
            setSliderValue?.Invoke(sliderValue);
        }

        bool IsAllowed(int value) => isValueAllowed?.Invoke(value) ?? true;

        // The nearest allowed value past from in the given direction, if any
        int? FindAllowedValue(int from, int direction)
        {
            for (int value = from + direction; value >= minSliderValue && value <= maxSliderValue; value += direction)
            {
                if (IsAllowed(value)) return value;
            }
            return null;
        }

        public override void Update()
        {
            base.Update();

            int direction = Game.input.IsPressed(Control.MenuLeft) ? -1 : Game.input.IsPressed(Control.MenuRight) ? 1 : 0;
            if (direction == 0) return;

            int? newValue = FindAllowedValue(sliderValue, direction);
            if (newValue == null && wrap && !Game.input.IsRepeatPressed(direction < 0 ? Control.MenuLeft : Control.MenuRight))
            {
                newValue = FindAllowedValue(direction < 0 ? maxSliderValue + 1 : minSliderValue - 1, direction);
            }
            if (newValue is int value && value != sliderValue)
            {
                sliderValue = value;
                setSliderValue?.Invoke(sliderValue);
            }
        }

        System.Text.StringBuilder sliderTextSb = new();
        public override void Render(Drawer drawer, int x, int y)
        {
            if (getValueLabel?.Invoke(sliderValue) is string label)
            {
                sliderTextSb.Format(text, label);
            }
            else
            {
                sliderTextSb.Format(text, sliderValue);
            }
            drawer.DrawText(sliderTextSb, x, y, fontType: fontType, color: textColor);
        }
    }
}
