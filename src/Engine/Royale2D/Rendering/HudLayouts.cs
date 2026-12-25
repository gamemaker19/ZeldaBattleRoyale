using Shared;

namespace Royale2D
{
    // id is the file name without its extension
    public record HudLayout(string id, string name, Gui gui);

    // The HUD Layout option's choices: one xml each in assets/gui/huds and custom_assets/gui/huds
    public static class HudLayouts
    {
        public const string DefaultId = "classic";
        const int MaxNameLength = 20;

        public static List<HudLayout> all { get; private set; } = [];
        static readonly List<string> errors = [];

        // The default if the chosen layout is missing
        public static int currentIndex => Math.Max(0, all.FindIndex(static layout => layout.id == Options.main.hudLayout));
        // Null only before assets load
        public static HudLayout? current => all.Count == 0 ? null : all[currentIndex];

        // Keyed by id. A custom layout replaces the built-in one with its id, unless it's broken
        public static void Load(Dictionary<string, FilePath> builtInFiles, Dictionary<string, FilePath> customFiles)
        {
            errors.Clear();
            Gui reference = Gui.FromFile(builtInFiles[DefaultId].fullPath);
            List<HudLayout> layouts = [];

            foreach (string id in builtInFiles.Keys.OrderBy(id => id != DefaultId).ThenBy(id => id, StringComparer.Ordinal))
            {
                HudLayout? layout = customFiles.TryGetValue(id, out FilePath? customFile) ? TryLoad(id, customFile, reference) : null;
                layout ??= TryLoad(id, builtInFiles[id], reference);
                if (layout != null) layouts.Add(layout);
            }
            foreach (string id in customFiles.Keys.Where(id => !builtInFiles.ContainsKey(id)).OrderBy(id => id, StringComparer.Ordinal))
            {
                if (TryLoad(id, customFiles[id], reference) is HudLayout layout) layouts.Add(layout);
            }
            all = layouts;
        }

        static HudLayout? TryLoad(string id, FilePath filePath, Gui reference)
        {
            try
            {
                Gui gui = Gui.FromFile(filePath.fullPath);
                CheckHasNodes(gui, reference.rootDiv);
                string name = gui.name != "" ? gui.name : id;
                return new HudLayout(id, name.Length > MaxNameLength ? name[..MaxNameLength] : name, gui);
            }
            catch (Exception ex)
            {
                errors.Add($"{id}.xml wasn't loaded: {ex.Message}");
                return null;
            }
        }

        // The HUD looks nodes up by id and casts them, so a layout needs every one the default has
        static void CheckHasNodes(Gui gui, Div referenceDiv)
        {
            foreach (Node node in referenceDiv.children)
            {
                if (node.id != "")
                {
                    List<Node> found = [];
                    gui.rootDiv.GetNodesById(node.id, found);
                    if (found.Count == 0) throw new Exception($"it has no \"{node.id}\"");
                    if (found.Any(foundNode => foundNode.GetType() != node.GetType())) throw new Exception($"\"{node.id}\" is the wrong kind of element");
                }
                if (node is Div div) CheckHasNodes(gui, div);
            }
        }

        // Null if every layout loaded
        public static string? GetErrorText()
        {
            if (errors.Count == 0) return null;
            return errors[0] + (errors.Count > 1 ? $" (and {errors.Count - 1} more)" : "");
        }
    }
}
