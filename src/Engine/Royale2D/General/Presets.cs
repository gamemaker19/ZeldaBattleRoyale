using Shared;
using System.Text.RegularExpressions;

namespace Royale2D
{
    // Named presets, global rather than per map. Saved one per file as presets/<category>/<slot>.json, and other file names are ignored
    public abstract class Preset
    {
        public string name = "";

        public virtual void Validate(int slot)
        {
            name = Presets.SanitizeName(name, slot);
        }
    }

    public class CustomSettingsPreset : Preset
    {
        public GameModeSettings settings = new();

        public override void Validate(int slot)
        {
            base.Validate(slot);
            settings ??= new();
            settings.Normalize();
        }
    }

    // Packed in slot order, empty slots left out
    public class ItemsPreset : Preset
    {
        public List<ItemType> items = [];

        public override void Validate(int slot)
        {
            base.Validate(slot);
            items ??= [];
        }
    }

    public class PresetSlot<T> where T : Preset
    {
        public readonly int slot;
        public readonly T? preset;
        // The file exists but couldn't be read
        public readonly bool unreadable;
        public bool isEmpty => preset == null && !unreadable;

        public PresetSlot(int slot, T? preset, bool unreadable)
        {
            this.slot = slot;
            this.preset = preset;
            this.unreadable = unreadable;
        }
    }

    public class PresetStore<T> where T : Preset
    {
        readonly string folderName;

        public PresetStore(string folderName)
        {
            this.folderName = folderName;
        }

        // Not cached, since the game output folder can change at startup
        FilePath GetFilePath(int slot)
        {
            return PathConstants.gameOutputFolderPath.AppendFolder(Presets.FolderName).AppendFolder(folderName).AppendFile(slot.ToString(), "json");
        }

        public List<PresetSlot<T>> ReadSlots()
        {
            List<PresetSlot<T>> slots = [];
            for (int slot = 1; slot <= Presets.SlotCount; slot++)
            {
                slots.Add(ReadSlot(slot));
            }
            return slots;
        }

        PresetSlot<T> ReadSlot(int slot)
        {
            FilePath filePath = GetFilePath(slot);
            if (!filePath.Exists()) return new PresetSlot<T>(slot, null, false);
            try
            {
                T? preset = JsonHelpers.DeserializeJsonFile<T>(filePath);
                if (preset == null) return new PresetSlot<T>(slot, null, true);
                preset.Validate(slot);
                return new PresetSlot<T>(slot, preset, false);
            }
            catch
            {
                return new PresetSlot<T>(slot, null, true);
            }
        }

        // Throws on failure
        public void Write(int slot, T preset)
        {
            JsonHelpers.SerializeToJsonFile(GetFilePath(slot), preset);
        }

        // Throws on failure
        public void Delete(int slot)
        {
            GetFilePath(slot).Delete();
        }
    }

    public static class Presets
    {
        public const string FolderName = "presets";
        // Only a UI limit, files can use any slot number
        public const int SlotCount = 9;
        public const int MaxNameLength = 16;

        public static readonly PresetStore<CustomSettingsPreset> customSettings = new("custom_settings");
        public static readonly PresetStore<ItemsPreset> items = new("items");

        public static string GetDefaultName(int slot) => $"Preset {slot}";

        // Same rules as player names: printable ASCII only, trimmed, and never empty
        public static string SanitizeName(string? name, int slot)
        {
            name = Regex.Replace((name ?? "").Trim(), @"[^ -~]+", "?");
            if (name.Length > MaxNameLength)
            {
                name = name.Substring(0, MaxNameLength).TrimEnd();
            }

            return name.Length == 0 ? GetDefaultName(slot) : name;
        }
    }
}
