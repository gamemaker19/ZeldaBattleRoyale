using System.Reflection;
using SFML.Window;
using Shared;

namespace Royale2D
{
    // A Point or float field of a PolishData object that PolishTweaker can adjust, i.e. new PolishTweakable(nameof(PolishData.someThing), nameof(SomeThingPolish.somePos)).
    // Floats are one-dimensional and only move vertically. It looks up the PolishData object on each access, so it survives a hot reload replacing it
    public class PolishTweakable
    {
        public string polishDataName;
        public string fieldName;
        // The field name with dashes between words (assumes camelCase), since the uppercase font runs them together
        public string displayName;
        FieldInfo? field;

        public PolishTweakable(string polishDataName, string fieldName)
        {
            this.polishDataName = polishDataName;
            this.fieldName = fieldName;
            displayName = string.Concat(fieldName.Select((c, i) => i > 0 && char.IsUpper(c) ? "-" + c : c.ToString()));
        }

        public void Nudge(float xDelta, float yDelta)
        {
            FieldInfo field = GetField();
            object data = PolishData.GetData(polishDataName);
            if (field.GetValue(data) is Point point)
            {
                field.SetValue(data, new Point(point.x + xDelta, point.y + yDelta));
            }
            else
            {
                field.SetValue(data, (float)field.GetValue(data)! + yDelta);
            }
        }

        public void AppendValue(System.Text.StringBuilder sb)
        {
            object value = GetField().GetValue(PolishData.GetData(polishDataName))!;
            if (value is Point point) sb.Append(point.x).Append(',').Append(point.y);
            else sb.Append((float)value);
        }

        // Resolved on first use since PolishData isn't loaded yet when ad-hoc debug scenarios set these up
        FieldInfo GetField()
        {
            field ??= PolishData.GetData(polishDataName).GetType().GetField(fieldName);
            if (field == null || (field.FieldType != typeof(Point) && field.FieldType != typeof(float)))
            {
                throw new ArgumentException($"{polishDataName}.{fieldName} isn't a Point or float field");
            }

            return field;
        }
    }

    // Debug-only tool to adjust PolishData values live with keys and save them back to their JSON. The values to adjust are set up in
    // AdHocDebugScenarios.cs. Ctrl+T toggles tweak mode; while on (num lock on), numpad 3/9 pick the next/previous value,
    // 8/2/4/6 move it up/down/left/right (Ctrl for 10x) and Ctrl+S saves
    public class PolishTweaker
    {
        public bool isActive { get; private set; }
        public List<PolishTweakable> tweakables = [];
        int selectedIndex;
        HashSet<string> unsavedPolishDataNames = [];
        System.Text.StringBuilder overlayTextSb = new();

        public void Update()
        {
            bool ctrlHeld = Game.input.IsKeyHeld(Keyboard.Key.LControl) || Game.input.IsKeyHeld(Keyboard.Key.RControl);
            if (ctrlHeld && Game.input.IsKeyPressed(Keyboard.Key.T))
            {
                SetActive(!isActive);
            }

            if (!isActive) return;

            if (ctrlHeld && Game.input.IsKeyPressed(Keyboard.Key.S))
            {
                SaveAll();
            }

            if (tweakables.Count == 0) return;

            if (Game.input.IsKeyPressed(Keyboard.Key.Numpad3)) selectedIndex = (selectedIndex + 1) % tweakables.Count;
            else if (Game.input.IsKeyPressed(Keyboard.Key.Numpad9)) selectedIndex = (selectedIndex - 1 + tweakables.Count) % tweakables.Count;

            // Not Shift, since Windows turns Shift+numpad (with num lock on) into arrow/navigation keys
            float step = ctrlHeld ? 10 : 1;
            if (Game.input.IsKeyPressed(Keyboard.Key.Numpad8)) NudgeSelected(0, -step);
            else if (Game.input.IsKeyPressed(Keyboard.Key.Numpad2)) NudgeSelected(0, step);
            else if (Game.input.IsKeyPressed(Keyboard.Key.Numpad4)) NudgeSelected(-step, 0);
            else if (Game.input.IsKeyPressed(Keyboard.Key.Numpad6)) NudgeSelected(step, 0);
        }

        public void SetActive(bool active)
        {
            isActive = active;
            if (!active)
            {
                Logger.Log("Tweak mode off");
                return;
            }

            Logger.Log(
                "Tweak mode on (Ctrl+T to turn off). Num lock must be on:\n" +
                "  Numpad 3/9: next/previous value\n" +
                "  Numpad 8/2/4/6: move up/down/left/right (hold Ctrl for 10x; 4/6 do nothing on one-dimensional values)\n" +
                "  Ctrl+S: save changed values to their JSON (R hot reload discards unsaved changes)");
        }

        void NudgeSelected(float xDelta, float yDelta)
        {
            PolishTweakable tweakable = tweakables[selectedIndex];
            tweakable.Nudge(xDelta, yDelta);
            unsavedPolishDataNames.Add(tweakable.polishDataName);
        }

        // Reloading replaces the tweaked values with what's on disk
        public void OnPolishDataReloaded()
        {
            unsavedPolishDataNames.Clear();
        }

        void SaveAll()
        {
#if DEBUG
            foreach (string polishDataName in unsavedPolishDataNames)
            {
                PolishData.Save(polishDataName);
            }
            unsavedPolishDataNames.Clear();
#endif
        }

        public void Render(Drawer drawer)
        {
            if (!isActive) return;

            overlayTextSb.Clear().Append("[TWEAK] ");
            if (tweakables.Count == 0)
            {
                overlayTextSb.Append("no tweakables set up in AdHocDebugScenarios.cs");
            }
            else
            {
                selectedIndex = Math.Min(selectedIndex, tweakables.Count - 1);
                PolishTweakable tweakable = tweakables[selectedIndex];
                overlayTextSb.Append(tweakable.displayName).Append("\n= ");
                tweakable.AppendValue(overlayTextSb);
                overlayTextSb.Append(" (").Append(selectedIndex + 1).Append('/').Append(tweakables.Count).Append(')');
                if (unsavedPolishDataNames.Count > 0) overlayTextSb.Append(" UNSAVED");
            }

            drawer.DrawText(overlayTextSb, 2, 2, fontType: FontType.Small);
        }
    }
}
